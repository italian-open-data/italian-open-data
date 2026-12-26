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
                // Only the links of what the index lists: the others are left out on purpose.
                var listed = DatabaseBuilder.ListedUrls(files, sources.Discoveries);
                var database = await links;
                Same(differences, "links", "updated_at", sources.Links.UpdatedAt, database.UpdatedAt);
                Compare(differences, "link", sources.Links.Urls.Values.Where(l => listed.Contains(l.Url)).Select(l => (l.Url, l)), database.Urls.Values.Select(l => (l.Url, l)), AppJsonContext.Default.UrlState);
            }),
            Part(async differences =>
            {
                var database = await Read(DatabaseReader.Transit);
                Compare(
                    differences, "transit feed",
                    sources.Transit.Feeds.Select(f => (f.Id, f with { Municipalities = f.Municipalities.Where(s => known.Contains(s.IstatCode)).ToList() })),
                    database.Feeds.Select(f => (f.Id, f)),
                    AppJsonContext.Default.TransitFeedState);
                Compare(differences, "live data", sources.Transit.Realtime.Select(r => ($"{r.FeedId} {r.Kind}", r)), database.Realtime.Select(r => ($"{r.FeedId} {r.Kind}", r)), AppJsonContext.Default.RealtimeState);
            }),
            Part(async differences =>
            {
                var database = await Read(DatabaseReader.National);
                Compare(
                    differences, "national source",
                    sources.National.Sources.Select(s => (s.Id, s with { Municipalities = s.Municipalities.Where(c => known.Contains(c.IstatCode)).ToList() })),
                    database.Sources.Select(s => (s.Id, s)),
                    AppJsonContext.Default.NationalSourceState);
            }),
            Part(async differences =>
            {
                var database = await Read(DatabaseReader.Portals);
                Compare(differences, "portal", sources.Portals.Portals.Select(p => (p.Id, p with { Municipalities = [] })), database.Portals.Select(p => (p.Id, p with { Municipalities = [] })), AppJsonContext.Default.PortalState);
                Compare(
                    differences, "file of a portal",
                    sources.Portals.Portals.SelectMany(p => p.Municipalities.Where(m => known.Contains(m.IstatCode)).Select(m => ($"{p.Id} {m.IstatCode}", m))),
                    database.Portals.SelectMany(p => p.Municipalities.Select(m => ($"{p.Id} {m.IstatCode}", m))),
                    AppJsonContext.Default.PortalPage);
            }),
            Part(async differences =>
            {
                var database = await Read(DatabaseReader.Services);
                Compare(
                    differences, "service page",
                    sources.Services.Pages.Where(p => known.Contains(p.IstatCode)).Select(p => ($"{p.IstatCode} {p.Dataset}", p)),
                    database.Pages.Select(p => ($"{p.IstatCode} {p.Dataset}", p)),
                    AppJsonContext.Default.ServicePage);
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
                    "name", "province", "region", "size_class", "access", "datasets",
                    "datasets_total", "published", "missing", "not_applicable", "to_verify", "unreadable"); // counted from the datasets
            }),
            Part(async differences =>
            {
                // The scores computed again from the database: what the next command will rely on.
                var given = Task.Run(() => Scorer.Score(files, sources.Links, date, time, sources.Survey.Municipalities));
                var fromDatabase = Scorer.Score(await repository, await links, date, time, (await survey).Municipalities);
                Compare(
                    differences, "score computed from the database,",
                    (await given).Municipalities.Select(m => (m.IstatCode, m)), fromDatabase.Municipalities.Select(m => (m.IstatCode, m)),
                    AppJsonContext.Default.MunicipalityScore, "record_file");
            }),
            Part(async differences =>
            {
                var history = await Read(DatabaseReader.ScoreHistory);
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
}
