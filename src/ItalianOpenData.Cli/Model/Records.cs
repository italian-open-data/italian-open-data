namespace ItalianOpenData.Model;

/// <summary>The list of datasets every municipality is expected to have (catalog/expected.yaml).</summary>
public sealed class Catalog
{
    public required string Version { get; init; }

    public required IReadOnlyList<CatalogCategory> Categories { get; init; }

    public required IReadOnlyList<ExpectedDataset> Datasets { get; init; }

    /// <summary>How the site groups the datasets, in the order it shows them.</summary>
    public IReadOnlyList<CatalogTheme> Themes { get; init; } = [];

    public CatalogCategory? Category(string id) => Categories.FirstOrDefault(c => c.Id == id);

    public ExpectedDataset? Dataset(string id) => Datasets.FirstOrDefault(d => d.Id == id);
}

public sealed class CatalogCategory
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public string? NameIt { get; init; }

    /// <summary>Whether datasets in this category count towards the municipality's Publication Index.</summary>
    public bool CountsForPublicationIndex { get; init; }
}

public sealed record CatalogTheme(string Id, string Name, string? NameIt, string? About, string? AboutIt);

public sealed class ExpectedDataset
{
    public required string Id { get; init; }

    public required string Category { get; init; }

    /// <summary>The id of its <see cref="CatalogTheme"/>; null for what other bodies hold.</summary>
    public string? Theme { get; init; }

    public required string Title { get; init; }

    public string? TitleIt { get; init; }

    public string? LegalBasis { get; init; }

    public required Frequency Frequency { get; init; }

    /// <summary>Months after the start of a period by which its edition should be published.</summary>
    public int? DueAfterMonths { get; init; }

    public required Priority Priority { get; init; }

    public required Holder Holder { get; init; }

    /// <summary>"always", or the name of a service flag in municipality.yaml (e.g. urban_public_transport).</summary>
    public string AppliesWhen { get; init; } = "always";

    /// <summary>The data exist only if the case does (a company, a competition): an empty section may mean there is nothing to publish.</summary>
    public bool OnlyIfAny { get; init; }

    public IReadOnlyList<string> PreferredFormats { get; init; } = [];

    public string? TypicalSource { get; init; }

    public string? Notes { get; init; }

    /// <summary>The effective publication delay: explicit, or the period length plus two months of grace.</summary>
    public int EffectiveDueAfterMonths => DueAfterMonths ?? (Frequency.ExpectedPeriodKind() is { } kind && kind != PeriodKind.Current
        ? new Period(kind, 2000, 1).LengthInMonths + 2
        : 0);
}

public sealed class Municipality
{
    public required string IstatCode { get; init; }

    public required string Name { get; init; }

    public required AreaRef Province { get; init; }

    public required AreaRef Region { get; init; }

    public required SizeClass SizeClass { get; init; }

    public Population? Population { get; init; }

    public string? Website { get; init; }

    public string? TransparencySection { get; init; }

    public string? OpenDataPortal { get; init; }

    public IReadOnlyList<string> FederatedCatalogs { get; init; } = [];

    /// <summary>Service flags (true, false or null = unknown) used by the catalog's applies_when.</summary>
    public IReadOnlyDictionary<string, bool?> Services { get; init; } = new Dictionary<string, bool?>();
}

public sealed record AreaRef(string IstatCode, string Name, string? Code);

public sealed record Population(int Value, int Year, string? Source);

/// <summary>One dataset of one municipality: what the program found, or what a person wrote in corrections/.</summary>
public sealed class DatasetRecord
{
    public required string Expected { get; init; }

    public required DatasetStatus Status { get; init; }

    public string? Holder { get; init; }

    public string? LandingPage { get; init; }

    public string? License { get; init; }

    /// <summary>Whether the landing page describes the content and states when it was last updated.</summary>
    public bool Documented { get; init; }

    public IReadOnlyList<Edition> Editions { get; init; } = [];

    public IReadOnlyList<OtherSource> OtherSources { get; init; } = [];

    public Curation? Curation { get; init; }

    /// <summary>
    /// Records of the program: the reading that first found less than the record lists. The record stays until another reading
    /// says the same (<see cref="Discovery.DiscoveryApplier"/>); null when nothing is in doubt.
    /// </summary>
    public DateTimeOffset? HeldSince { get; init; }

    /// <summary>Repository-relative path of the file, for messages and reports.</summary>
    public required string File { get; init; }

    /// <summary>The same record with these editions and this doubt.</summary>
    public DatasetRecord With(IReadOnlyList<Edition> editions, DateTimeOffset? heldSince) => new()
    {
        Expected = Expected,
        Status = Status,
        Holder = Holder,
        LandingPage = LandingPage,
        License = License,
        Documented = Documented,
        Editions = editions,
        OtherSources = OtherSources,
        Curation = Curation,
        HeldSince = heldSince,
        File = File,
    };
}

public sealed class Edition
{
    public required Period Period { get; init; }

    /// <summary>Set to Missing to document an edition that is expected but could not be found.</summary>
    public DatasetStatus Status { get; init; } = DatasetStatus.Published;

    public IReadOnlyList<Distribution> Distributions { get; init; } = [];
}

public sealed record Distribution(string Url, string? DeclaredFormat);

public sealed record OtherSource(string Publisher, string Url, string? DeclaredFormat);

public sealed record Curation(string? VerifiedBy, DateOnly? VerifiedOn, string? Notes);
