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
/// What the site is built from: what the index knows, its database with the corrections (docs/STORAGE.md).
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

    /// <summary>The history has a value only when it changes: the days between are not drawn as points.</summary>
    private static List<HistoryPoint> Points(ScoreHistory history) =>
        history.Values
            .Where(h => h.Key.Method == Scorer.MethodVersion && h.Key.Metric == "publication_index")
            .SelectMany(h => h.Value.Where(v => v.Value is not null).Select(v => new HistoryPoint(DateOnly.ParseExact(v.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture), h.Key.IstatCode, v.Value!.Value)))
            .OrderBy(p => p.Date).ThenBy(p => p.IstatCode, StringComparer.Ordinal)
            .ToList();
}
