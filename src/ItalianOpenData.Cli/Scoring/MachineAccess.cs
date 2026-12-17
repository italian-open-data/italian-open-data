using ItalianOpenData.Survey;
using ItalianOpenData.Util;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Scoring;

/// <summary>What an automated client could not open, according to the last survey.</summary>
public enum AccessScope
{
    /// <summary>Nothing closed: the website and the transparency section could be read.</summary>
    Open,

    /// <summary>The "Amministrazione trasparente" section was closed: category A cannot be read.</summary>
    Transparency,

    /// <summary>The whole website was closed: neither category A nor B can be read.</summary>
    Website,
}

/// <summary>
/// Method v0.2: data that an automated client cannot read count as not published. The survey tells whether a
/// municipality's site was closed to robots (robots.txt, an anti-bot page, a server that refuses or resets the
/// connection) and how much of it.
/// </summary>
public sealed record MachineAccess(AccessScope Scope, string Reason, string? Problem, DateTimeOffset? SurveyedAt)
{
    public static readonly MachineAccess Open = new(AccessScope.Open, "open", null, null);

    public bool Closes(string category) => Scope switch
    {
        AccessScope.Website => category is "A" or "B",
        AccessScope.Transparency => category == "A",
        _ => false,
    };

    public static MachineAccess Of(SurveyEntry? entry)
    {
        if (entry is null)
        {
            return Open;
        }

        var problem = entry.Problem ?? string.Empty;
        var onWebsite = problem.StartsWith("website:", StringComparison.Ordinal);
        var reason = Reasons.ToText(entry.ReasonOf());

        if (entry.Result == EnumText.ToSnake(SurveyClass.RobotsBlocked) || entry.Result == EnumText.ToSnake(SurveyClass.WebsiteUnreachable))
        {
            return new MachineAccess(onWebsite || entry.Result == EnumText.ToSnake(SurveyClass.WebsiteUnreachable) ? AccessScope.Website : AccessScope.Transparency,
                reason, entry.Problem, entry.SurveyedAt);
        }

        // The home page opened, but the transparency section did not.
        if (problem.StartsWith("transparency page:", StringComparison.Ordinal) && entry.TransparencyHttpStatus is null or >= 400)
        {
            return new MachineAccess(AccessScope.Transparency, reason, entry.Problem, entry.SurveyedAt);
        }

        return Open;
    }

    /// <summary>A short sentence for people: why the data could not be read.</summary>
    public string Explanation => Reason switch
    {
        "robots_txt" => "its robots.txt forbids automated access",
        "anti_bot" => "it answers automated clients with an anti-bot page",
        "refused" => "the server refuses automated clients (HTTP 401 or 403)",
        "not_found" => "its address leads nowhere (HTTP 404)",
        "server_error" => "the server answers with an error (HTTP 5xx)",
        "rate_limited" => "the server answered \"too many requests\" (HTTP 429)",
        _ => "it cannot be opened by an automated client (no answer, or the connection is dropped)",
    };
}
