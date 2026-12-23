using System.Globalization;

namespace ItalianOpenData.Scoring;

/// <summary>The values of the scores over time: a point only on the days a value changed; null when it is no longer assessed.</summary>
public sealed class ScoreHistory
{
    public Dictionary<(string IstatCode, string Method, string Metric), List<(string Date, double? Value)>> Values { get; init; } = [];

    /// <summary>
    /// Adds the scores of a day. A second time on the same day takes the place of the first. A day before the last one
    /// written changes nothing: the past is not computed again.
    /// </summary>
    public void Add(ScoresFile scores)
    {
        var date = scores.ReferenceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        foreach (var m in scores.Municipalities)
        {
            foreach (var (metric, value) in Metrics(m))
            {
                var key = (m.IstatCode, scores.MethodVersion, metric);
                if (!Values.TryGetValue(key, out var points))
                {
                    if (value is null)
                    {
                        continue;
                    }

                    Values[key] = points = [];
                }

                if (points.Count > 0 && string.CompareOrdinal(points[^1].Date, date) > 0)
                {
                    continue;
                }

                if (points.Count > 0 && points[^1].Date == date)
                {
                    points.RemoveAt(points.Count - 1);
                }

                if (value != (points.Count == 0 ? null : points[^1].Value))
                {
                    points.Add((date, value));
                }

                if (points.Count == 0)
                {
                    Values.Remove(key);
                }
            }
        }
    }

    private static IEnumerable<(string Metric, double? Value)> Metrics(MunicipalityScore m) =>
        new (string, double?)[]
        {
            ("publication_index", m.PublicationIndex),
            ("coverage_index", m.CoverageIndex),
            ("census_progress", m.CensusProgress),
            ("links_working_pct", m.LinksTotal == 0 ? null : 100.0 * m.LinksWorking / m.LinksTotal),
        }
        .Concat(m.Categories.Select(c => ($"category_{c.Key}", c.Value)))
        .Select(v => (v.Item1, v.Item2 is { } value ? Scorer.Round(value) : (double?)null));
}
