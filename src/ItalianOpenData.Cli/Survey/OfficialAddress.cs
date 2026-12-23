using ItalianOpenData.Loading;

namespace ItalianOpenData.Survey;

/// <summary>
/// Where a municipality's website may be when the address in IndicePA is wrong: a name nobody holds any more, one with
/// another site's certificate, or a page that is not the municipality's (a domain that expired and was bought by others).
/// The .it registry keeps <c>comune.&lt;name&gt;.&lt;province&gt;.it</c> for the municipality, so whoever answers there is the
/// municipality. Never tried for a site that refuses us: another address would be a way around a closed door.
/// </summary>
public static class OfficialAddress
{
    /// <summary>Whether what the survey found says that the address itself is wrong.</summary>
    public static bool IsWrong(SurveyEntry entry) =>
        entry.Result == Yaml.EnumText.ToSnake(SurveyClass.NoTransparencyLink)
        || (entry.Result == Yaml.EnumText.ToSnake(SurveyClass.WebsiteUnreachable) && entry.Problem is { } problem
            && (problem.StartsWith(NoAddress, StringComparison.Ordinal)
                || problem.Contains("the address does not exist", StringComparison.Ordinal)
                || problem.Contains("The remote certificate is invalid", StringComparison.Ordinal)));

    /// <summary>The problem of a municipality without an address to try.</summary>
    public const string NoAddress = "no usable website address in IndicePA";

    /// <summary>
    /// The addresses to try in place of a wrong one, best first: the same with or without "www.", the reserved ones, and the
    /// same over http, as a browser would open it. Always over a valid certificate when over https.
    /// </summary>
    public static IReadOnlyList<Uri> Others(Uri? website, bool reachable, string name, string? province)
    {
        var others = new List<Uri>();
        if (website is not null && !reachable)
        {
            others.Add(new Uri($"https://{Twin(website.Host)}/"));
        }

        if (province is not null)
        {
            var hyphens = Slugs.OfArea(name);
            foreach (var host in new[] { hyphens.Replace("-", string.Empty, StringComparison.Ordinal), hyphens }.Distinct().Select(n => $"comune.{n}.{province.ToLowerInvariant()}.it"))
            {
                others.Add(new Uri($"https://www.{host}/"));
                others.Add(new Uri($"https://{host}/"));
            }
        }

        if (website is not null && !reachable)
        {
            others.Add(new Uri($"http://{website.Host}/"));
        }

        return others.Distinct().Where(u => website is null || u.Host != website.Host || (!reachable && u.Scheme == Uri.UriSchemeHttp)).ToList();
    }

    private static string Twin(string host) => host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : "www." + host;
}
