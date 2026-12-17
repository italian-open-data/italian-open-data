namespace ItalianOpenData.Survey;

/// <summary>What the survey concluded about a municipality.</summary>
public enum SurveyClass
{
    /// <summary>The transparency platform is known: `iod` can (or will be able to) read it by itself.</summary>
    KnownPlatform,

    /// <summary>Reachable, but the platform is not in catalog/platforms.yaml: a person or the AI must study it.</summary>
    UnknownPlatform,

    /// <summary>The website works but no "Amministrazione trasparente" link was found on its home page.</summary>
    NoTransparencyLink,

    /// <summary>
    /// The site's robots.txt forbids automated access to the pages we need. The platform may still be known
    /// (from robots.txt and the Server header), but reading the content needs the municipality's permission
    /// or another source: not a job for the AI.
    /// </summary>
    RobotsBlocked,

    /// <summary>The website could not be opened.</summary>
    WebsiteUnreachable,
}

/// <summary>survey/latest.json</summary>
public sealed class SurveyFile
{
    public int SchemaVersion { get; set; } = 1;

    public DateTimeOffset UpdatedAt { get; set; }

    public string Source { get; set; } = IndicePa.Attribution;

    public string? PlatformsVersion { get; set; }

    public List<SurveyEntry> Municipalities { get; set; } = [];
}

public sealed class SurveyEntry
{
    public required string IstatCode { get; set; }

    public required string Name { get; set; }

    public string? IpaCode { get; set; }

    public DateTimeOffset SurveyedAt { get; set; }

    /// <summary>survey class, snake_case (see <see cref="SurveyClass"/>).</summary>
    public required string Result { get; set; }

    /// <summary>The website as written in IndicePA.</summary>
    public string? WebsiteListed { get; set; }

    /// <summary>The website after normalisation and redirects.</summary>
    public string? Website { get; set; }

    public int? WebsiteHttpStatus { get; set; }

    public string? WebsitePlatform { get; set; }

    public string? WebsiteGenerator { get; set; }

    /// <summary>The HTTP Server header of the website, when it names the hosting platform.</summary>
    public string? WebsiteServer { get; set; }

    /// <summary>For unreachable websites: the DNS answer (CNAME chain and addresses), which often names the hosting.</summary>
    public List<string>? WebsiteDns { get; set; }

    public string? TransparencyUrl { get; set; }

    /// <summary>For transparency pages that cannot be opened: the DNS answer of their host, which often names the vendor.</summary>
    public List<string>? TransparencyDns { get; set; }

    public int? TransparencyHttpStatus { get; set; }

    public string? TransparencyPlatform { get; set; }

    public string? TransparencyGenerator { get; set; }

    /// <summary>none, planned or available: can `iod` read this municipality's transparency section by itself?</summary>
    public string? Adapter { get; set; }

    /// <summary>What went wrong, in plain words, when something did.</summary>
    public string? Problem { get; set; }
}
