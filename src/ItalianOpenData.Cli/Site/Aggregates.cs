using System.Globalization;
using ItalianOpenData.Checks;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.Scoring;
using ItalianOpenData.Util;

namespace ItalianOpenData.Site;

/// <summary>site/data/aggregates.json: statistics of general interest, without going through records one by one.</summary>
public sealed class Aggregates
{
    public required string MethodVersion { get; init; }

    public required string CatalogVersion { get; init; }

    public required DateTimeOffset GeneratedAt { get; init; }

    public required DateOnly ReferenceDate { get; init; }

    public DateTimeOffset? LinksCheckedAt { get; init; }

    public int Municipalities { get; init; }

    public int DatasetsInCatalog { get; init; }

    /// <summary>Share of (municipality × catalog entry) pairs that have been researched.</summary>
    public double CensusProgress { get; init; }

    public int Published { get; init; }

    public int Missing { get; init; }

    public int NotApplicable { get; init; }

    public int ToVerify { get; init; }

    /// <summary>Datasets nobody could research because the site is closed to automated clients (score 0).</summary>
    public int Unreadable { get; init; }

    public int LinksTotal { get; init; }

    public int LinksWorking { get; init; }

    /// <summary>Working links by format class (machine_readable, spreadsheet, document, image, none).</summary>
    public SortedDictionary<string, int> FormatClasses { get; init; } = new(StringComparer.Ordinal);

    /// <summary>Working links by detected format (CSV, PDF-TEXT, XLSX…).</summary>
    public SortedDictionary<string, int> DetectedFormats { get; init; } = new(StringComparer.Ordinal);

    /// <summary>All checked links by outcome of the last check.</summary>
    public SortedDictionary<string, int> Outcomes { get; init; } = new(StringComparer.Ordinal);

    public List<MissingDataset> MostOftenMissing { get; init; } = [];

    public List<MunicipalitySummary> MunicipalityScores { get; init; } = [];

    public List<HistoryPoint> PublicationIndexHistory { get; init; } = [];

    public static Aggregates Compute(string root, ScoresFile scores, StateFile state)
    {
        var all = scores.Municipalities.SelectMany(m => m.Datasets).ToList();
        var researched = scores.Municipalities.Sum(m => m.DatasetsTotal - m.ToVerify);
        var total = scores.Municipalities.Sum(m => m.DatasetsTotal);

        var aggregates = new Aggregates
        {
            MethodVersion = scores.MethodVersion,
            CatalogVersion = scores.CatalogVersion,
            GeneratedAt = scores.GeneratedAt,
            ReferenceDate = scores.ReferenceDate,
            LinksCheckedAt = scores.LinksCheckedAt,
            Municipalities = scores.Municipalities.Count,
            DatasetsInCatalog = scores.Municipalities.FirstOrDefault()?.DatasetsTotal ?? 0,
            CensusProgress = total == 0 ? 0 : Scorer.Round(100.0 * researched / total),
            Published = all.Count(d => d.Status == "published"),
            Missing = all.Count(d => d.Status == "missing"),
            NotApplicable = all.Count(d => d.Status == "not_applicable"),
            ToVerify = all.Count(d => d.Status == "to_verify"),
            Unreadable = all.Count(d => d.Status == Scorer.Unreadable),
            LinksTotal = state.Urls.Count,
            LinksWorking = state.Urls.Values.Count(u => u.Outcome is "ok" or "not_modified"),
        };

        foreach (var url in state.Urls.Values)
        {
            Increment(aggregates.Outcomes, url.Outcome);
            if (url.Outcome is "ok" or "not_modified")
            {
                Increment(aggregates.FormatClasses, Yaml.EnumText.ToSnake(Formats.Classify(url.DetectedFormat)));
                Increment(aggregates.DetectedFormats, url.DetectedFormat ?? "unknown");
            }
        }

        aggregates.MostOftenMissing.AddRange(all
            .Where(d => d.Score is not null)
            .GroupBy(d => d.Id, StringComparer.Ordinal)
            .Select(g => new MissingDataset(g.Key, g.First().Title, g.Count(d => d.Status == "missing"), g.Count()))
            .Where(m => m.MissingIn > 0)
            .OrderByDescending(m => m.MissingIn / (double)m.ResearchedIn)
            .ThenByDescending(m => m.MissingIn)
            .ThenBy(m => m.Id, StringComparer.Ordinal)
            .Take(10));

        aggregates.MunicipalityScores.AddRange(scores.Municipalities.Select(m => new MunicipalitySummary(
            m.IstatCode, m.Name, m.Province, m.SizeClass, m.PublicationIndex, m.CoverageIndex, m.CensusProgress, m.LinksWorking, m.LinksTotal, m.Access)));

        // The trend chart is drawn only for a few municipalities: past that, the history is not read at all.
        var historyFiles = scores.Municipalities.Count <= MaxTrendMunicipalities ? ScoreWriter.HistoryFiles(root) : [];
        foreach (var historyPath in historyFiles)
        {
            foreach (var row in Csv.Parse(File.ReadAllText(historyPath)).Skip(1))
            {
                if (row.Length >= 5 && row[2] == scores.MethodVersion && row[3] == "publication_index" &&
                    DateOnly.TryParseExact(row[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) &&
                    double.TryParse(row[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                {
                    aggregates.PublicationIndexHistory.Add(new HistoryPoint(date, row[1], value));
                }
            }
        }

        return aggregates;
    }

    /// <summary>The most municipalities the trend chart draws (one colour each).</summary>
    public const int MaxTrendMunicipalities = 8;

    private static void Increment(SortedDictionary<string, int> counts, string key) =>
        counts[key] = counts.GetValueOrDefault(key) + 1;
}

public sealed record MissingDataset(string Id, string Title, int MissingIn, int ResearchedIn);

public sealed record MunicipalitySummary(
    string IstatCode,
    string Name,
    string Province,
    string SizeClass,
    double? PublicationIndex,
    double? CoverageIndex,
    double CensusProgress,
    int LinksWorking,
    int LinksTotal,
    AccessScore? Access = null);

public sealed record HistoryPoint(DateOnly Date, string IstatCode, double Value);
