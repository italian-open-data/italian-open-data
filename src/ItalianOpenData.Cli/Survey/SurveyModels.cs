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

/// <summary>The last survey of every municipality; the site publishes it as survey.json.</summary>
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

    /// <summary>
    /// Why this municipality cannot be read by itself (snake_case <see cref="Util.Reason"/>): "ok" when it can.
    /// Decides who must act and when the survey tries again.
    /// </summary>
    public string? Reason { get; set; }

    /// <summary>Surveys in a row that ended with a reason other than "ok": the wait before the next one grows with it.</summary>
    public int Failures { get; set; }

    /// <summary>
    /// For an unknown platform only: the version of the platforms catalog that did not recognise it. A newer catalog
    /// may, so the municipality is surveyed again as soon as the catalog changes, not when its entry gets old.
    /// </summary>
    public string? PlatformsVersion { get; set; }

    /// <summary>Takes what another entry says of the section, its result included; the website stays.</summary>
    public void TakeSection(SurveyEntry other)
    {
        Result = other.Result;
        Problem = other.Problem;
        TransparencyUrl = other.TransparencyUrl;
        TransparencyDns = other.TransparencyDns;
        TransparencyHttpStatus = other.TransparencyHttpStatus;
        TransparencyPlatform = other.TransparencyPlatform;
        TransparencyGenerator = other.TransparencyGenerator;
        Adapter = other.Adapter;
    }
}

public static class SurveyReasons
{
    /// <summary>The reason of a survey entry, from what the survey found (also for entries written before reasons existed).</summary>
    public static Util.Reason Of(SurveyEntry entry)
    {
        var problem = entry.Problem ?? string.Empty;
        if (entry.Result == Yaml.EnumText.ToSnake(SurveyClass.RobotsBlocked))
        {
            return Util.Reason.RobotsTxt;
        }

        if (entry.Result == Yaml.EnumText.ToSnake(SurveyClass.WebsiteUnreachable))
        {
            return Util.Reasons.OfRequest(entry.WebsiteHttpStatus is >= 400 ? entry.WebsiteHttpStatus : null, problem);
        }

        if (problem.StartsWith("transparency page:", StringComparison.Ordinal) && entry.TransparencyHttpStatus is null or >= 400)
        {
            return Util.Reasons.OfRequest(entry.TransparencyHttpStatus, problem);
        }

        if (entry.Result == Yaml.EnumText.ToSnake(SurveyClass.NoTransparencyLink))
        {
            return Util.Reason.NoTransparencyLink;
        }

        if (entry.Result == Yaml.EnumText.ToSnake(SurveyClass.UnknownPlatform))
        {
            return Util.Reason.UnknownPlatform;
        }

        return entry.Adapter == "available" ? Util.Reason.Ok : Util.Reason.NoAdapter;
    }

    /// <summary>The stored reason, or the one worked out from the entry.</summary>
    public static Util.Reason ReasonOf(this SurveyEntry entry) => entry.Reason is null ? Of(entry) : Util.Reasons.Parse(entry.Reason);

    /// <summary>The entry as the last attempt of the rotation.</summary>
    public static Util.Attempt Attempt(this SurveyEntry entry) => new(entry.SurveyedAt, entry.ReasonOf(), entry.Failures);

    /// <summary>
    /// The last attempt as the rotation sees it: none (due at once) when the catalog has changed since, for an unknown platform,
    /// for a home page without the link, for a wrong address and for a platform whose adapter then recognised nothing on the site (<paramref name="misread"/>): it may be another one.
    /// </summary>
    public static Util.Attempt? Attempt(this SurveyEntry entry, string platformsVersion, bool misread = false) =>
        (misread || OfficialAddress.IsWrong(entry) || entry.ReasonOf() is Util.Reason.UnknownPlatform or Util.Reason.NoTransparencyLink) && entry.PlatformsVersion != platformsVersion ? null : entry.Attempt();
}
