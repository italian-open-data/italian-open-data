using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery;

/// <summary>A file attached to a publication.</summary>
public sealed record DiscoveredDocument(string Url, string Name, string? Format);

/// <summary>One item of a section listing, as the portal shows it.</summary>
public sealed class Publication
{
    public required string Title { get; init; }

    public string? Content { get; init; }

    public DateOnly? PublishedOn { get; init; }

    public DateOnly? ModifiedOn { get; init; }

    /// <summary>For a call whose list says only until when it is open.</summary>
    public DateOnly? ClosesOn { get; init; }

    public List<DiscoveredDocument> Documents { get; } = [];

    /// <summary>For the adapter only: what it needs to load the documents later (null if they came with the listing).</summary>
    public string? DocumentsKey { get; init; }

    /// <summary>Title and content together, for matching.</summary>
    public string Text => Content is null || Content == Title ? Title : $"{Title} {Content}";
}

/// <summary>A section page as read by an adapter.</summary>
public sealed class SectionListing
{
    public required Uri Url { get; init; }

    /// <summary>False when the page does not look like a listing this adapter knows.</summary>
    public required bool Recognised { get; init; }

    public List<Publication> Items { get; init; } = [];

    /// <summary>Limits of what was read (e.g. "first page only").</summary>
    public string? Note { get; init; }

    /// <summary>For the adapter only: anything it needs to load documents later.</summary>
    public string? State { get; init; }
}

/// <summary>
/// Reads the publications of one transparency platform. Finding the right section is not its job: the
/// discoverer does it in the same way for every platform, by the names Allegato 1 gives the sections.
/// </summary>
public interface ITransparencyAdapter
{
    /// <summary>The platform id in catalog/platforms.yaml.</summary>
    string PlatformId { get; }

    /// <summary>
    /// The version of the adapter's reading. Raise it when the adapter learns to read pages it could not: the
    /// municipalities with unreadable sections read by an older version are then due at once, not at their next turn.
    /// </summary>
    int ReaderVersion => 1;

    /// <summary>
    /// Whether this version may find what an older one did not in a dataset it read: true makes the municipality due at
    /// once, like an unreadable section does. For a change that reads sections found empty (a portal they link).
    /// </summary>
    bool ReadsMoreOf(DatasetDiscovery previous) => false;

    /// <summary>
    /// Whether the adapter reads a page of another site, when a section's link leads straight there (an application of the
    /// same vendor). Other links out of the site are not sections.
    /// </summary>
    bool ReadsOffSite(Uri url) => false;

    /// <summary>
    /// The links a page gives to its sections, when the names of the menu do not lead where they say (null: every link of
    /// the page, by its text).
    /// </summary>
    IReadOnlyList<(string Text, Uri Url)>? SectionLinks(string html, Uri url) => null;

    /// <summary>
    /// Whether a main section's page is itself the list of what the section holds, with no subsections: a dataset whose subsection
    /// does not exist is then looked for there, among the titles that name it.
    /// </summary>
    bool ListsWithoutSubsections(string html, Uri url) => false;

    /// <summary>The page to start from, given the transparency address found by the survey.</summary>
    Uri Root(Uri transparencyUrl);

    /// <summary>
    /// Where the index may be when <see cref="Root"/> is not found or shows none of the sections: the other address the
    /// platform gives it. Null when there is none.
    /// </summary>
    Uri? OtherRoot(Uri transparencyUrl) => null;

    /// <summary>The index, for a portal whose first page has no link a program can follow; the page itself for the others.</summary>
    Task<WebPage> IndexAsync(PoliteFetcher web, WebPage root, CancellationToken cancellationToken) => Task.FromResult(root);

    Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken);

    /// <summary>The same, for adapters that compare a section with the index of the portal.</summary>
    Task<SectionListing> ReadSectionAsync(PoliteFetcher web, WebPage index, Uri sectionUrl, string html, CancellationToken cancellationToken) =>
        ReadSectionAsync(web, sectionUrl, html, cancellationToken);

    /// <summary>Loads the documents of the given items when the listing does not carry them (no-op otherwise).</summary>
    Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken);
}

// ---- what the program found ----

public sealed class DiscoveryFile
{
    public int SchemaVersion { get; set; } = 1;

    public DateTimeOffset UpdatedAt { get; set; }

    public string? SectionsVersion { get; set; }

    public List<MunicipalityDiscovery> Municipalities { get; set; } = [];
}

public sealed class MunicipalityDiscovery
{
    public required string IstatCode { get; set; }

    public required string Name { get; set; }

    public required string Platform { get; set; }

    public string? TransparencyUrl { get; set; }

    public DateTimeOffset DiscoveredAt { get; set; }

    /// <summary>What stopped the whole municipality, if anything.</summary>
    public string? Problem { get; set; }

    /// <summary>Why the discovery stopped (snake_case <see cref="Util.Reason"/>), "ok" when it did not.</summary>
    public string? Reason { get; set; }

    /// <summary>Discoveries in a row that stopped: the wait before the next one grows with it.</summary>
    public int Failures { get; set; }

    /// <summary>The <see cref="ITransparencyAdapter.ReaderVersion"/> that made this discovery (1 for discoveries made before versions).</summary>
    public int ReaderVersion { get; set; } = 1;

    public List<DatasetDiscovery> Datasets { get; set; } = [];

    /// <summary>The reason of a discovery, from its problem (also for discoveries written before reasons existed).</summary>
    public static Util.Reason ReasonOf(string? problem) => problem switch
    {
        null => Util.Reason.Ok,
        _ when problem.StartsWith("no adapter", StringComparison.Ordinal) => Util.Reason.NoAdapter,
        _ when problem.Contains("no transparency address", StringComparison.Ordinal) => Util.Reason.NoTransparencyLink,
        _ when problem.Contains("none of the sections", StringComparison.Ordinal) => Util.Reason.Incomplete,
        _ => Util.Reasons.OfRequest(null, problem),
    };

    /// <summary>The site answered, and the adapter found or could read none of its sections: the platform may be another one.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool NothingRecognised =>
        Datasets.Count > 0 && Datasets.All(d => d.Outcome == Yaml.EnumText.ToSnake(DiscoveryOutcome.SectionUnreadable) || d.Outcome == Yaml.EnumText.ToSnake(DiscoveryOutcome.SectionNotFound));

    /// <summary>The discovery as the last attempt of the rotation.</summary>
    public Util.Attempt Attempt() => new(DiscoveredAt, Reason is null ? ReasonOf(Problem) : Util.Reasons.Parse(Reason), Failures);
}

/// <summary>How far the discovery got for one dataset.</summary>
public enum DiscoveryOutcome
{
    /// <summary>Editions found.</summary>
    Found,

    /// <summary>The section exists and lists publications, but none matches this dataset.</summary>
    NoMatchingItems,

    /// <summary>The section exists but is empty.</summary>
    SectionEmpty,

    /// <summary>The section lists publications of this dataset, all older than what is kept (job competitions).</summary>
    NothingRecent,

    /// <summary>The section exists but its page is not a listing the adapter can read.</summary>
    SectionUnreadable,

    /// <summary>No link with the section's name was found.</summary>
    SectionNotFound,
}

public sealed class DatasetDiscovery
{
    public required string Dataset { get; set; }

    /// <summary>snake_case <see cref="DiscoveryOutcome"/>.</summary>
    public required string Outcome { get; set; }

    public List<string> SectionUrls { get; set; } = [];

    public List<DiscoveredEdition> Editions { get; set; } = [];

    /// <summary>Publications of the section that match this dataset but whose period could not be read.</summary>
    public List<string> WithoutPeriod { get; set; } = [];

    /// <summary>Like <see cref="WithoutPeriod"/> for datasets whose titles are withheld: only how many.</summary>
    public int WithoutPeriodWithheld { get; set; }

    /// <summary>Formats of the files of withheld editions (personal data).</summary>
    public List<string> WithheldFormats { get; set; } = [];

    public string? Note { get; set; }

    /// <summary>When this dataset was read, if after the rest of the municipality (<see cref="Discoverer.CanReadInPart"/>); null: with the rest.</summary>
    public DateTimeOffset? ReadAt { get; set; }
}

public sealed class DiscoveredEdition
{
    /// <summary>"2025", "2025-Q3", "current"…</summary>
    public required string Period { get; set; }

    /// <summary>The titles give only the year where the dataset expects quarters or semesters (one file per year).</summary>
    public bool WholeYear { get; set; }

    /// <summary>Publications name people: titles and files are not kept, only their number and formats.</summary>
    public bool Withheld { get; set; }

    public int ItemCount { get; set; }

    /// <summary>Files of this edition not loaded because the municipality's request budget ran out.</summary>
    public int FilesNotLoaded { get; set; }

    public List<DiscoveredItem> Items { get; set; } = [];
}

public sealed class DiscoveredItem
{
    public required string Title { get; set; }

    public DateOnly? PublishedOn { get; set; }

    public List<DiscoveredDocument> Documents { get; set; } = [];
}
