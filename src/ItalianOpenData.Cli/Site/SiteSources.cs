using System.Globalization;
using ItalianOpenData.Checks;
using ItalianOpenData.Database;
using ItalianOpenData.Discovery;
using ItalianOpenData.Loading;
using ItalianOpenData.Scoring;
using ItalianOpenData.Survey;
using ItalianOpenData.Util;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Site;

/// <summary>
/// What the site is built from: the files of the repository, or the database (docs/STORAGE.md, step 4). The pages are the
/// same from either; the catalogs come from git in both cases.
/// </summary>
public sealed class SiteSources
{
    public required ScoresFile Scores { get; init; }

    public Repository? Repository { get; init; }

    public required StateFile State { get; init; }

    public SurveyFile? Survey { get; init; }

    public DiscoveryFile? Discoveries { get; init; }

    /// <summary>The publication index of each municipality over time, read only when it is asked for.</summary>
    public required Func<IEnumerable<HistoryPoint>> History { get; init; }

    /// <summary>Null when there are no scores yet.</summary>
    public static SiteSources? FromFiles(string root, Diagnostics diagnostics)
    {
        if (ScoreWriter.ReadLatest(root) is not { } scores)
        {
            return null;
        }

        var repository = RepositoryLoader.Load(root, diagnostics);
        var discoveries = DiscoveryWriter.Exists(root) ? DiscoveryWriter.Load(root) : null;
        var links = StateFile.Load(Path.Combine(root, RepoPaths.StateFile));
        if (repository is not null)
        {
            // What nothing lists any more is not counted, as in the database.
            var listed = DatabaseBuilder.ListedUrls(repository, discoveries);
            foreach (var url in links.Urls.Keys.Where(u => !listed.Contains(u)).ToList())
            {
                links.Urls.Remove(url);
            }
        }

        return new SiteSources
        {
            Scores = scores,
            Repository = repository,
            State = links,
            Survey = File.Exists(Path.Combine(root, SurveyWriter.LatestFile)) ? SurveyWriter.Load(root) : null,
            Discoveries = discoveries,
            History = () => FromHistoryFiles(root, scores.MethodVersion),
        };
    }

    /// <summary>Everything from the database, the scores computed again from what it holds, on the date it was scored.</summary>
    public static SiteSources FromDatabase(string root, string path, Diagnostics diagnostics)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"there is no database {path}", path);
        }

        var catalog = RepositoryLoader.LoadCatalog(root, diagnostics) ?? throw new InvalidDataException($"{RepoPaths.CatalogFile} cannot be read: run 'iod validate'");
        using var connection = DatabaseReader.Open(path);
        var repository = DatabaseReader.Repository(connection, catalog);
        var survey = DatabaseReader.Survey(connection);
        var links = DatabaseReader.Links(connection);
        var (date, time) = DatabaseReader.ScoredOn(connection);
        return new SiteSources
        {
            Scores = Scorer.Score(repository, links, date, time, survey.Municipalities),
            Repository = repository,
            State = links,
            Survey = survey,
            Discoveries = DatabaseReader.Discoveries(connection),
            History = () => FromHistoryTable(path),
        };
    }

    private static IEnumerable<HistoryPoint> FromHistoryFiles(string root, string method)
    {
        foreach (var row in ScoreWriter.HistoryFiles(root).SelectMany(f => Csv.Parse(File.ReadAllText(f)).Skip(1)))
        {
            if (row.Length >= 5 && row[2] == method && row[3] == "publication_index" &&
                DateOnly.TryParseExact(row[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) &&
                double.TryParse(row[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            {
                yield return new HistoryPoint(date, row[1], value);
            }
        }
    }

    /// <summary>The table has a row only when a value changes: the days between are not drawn as points.</summary>
    private static List<HistoryPoint> FromHistoryTable(string path)
    {
        using var connection = DatabaseReader.Open(path);
        return DatabaseReader.ScoreHistory(connection)
            .Where(h => h.Key.Method == Scorer.MethodVersion && h.Key.Metric == "publication_index")
            .SelectMany(h => h.Value.Where(v => v.Value is not null).Select(v => new HistoryPoint(DateOnly.ParseExact(v.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture), h.Key.IstatCode, v.Value!.Value)))
            .OrderBy(p => p.Date).ThenBy(p => p.IstatCode, StringComparer.Ordinal)
            .ToList();
    }
}
