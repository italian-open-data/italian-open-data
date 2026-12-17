namespace ItalianOpenData.Scoring;

/// <summary>scores/latest.json</summary>
public sealed class ScoresFile
{
    public required string MethodVersion { get; init; }

    public required string CatalogVersion { get; init; }

    public required DateTimeOffset GeneratedAt { get; init; }

    /// <summary>The date used to judge timeliness.</summary>
    public required DateOnly ReferenceDate { get; init; }

    /// <summary>When the links were last checked; null if they never were.</summary>
    public DateTimeOffset? LinksCheckedAt { get; init; }

    public required List<MunicipalityScore> Municipalities { get; init; }
}

public sealed class MunicipalityScore
{
    public required string IstatCode { get; init; }

    public required string Name { get; init; }

    public required string Province { get; init; }

    public required string Region { get; init; }

    public required string SizeClass { get; init; }

    /// <summary>Repository-relative folder of the municipality.</summary>
    public required string Directory { get; init; }

    /// <summary>0–100: how well the municipality publishes the data it is responsible for. Null if nothing is assessed yet.</summary>
    public double? PublicationIndex { get; set; }

    /// <summary>0–100: share of assessed datasets a citizen can find somewhere (municipality or other body).</summary>
    public double? CoverageIndex { get; set; }

    /// <summary>0–100: share of catalog entries that have been researched (not to_verify).</summary>
    public double CensusProgress { get; set; }

    public SortedDictionary<string, double?> Categories { get; init; } = new(StringComparer.Ordinal);

    public int DatasetsTotal { get; set; }

    public int Published { get; set; }

    public int Missing { get; set; }

    public int NotApplicable { get; set; }

    public int ToVerify { get; set; }

    /// <summary>Datasets nobody could research because the site is closed to automated clients (method v0.2: score 0).</summary>
    public int Unreadable { get; set; }

    /// <summary>Set when the last survey found the site, or its transparency section, closed to automated clients.</summary>
    public AccessScore? Access { get; set; }

    public int LinksTotal { get; set; }

    public int LinksWorking { get; set; }

    public required List<DatasetScore> Datasets { get; init; }
}

public sealed class DatasetScore
{
    public required string Id { get; init; }

    public required string Category { get; init; }

    public required string Title { get; init; }

    public string? TitleIt { get; init; }

    public required string Priority { get; init; }

    public required string Frequency { get; init; }

    public required string Holder { get; init; }

    public required string Status { get; init; }

    public bool CountsForPublicationIndex { get; init; }

    /// <summary>0–100, or null when the dataset is not assessed (not_applicable or to_verify).</summary>
    public double? Score { get; set; }

    public ScoreComponent? Availability { get; set; }

    public ScoreComponent? Format { get; set; }

    public ScoreComponent? Timeliness { get; set; }

    public ScoreComponent? Completeness { get; set; }

    public ScoreComponent? License { get; set; }

    public string? LatestListedPeriod { get; set; }

    public string? LatestAvailablePeriod { get; set; }

    public string? ExpectedLatestPeriod { get; set; }

    public DateOnly? ExpectedLatestDueDate { get; set; }

    public string? BestFormat { get; set; }

    public string? FormatClass { get; set; }

    public int LinksTotal { get; set; }

    public int LinksWorking { get; set; }

    public bool AvailableAnywhere { get; set; }

    public string? RecordFile { get; init; }

    public List<LinkProblem> LinkProblems { get; init; } = [];

    /// <summary>Concrete steps that would raise the score.</summary>
    public List<string> Actions { get; init; } = [];
}

public sealed record ScoreComponent(double Points, double Max);

/// <summary>What was closed (website or transparency), why (robots_txt, anti_bot, unreachable) and when it was seen.</summary>
public sealed record AccessScore(string Scope, string Reason, string? Problem, DateTimeOffset? SurveyedAt);

public sealed record LinkProblem(string Url, string Outcome, string? Problem, DateTimeOffset? FailingSince);
