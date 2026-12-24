using System.Text.RegularExpressions;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Util;

/// <summary>
/// Why something could not be read (a municipality's website, its transparency section, a link). One list for the
/// survey, the discovery and the link check, so that every failure says what to do about it: who must act, and when
/// to try again.
/// </summary>
public enum Reason
{
    /// <summary>Read without problems.</summary>
    Ok,

    // --- Closed to programs: the municipality (or its vendor) must let them in ---

    /// <summary>robots.txt forbids automated clients.</summary>
    RobotsTxt,

    /// <summary>An anti-bot page ("Just a moment…") in place of the content.</summary>
    AntiBot,

    /// <summary>HTTP 401, 403 or 451: the server refuses the request.</summary>
    Refused,

    // --- The municipality must fix its site ---

    /// <summary>HTTP 404, 410 or another 4xx: the address leads nowhere (a broken link).</summary>
    NotFound,

    /// <summary>No link to "Amministrazione trasparente" a program can follow on the home page.</summary>
    NoTransparencyLink,

    /// <summary>The file was downloaded but cannot be used (empty, damaged, a web page in its place).</summary>
    Unreadable,

    // --- Our work: a person or the AI must study the platform, or write its adapter ---

    /// <summary>The transparency platform is not in catalog/platforms.yaml.</summary>
    UnknownPlatform,

    /// <summary>The platform is known but `iod` cannot read it by itself yet.</summary>
    NoAdapter,

    // --- Temporary: we try again later, more and more rarely ---

    /// <summary>HTTP 429: too many requests.</summary>
    RateLimited,

    /// <summary>HTTP 5xx.</summary>
    ServerError,

    /// <summary>No answer, connection refused or reset, DNS or TLS failure.</summary>
    Unreachable,

    /// <summary>The page was served, but incomplete (none of the expected sections on it).</summary>
    Incomplete,
}

/// <summary>Who must act for the data to be read.</summary>
public enum Remedy
{
    None,

    /// <summary>Ask the municipality, or its vendor, to let programs in.</summary>
    AskPermission,

    /// <summary>The municipality must fix its site: broken links, missing link, unusable files.</summary>
    FixSite,

    /// <summary>Our work: study the platform, write an adapter.</summary>
    OurWork,

    /// <summary>Probably temporary: we try again by ourselves.</summary>
    Wait,
}

public static partial class Reasons
{
    /// <summary>After this many failures in a row, a "temporary" failure is treated as a closed door.</summary>
    public const int PersistentAfter = 5;

    public static bool IsFailure(Reason reason) => reason != Reason.Ok;

    /// <summary>The site did not answer, or not with what it has: nothing is learned about it.</summary>
    public static bool IsTemporary(Reason reason) => reason is Reason.RateLimited or Reason.ServerError or Reason.Unreachable or Reason.Incomplete;

    public static Remedy RemedyOf(Reason reason, int failures) => reason switch
    {
        Reason.Ok => Remedy.None,
        Reason.RobotsTxt or Reason.AntiBot or Reason.Refused => Remedy.AskPermission,
        Reason.NotFound or Reason.NoTransparencyLink or Reason.Unreadable => Remedy.FixSite,
        Reason.UnknownPlatform or Reason.NoAdapter => Remedy.OurWork,
        _ => failures >= PersistentAfter ? Remedy.AskPermission : Remedy.Wait,
    };

    /// <summary>
    /// How long to wait before trying again after an attempt that ended with <paramref name="reason"/>, the
    /// <paramref name="failures"/>-th failure in a row. Temporary failures are retried after an hour, then two, four,
    /// eight… so that a site that refuses us is not asked again and again; refusals and anti-bot pages start from six
    /// hours, broken links from a day. Never longer than <paramref name="maxAge"/>, the normal refresh interval, which
    /// is also the wait after a success and after what does not change by waiting (robots.txt, a missing adapter).
    /// </summary>
    public static TimeSpan RetryAfter(Reason reason, int failures, TimeSpan maxAge)
    {
        TimeSpan? first = reason switch
        {
            _ when IsTemporary(reason) => TimeSpan.FromHours(1),
            Reason.AntiBot or Reason.Refused => TimeSpan.FromHours(6),
            Reason.NotFound => TimeSpan.FromDays(1),
            _ => null,
        };
        if (first is null)
        {
            return maxAge;
        }

        var doublings = Math.Clamp(failures - 1, 0, 20);
        var wait = first.Value * Math.Pow(2, doublings);
        return wait < maxAge ? wait : maxAge;
    }

    /// <summary>
    /// The reason of a failed request, from its HTTP status and the problem the fetcher wrote ("blocked by
    /// robots.txt", "anti-bot challenge page…", "no answer within 25 s", "TLS/certificate error…").
    /// </summary>
    public static Reason OfRequest(int? status, string? problem)
    {
        var text = problem ?? string.Empty;
        if (text.Contains("robots.txt", StringComparison.OrdinalIgnoreCase))
        {
            return Reason.RobotsTxt;
        }

        if (text.Contains("anti-bot", StringComparison.OrdinalIgnoreCase))
        {
            return Reason.AntiBot;
        }

        status ??= HttpStatusIn(text);
        return status switch
        {
            429 => Reason.RateLimited,
            401 or 403 or 451 => Reason.Refused,
            >= 500 => Reason.ServerError,
            >= 400 => Reason.NotFound,
            _ => Reason.Unreachable,
        };
    }

    /// <summary>"HTTP 404" in a problem's text.</summary>
    public static int? HttpStatusIn(string text) =>
        HttpRegex().Match(text) is { Success: true } m ? int.Parse(m.Groups[1].ValueSpan, System.Globalization.CultureInfo.InvariantCulture) : null;

    public static string ToText(Reason reason) => EnumText.ToSnake(reason);

    public static Reason Parse(string? text) =>
        text is not null && Enum.TryParse<Reason>(text.Replace("_", string.Empty, StringComparison.Ordinal), ignoreCase: true, out var reason) ? reason : Reason.Ok;

    [GeneratedRegex(@"\bHTTP (\d{3})\b")]
    private static partial Regex HttpRegex();
}
