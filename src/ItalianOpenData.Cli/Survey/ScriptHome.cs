using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Survey;

/// <summary>
/// The link to "Amministrazione trasparente" of sites whose home page is built by JavaScript, read where the page itself
/// takes it, without running anything:
/// <list type="bullet">
/// <item>MyPortal of the Veneto Region: the menus are in the site's script, <c>/build.js</c>
/// (<c>{url:"https://…",label:"Amministrazione trasparente"}</c>). The version of Emilia-Romagna takes them from
/// <c>/myportal/</c>, which its robots.txt forbids: closed (<see cref="ContentAddress"/>).</item>
/// <item>ActaInfo (municipalities of the province of Teramo above all): <c>/env.js</c> says where the site's data are,
/// and <c>api/organization/</c> there has <c>amm_trasp_link</c>.</item>
/// <item>Volto, the front end of Plone (io-Comune: the provinces of Modena and Reggio Emilia above all): the menus and the
/// footer are data inside the page, <c>window.__data</c>.</item>
/// <item>Sites at <c>/sito/</c> (<c>kprt-root</c>, or <c>app-root</c> in newer ones) take everything from <c>/kapi</c>, which nearly all forbid: closed.</item>
/// <item>Comunix (gem2go, municipalities of Alto Adige): the link is added to the page after it is shown, always to the same address.</item>
/// <item>Sites that show the contents of a Drupal (Padova): the section is a page of the site, when its data has it
/// (<see cref="Discovery.Adapters.DrupalEntityAdapter"/>).</item>
/// </list>
/// </summary>
public static partial class ScriptHome
{
    /// <summary>
    /// The address below which the page's content is, when the page has none of it and the site's robots.txt may forbid it;
    /// null for a site of another kind.
    /// </summary>
    public static Uri? ContentAddress(string html, Uri page) =>
        html.Contains("cookieconsent-myportal", StringComparison.Ordinal) ? new Uri(page, "/myportal/")
        : html.Contains("<kprt-root", StringComparison.Ordinal) || IsSito(html) ? new Uri(page, "/kapi/api/")
        : null;

    private static bool IsSito(string html) => html.Contains("<base href=\"/sito/\"", StringComparison.Ordinal) && html.Contains("assets/env.js", StringComparison.Ordinal);

    /// <summary>The links the page would show, as far as they are about transparency; empty when the site is of another kind.</summary>
    public static async Task<IReadOnlyList<HtmlLink>> LinksAsync(PoliteFetcher web, string html, Uri page, CancellationToken cancellationToken)
    {
        if (html.Contains("MyPortal", StringComparison.OrdinalIgnoreCase) && html.Contains("src=\"/build.js\"", StringComparison.Ordinal))
        {
            var script = await web.GetScriptAsync(new Uri(page, "/build.js"), cancellationToken);
            return script.Ok ? MyPortalLinks(script.Html!, page) : [];
        }

        if (html.Contains("window.__data", StringComparison.Ordinal))
        {
            return VoltoLinks(html, page);
        }

        if (html.Contains("src=\"/env.js\"", StringComparison.Ordinal))
        {
            var settings = await web.GetScriptAsync(new Uri(page, "/env.js"), cancellationToken);
            if (settings.Ok && ActaBackend(settings.Html!, page) is { } backend)
            {
                var organization = await web.GetScriptAsync(new Uri(backend, "api/organization/"), cancellationToken);
                return organization.Ok ? ActaLinks(organization.Html!, page) : [];
            }
        }

        if (html.Contains("comunixAgid", StringComparison.OrdinalIgnoreCase))
        {
            return [new HtmlLink("Amministrazione trasparente", new Uri(page, "/Hp/AmministrazioneTrasparente"))];
        }

        if (html.Contains("<app-root", StringComparison.Ordinal) && !IsSito(html))
        {
            var section = new Uri(page, Discovery.Adapters.DrupalEntityAdapter.SectionPath);
            return (await DrupalContentsAsync(web, html, section, cancellationToken)).Count > 0 ? [new HtmlLink("Amministrazione trasparente", section)] : [];
        }

        return [];
    }

    internal static IReadOnlyList<HtmlLink> MyPortalLinks(string script, Uri page) =>
        MenuEntryRegex().Matches(script)
            .Select(m => (Url: m.Groups["url"].Value, Label: m.Groups["label"].Value))
            .Where(l => l.Label.Contains("trasparen", StringComparison.OrdinalIgnoreCase))
            .Distinct()
            .Select(l => Uri.TryCreate(page, l.Url, out var url) && url.Scheme is "http" or "https" ? new HtmlLink(l.Label, url) : (HtmlLink?)null)
            .OfType<HtmlLink>()
            .ToList();

    /// <summary>
    /// The links in the data of a Volto page: pages and links of the site (<c>{"@id":"…","remoteUrl":"…","title":"…"}</c>, where
    /// <c>remoteUrl</c> is where a link leads), and the HTML of the footer, kept as text.
    /// </summary>
    internal static IReadOnlyList<HtmlLink> VoltoLinks(string html, Uri page)
    {
        var data = html[html.IndexOf("window.__data", StringComparison.Ordinal)..]
            .Replace("\\u002F", "/", StringComparison.OrdinalIgnoreCase).Replace("\\u003C", "<", StringComparison.OrdinalIgnoreCase)
            .Replace("\\u003E", ">", StringComparison.OrdinalIgnoreCase);
        var links = HtmlLinks.Anchors(data.Replace("\\\"", "\"", StringComparison.Ordinal), page).Where(HtmlLinks.IsTransparency).ToList();
        foreach (Match title in VoltoTitleRegex().Matches(data))
        {
            var start = data.LastIndexOf("{\"@id\":\"", title.Index, Math.Min(title.Index, MaxVoltoItem), StringComparison.Ordinal);
            if (start < 0)
            {
                continue;
            }

            var item = data[start..title.Index];
            var remote = item.LastIndexOf("\"remoteUrl\":\"", StringComparison.Ordinal);
            var address = remote >= 0 ? item[(remote + 13)..] : item[8..];
            var end = address.IndexOf('"', StringComparison.Ordinal);
            if (end > 0 && Uri.TryCreate(page, address[..end], out var url) && url.Scheme is "http" or "https")
            {
                links.Add(new HtmlLink(title.Groups[1].Value, url));
            }
        }

        // The portal itself rather than the site's page about it, when the data have both.
        return links.Distinct().OrderBy(l => HtmlLinks.SameSite(l.Url.Host, page.Host) ? 1 : 0).ToList();
    }

    /// <summary>What a page of a Volto site has below it, from the site's own data (Plone's API); empty for a site of another kind.</summary>
    public static async Task<IReadOnlyList<HtmlLink>> VoltoContentsAsync(PoliteFetcher web, string html, Uri page, CancellationToken cancellationToken)
    {
        if (!html.Contains("window.__data", StringComparison.Ordinal))
        {
            return [];
        }

        var answer = await web.GetScriptAsync(Discovery.Adapters.PloneAdapter.Data(page, "/@search?path.depth=2&b_size=300&metadata_fields=getRemoteUrl"), cancellationToken);
        return answer.Ok && Discovery.Adapters.PloneAdapter.Contents(answer.Html!) is { } contents
            ? HtmlLinks.Anchors(Discovery.Adapters.PloneAdapter.Index(contents.Items), page)
            : [];
    }

    /// <summary>What a page has below it on a site that shows the contents of a Drupal; empty for a site of another kind.</summary>
    public static async Task<IReadOnlyList<HtmlLink>> DrupalContentsAsync(PoliteFetcher web, string html, Uri page, CancellationToken cancellationToken)
    {
        if (!html.Contains("<app-root", StringComparison.Ordinal))
        {
            return [];
        }

        var answer = await web.GetScriptAsync(Discovery.Adapters.DrupalEntityAdapter.Data(page), cancellationToken);
        return answer.Ok && Discovery.Adapters.DrupalEntityAdapter.Parse(answer.Html!, page) is { } contents ? contents.Below.Select(b => b.Link).ToList() : [];
    }

    /// <summary>Characters an item of the data may take before its title.</summary>
    private const int MaxVoltoItem = 4000;

    /// <summary>Where the site's data are; only on the municipality's own domain.</summary>
    internal static Uri? ActaBackend(string settings, Uri page) =>
        BackendRegex().Match(settings) is { Success: true } m && Uri.TryCreate(m.Groups[1].Value, UriKind.Absolute, out var url) && url.Scheme is "https"
        && url.Host.EndsWith(page.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? page.Host[4..] : page.Host, StringComparison.OrdinalIgnoreCase) ? url : null;

    internal static IReadOnlyList<HtmlLink> ActaLinks(string organization, Uri page) =>
        ActaLinkRegex().Match(organization) is { Success: true } m && Uri.TryCreate(page, m.Groups[1].Value.Replace("\\/", "/", StringComparison.Ordinal), out var url) && url.Scheme is "http" or "https"
            ? [new HtmlLink("Amministrazione trasparente", url)]
            : [];

    /// <summary>The address comes first in some sites and last in others, after the label and at times a description.</summary>
    [GeneratedRegex(@"\burl:""(?<url>[^""]+)"",label:""(?<label>[^""]*)""|\blabel:""(?<label>[^""]*)"",(?:description:""[^""]*"",)?url:""(?<url>[^""]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex MenuEntryRegex();

    [GeneratedRegex(@"""title"":""([^""]{0,60}amministrazione trasparente[^""]{0,60})""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VoltoTitleRegex();

    [GeneratedRegex(@"AUTH_BACKEND_BASE_URL:\s*""([^""]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex BackendRegex();

    [GeneratedRegex(@"""amm_trasp_link"":\s*""([^""]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex ActaLinkRegex();
}
