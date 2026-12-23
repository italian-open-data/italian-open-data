using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using ItalianOpenData.Model;
using ItalianOpenData.Scoring;
using ItalianOpenData.Util;
using Microsoft.Data.Sqlite;

namespace ItalianOpenData.Database;

/// <summary>
/// Reads a database just built back into the program's objects and compares them, field by field, with those it was built
/// from. The comparison goes through their JSON, so a field added to an object and forgotten in the database is found by
/// itself, the first time it has a value.
/// </summary>
public static class DatabaseVerifier
{
    /// <summary>What differs, in plain words; empty when the database holds everything.</summary>
    public static IReadOnlyList<string> Differences(string path, DatabaseSources sources)
    {
        var files = sources.Repository;
        var known = files.Municipalities.Select(m => m.Info.IstatCode).ToHashSet(StringComparer.Ordinal);

        // Each part is read on a connection of its own, at the same time as the others.
        Task<T> Read<T>(Func<SqliteConnection, T> read) => Task.Run(() =>
        {
            using var connection = DatabaseBuilder.Open(path);
            return read(connection);
        });

        var repository = Read(c => DatabaseReader.Repository(c, files.Catalog));
        var survey = Read(DatabaseReader.Survey);
        var discoveries = Read(DatabaseReader.Discoveries);
        var links = Read(DatabaseReader.Links);
        var (date, time) = (sources.Scores.ReferenceDate, sources.Scores.GeneratedAt);

        Task<List<string>>[] parts =
        [
            Part(async differences =>
            {
                var database = await repository;
                Compare(differences, "municipality", files.Municipalities.Select(m => (m.Info.IstatCode, m.Info)), database.Municipalities.Select(m => (m.Info.IstatCode, m.Info)), AppJsonContext.Default.Municipality);
                Compare(
                    differences, "record",
                    files.Municipalities.SelectMany(m => m.Datasets.Values.Where(r => !DatabaseBuilder.IsTemplate(r)).Select(r => ($"{m.Info.IstatCode} {r.Expected}", r))),
                    database.Municipalities.SelectMany(m => m.Datasets.Values.Select(r => ($"{m.Info.IstatCode} {r.Expected}", r))),
                    AppJsonContext.Default.DatasetRecord, "file");
            }),
            Part(async differences =>
            {
                var database = await survey;
                Same(differences, "survey", "updated_at", sources.Survey.UpdatedAt, database.UpdatedAt);
                Same(differences, "survey", "platforms_version", sources.Survey.PlatformsVersion, database.PlatformsVersion);
                Compare(differences, "survey", sources.Survey.Municipalities.Where(e => known.Contains(e.IstatCode)).Select(e => (e.IstatCode, e)), database.Municipalities.Select(e => (e.IstatCode, e)), AppJsonContext.Default.SurveyEntry);
            }),
            Part(async differences =>
            {
                var database = await discoveries;
                Same(differences, "discoveries", "updated_at", sources.Discoveries.UpdatedAt, database.UpdatedAt);
                Same(differences, "discoveries", "sections_version", sources.Discoveries.SectionsVersion, database.SectionsVersion);
                Compare(differences, "discovery", sources.Discoveries.Municipalities.Where(m => known.Contains(m.IstatCode)).Select(m => (m.IstatCode, m)), database.Municipalities.Select(m => (m.IstatCode, m)), AppJsonContext.Default.MunicipalityDiscovery);
            }),
            Part(async differences =>
            {
                // Only the links of what the files list: the others are left out on purpose.
                var listed = DatabaseBuilder.ListedUrls(files, sources.Discoveries);
                var database = await links;
                Same(differences, "links", "updated_at", sources.Links.UpdatedAt, database.UpdatedAt);
                Compare(differences, "link", sources.Links.Urls.Values.Where(l => listed.Contains(l.Url)).Select(l => (l.Url, l)), database.Urls.Values.Select(l => (l.Url, l)), AppJsonContext.Default.UrlState);
            }),
            Part(async differences =>
            {
                // The scores as they are written.
                var database = await Read(c => DatabaseReader.Scores(c).ToList());
                Compare(
                    differences, "score",
                    sources.Scores.Municipalities.Where(m => known.Contains(m.IstatCode)).SelectMany(m => m.Datasets.Select(d => ($"{m.IstatCode} {d.Id}", d))),
                    database.Select(s => ($"{s.IstatCode} {s.Score.Id}", s.Score)),
                    AppJsonContext.Default.DatasetScore, "record_file", "max", "counts_for_publication_index", "link_problems");
                Compare(
                    differences, "municipality score",
                    sources.Scores.Municipalities.Where(m => known.Contains(m.IstatCode)).Select(m => (m.IstatCode, m)),
                    (await Read(c => DatabaseReader.Totals(c).ToList())).Select(m => (m.IstatCode, m)),
                    AppJsonContext.Default.MunicipalityScore,
                    "name", "province", "region", "size_class", "directory", "access", "datasets",
                    "datasets_total", "published", "missing", "not_applicable", "to_verify", "unreadable"); // counted from the datasets
            }),
            Part(async differences =>
            {
                // The scores computed again from the database: what the switch will rely on.
                var fromFiles = Task.Run(() => Scorer.Score(files, sources.Links, date, time, sources.Survey.Municipalities));
                var fromDatabase = Scorer.Score(await repository, await links, date, time, (await survey).Municipalities);
                Compare(
                    differences, "score computed from the database,",
                    (await fromFiles).Municipalities.Select(m => (m.IstatCode, m)), fromDatabase.Municipalities.Select(m => (m.IstatCode, m)),
                    AppJsonContext.Default.MunicipalityScore, "record_file");
            }),
            Part(async differences =>
            {
                var history = await Read(DatabaseReader.ScoreHistory);
                if (sources.History is null)
                {
                    CompareHistory(differences, sources, history, known);
                    return;
                }

                foreach (var (key, points) in sources.History.Values.Where(v => known.Contains(v.Key.IstatCode)))
                {
                    if (!history.TryGetValue(key, out var found) || !found.SequenceEqual(points))
                    {
                        differences.Add($"score history {key.IstatCode}: {key.Metric} is not the same in the database");
                    }
                }

                // The changes of addresses that nothing lists any more are left out on purpose.
                var listed = DatabaseBuilder.ListedUrls(files, sources.Discoveries);
                var expected = sources.Changes.Where(c => c.Url is null || listed.Contains(c.Url)).ToList();
                var changes = await Read(DatabaseReader.Changes);
                Same(differences, "changes", "their number", expected.Count, changes.Count);
                differences.AddRange(expected.Zip(changes).Where(p => (p.First.At, p.First.Entity, p.First.Url, p.First.Field, p.First.OldValue, p.First.NewValue) != (p.Second.At, p.Second.Entity, p.Second.Url, p.Second.Field, p.Second.OldValue, p.Second.NewValue))
                    .Select(p => $"change of {p.First.At:yyyy-MM-dd HH:mm:ss}: {p.First.Entity} {p.First.Field} is not the same in the database"));
            }),
        ];
        return Task.WhenAll(parts).GetAwaiter().GetResult().SelectMany(p => p).ToList();
    }

    private static Task<List<string>> Part(Func<List<string>, Task> compare) => Task.Run(async () =>
    {
        var differences = new List<string>();
        await compare(differences);
        return differences;
    });

    private static void Compare<T>(
        List<string> differences, string what, IEnumerable<(string Key, T Item)> files, IEnumerable<(string Key, T Item)> database, JsonTypeInfo<T> info, params string[] ignored)
    {
        var expected = files.ToDictionary(f => f.Key, f => f.Item, StringComparer.Ordinal);
        foreach (var (key, item) in database)
        {
            if (!expected.Remove(key, out var file))
            {
                differences.Add($"{what} {key}: only in the database");
            }
            else if (FirstDifference(JsonSerializer.SerializeToElement(file, info), JsonSerializer.SerializeToElement(item, info), "", ignored) is { } difference)
            {
                differences.Add($"{what} {key}: {difference}");
            }
        }

        differences.AddRange(expected.Keys.Select(key => $"{what} {key}: missing from the database"));
    }

    /// <summary>
    /// The first field that differs, with its two values; null when there is none. An object without fields is the same
    /// as none (a record with an empty "curation"); an empty list is not (a DNS that did not answer, or was not asked).
    /// </summary>
    private static string? FirstDifference(JsonElement file, JsonElement database, string path, string[] ignored)
    {
        if (file.ValueKind != database.ValueKind)
        {
            return Say(path, file.GetRawText(), database.GetRawText());
        }

        if (file.ValueKind == JsonValueKind.Object)
        {
            var names = file.EnumerateObject().Concat(database.EnumerateObject()).Select(p => p.Name).Distinct(StringComparer.Ordinal);
            foreach (var name in names.Where(n => !ignored.Contains(n)))
            {
                var field = path.Length == 0 ? name : $"{path}.{name}";
                var (inFile, inDatabase) = (file.TryGetProperty(name, out var a), database.TryGetProperty(name, out var b));
                var difference = inFile && inDatabase ? FirstDifference(a, b, field, ignored)
                    : IsEmptyObject(inFile ? a : b) ? null
                    : Say(field, inFile ? a.GetRawText() : null, inDatabase ? b.GetRawText() : null);
                if (difference is not null)
                {
                    return difference;
                }
            }

            return null;
        }

        if (file.ValueKind == JsonValueKind.Array)
        {
            if (file.GetArrayLength() != database.GetArrayLength())
            {
                return Say(path, $"{file.GetArrayLength()} items", $"{database.GetArrayLength()} items");
            }

            return file.EnumerateArray().Zip(database.EnumerateArray())
                .Select((pair, i) => FirstDifference(pair.First, pair.Second, $"{path}[{i}]", ignored))
                .FirstOrDefault(d => d is not null);
        }

        return JsonElement.DeepEquals(file, database) ? null : Say(path, file.GetRawText(), database.GetRawText());
    }

    private static bool IsEmptyObject(JsonElement value) => value.ValueKind == JsonValueKind.Object && !value.EnumerateObject().Any();

    private static string Say(string field, string? file, string? database) => $"{field} is {Short(file)}, but {Short(database)} in the database";

    private static string Short(string? value) => value is null ? "absent" : value.Length <= 80 ? value : value[..80] + "…";

    private static void Same<T>(List<string> differences, string what, string field, T file, T database)
    {
        if (!EqualityComparer<T>.Default.Equals(file, database))
        {
            differences.Add($"{what}: {Say(field, file?.ToString(), database?.ToString())}");
        }
    }

    /// <summary>Every value of every day must come out of the history, which has only the days a value changed.</summary>
    private static void CompareHistory(
        List<string> differences, DatabaseSources sources, Dictionary<(string IstatCode, string Method, string Metric), List<(string Date, double? Value)>> history, HashSet<string> known)
    {
        foreach (var file in sources.ScoreHistoryFiles)
        {
            foreach (var r in Csv.Parse(File.ReadAllText(file)).Skip(1).Where(r => r.Length >= 5 && known.Contains(r[1])))
            {
                var value = history.TryGetValue((r[1], r[2], r[3]), out var values)
                    ? values.LastOrDefault(v => string.CompareOrdinal(v.Date, r[0]) <= 0).Value
                    : null;
                if (value != double.Parse(r[4], CultureInfo.InvariantCulture))
                {
                    differences.Add($"score history {r[1]} {r[0]}: {Say(r[3], r[4], value?.ToString(CultureInfo.InvariantCulture))}");
                }
            }
        }
    }
}
