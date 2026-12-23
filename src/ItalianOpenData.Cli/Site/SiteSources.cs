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
/// What the site is built from: what the index knows (its database, with the corrections) or, for comparison, the files the
/// repository kept before the database (docs/STORAGE.md).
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
        if (ScoreFiles.ReadLatest(root) is not { } scores)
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

    /// <summary>The scores are computed again from what the index knows, on the date it was last scored.</summary>
    public static SiteSources FromIndex(IndexData index) => new()
    {
        Scores = Scorer.Score(index.Repository, index.Links, index.ScoredOn.Date, index.ScoredOn.Time, index.Survey.Municipalities),
        Repository = index.Repository,
        State = index.Links,
        Survey = index.Survey,
        Discoveries = index.Discoveries,
        History = () => Points(index.History),
    };

    private static IEnumerable<HistoryPoint> FromHistoryFiles(string root, string method)
    {
        foreach (var row in ScoreFiles.HistoryFiles(root).SelectMany(f => Csv.Parse(File.ReadAllText(f)).Skip(1)))
        {
            if (row.Length >= 5 && row[2] == method && row[3] == "publication_index" &&
                DateOnly.TryParseExact(row[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) &&
                double.TryParse(row[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            {
                yield return new HistoryPoint(date, row[1], value);
            }
        }
    }

    /// <summary>The history has a value only when it changes: the days between are not drawn as points.</summary>
    private static List<HistoryPoint> Points(ScoreHistory history) =>
        history.Values
            .Where(h => h.Key.Method == Scorer.MethodVersion && h.Key.Metric == "publication_index")
            .SelectMany(h => h.Value.Where(v => v.Value is not null).Select(v => new HistoryPoint(DateOnly.ParseExact(v.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture), h.Key.IstatCode, v.Value!.Value)))
            .OrderBy(p => p.Date).ThenBy(p => p.IstatCode, StringComparer.Ordinal)
            .ToList();
}
