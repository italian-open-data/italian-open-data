using System.Net;
using System.Text.RegularExpressions;

namespace ItalianOpenData.Survey;

public readonly record struct HtmlLink(string Text, Uri Url);

/// <summary>Small, tolerant HTML helpers: enough to find links in real-world municipal pages, without a DOM.</summary>
public static partial class HtmlLinks
{
    [GeneratedRegex(@"<a\b([^>]*)>(.*?)</a\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex AnchorRegex();

    /// <summary>The areas of an image that lead somewhere (Longano): their text is what the image says.</summary>
    [GeneratedRegex(@"<area\b([^>]*)>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AreaRegex();

    [GeneratedRegex(@"\sdata-mainurl=""([^""]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex MainUrlRegex();

    [GeneratedRegex(@"<iframe\b[^>]*\bsrc\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex IframeRegex();

    [GeneratedRegex(@"\bhref\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HrefRegex();

    [GeneratedRegex(@"\b(?:title|aria-label|alt)\s*=\s*[""']([^""']*)[""']", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TitleRegex();

    /// <summary>Comments too, whichever starts first: a script half inside a comment would take the page with it.</summary>
    [GeneratedRegex(@"<!--.*?-->|<(script|style)\b.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex ScriptRegex();

    [GeneratedRegex(@"<[^>]+>", RegexOptions.CultureInvariant)]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex SpaceRegex();

    [GeneratedRegex(@"<meta\b[^>]*name\s*=\s*[""']generator[""'][^>]*content\s*=\s*[""']([^""']+)[""']|<meta\b[^>]*content\s*=\s*[""']([^""']+)[""'][^>]*name\s*=\s*[""']generator[""']", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GeneratorRegex();

    [GeneratedRegex(@"amm(?:inistrazione|\.)?\s*trasparente", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TransparencyTextRegex();

    [GeneratedRegex(@"trasparen", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TransparencyHrefRegex();

    /// <summary>Every link of the page with its visible text (or title), resolved against <paramref name="baseUrl"/>.</summary>
    public static IReadOnlyList<HtmlLink> Anchors(string html, Uri baseUrl)
    {
        var clean = ScriptRegex().Replace(html, " ");
        var links = new List<HtmlLink>();
        foreach (var m in AnchorRegex().Matches(clean).Concat(AreaRegex().Matches(clean)))
        {
            var attributes = m.Groups[1].Value;
            var href = HrefRegex().Match(attributes);
            if (!href.Success)
            {
                continue;
            }

            var raw = WebUtility.HtmlDecode(href.Groups[1].Success ? href.Groups[1].Value : href.Groups[2].Success ? href.Groups[2].Value : href.Groups[3].Value).Trim();

            // Menus opened by JavaScript (Maggioli JCityGov, newer versions) keep the address in data-mainurl and "#" in href.
            if ((raw.Length == 0 || raw == "#") && MainUrlRegex().Match(attributes) is { Success: true } main && main.Groups[1].Value.Length > 0)
            {
                raw = WebUtility.HtmlDecode(main.Groups[1].Value).Trim();
            }

            if (raw.Length == 0 || raw.StartsWith('#') || raw.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)
                || raw.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) || raw.StartsWith("tel:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!Uri.TryCreate(baseUrl, raw, out var url) || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
            {
                continue;
            }

            var text = Text(m.Groups[2].Value);
            if (text.Length == 0)
            {
                var title = TitleRegex().Match(attributes);
                text = title.Success ? Text(title.Groups[1].Value) : "";
            }

            links.Add(new HtmlLink(text, url));
        }

        return links;
    }

    public static IReadOnlyList<Uri> Iframes(string html, Uri baseUrl) =>
        IframeRegex().Matches(html)
            .Select(m => Uri.TryCreate(baseUrl, WebUtility.HtmlDecode(m.Groups[1].Value), out var u) ? u : null)
            .Where(u => u is not null && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps))
            .Select(u => u!)
            .ToList();

    /// <summary>
    /// The address a page sends the browser to with <c>&lt;meta http-equiv="refresh" content="0;URL=…"&gt;</c>, the
    /// HTML form of a redirect (Barletta's home page is only that), or with a script when the page is nothing but that
    /// (Cervino); null when there is none.
    /// </summary>
    public static Uri? MetaRefresh(string html, Uri pageUrl)
    {
        var m = MetaRefreshRegex().Match(html);
        if (!m.Success)
        {
            m = ScriptRedirectRegex().Match(html);
        }

        if (!m.Success)
        {
            return null;
        }

        var target = WebUtility.HtmlDecode(m.Groups[1].Value).Trim().Trim('\'', '"');
        return target.Length > 0 && Uri.TryCreate(pageUrl, target, out var url) && url.Scheme is "http" or "https" && url.AbsoluteUri != pageUrl.AbsoluteUri
            ? url
            : null;
    }

    [GeneratedRegex(@"<meta\b[^>]*http-equiv\s*=\s*[""']?refresh[""']?[^>]*content\s*=\s*[""']\s*\d+\s*;\s*url\s*=\s*([^""'>]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MetaRefreshRegex();

    /// <summary>The whole page: a script that only says where to go. With anything else in it (a cookie, a condition) it is not a redirect.</summary>
    [GeneratedRegex(@"^\s*(?:<!doctype[^>]*>\s*)?<html[^>]*>\s*(?:<head>\s*</head>\s*)?(?:<(?:head|body)[^>]*>\s*)?<script[^>]*>\s*(?:window\.|document\.|self\.|top\.)?location(?:\.href)?\s*=\s*[""']([^""']+)[""']\s*;?\s*</script>\s*(?:</(?:head|body)>\s*)?(?:<body[^>]*>\s*</body>\s*)?</html>\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ScriptRedirectRegex();

    public static string? Generator(string html)
    {
        var m = GeneratorRegex().Match(html);
        return !m.Success ? null : WebUtility.HtmlDecode(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).Trim();
    }

    /// <summary>
    /// The link to "Amministrazione trasparente": first a link whose text says so, then a link whose
    /// address contains "trasparen". Links to the same page are ignored.
    /// </summary>
    public static Uri? FindTransparencyLink(IReadOnlyList<HtmlLink> links, Uri page)
    {
        // Never the albo pretorio, even when it lives on the same portal ("…/trasparenza/albo-pretorio").
        bool NotSelf(HtmlLink l) => !SamePage(l.Url, page) && !IsAlboPretorio(l);
        var byText = links.Where(l => TransparencyTextRegex().IsMatch(l.Text) && NotSelf(l)).ToList();
        if (byText.Count > 0)
        {
            // Two links when the municipality has changed portal: "dal 01.12.2026" is the current one, "fino al 30.11.2026" the
            // archive. Otherwise the shortest text, usually the menu entry.
            return byText.OrderBy(Age).ThenBy(l => l.Text.Length).First().Url;
        }

        return links.Where(l => TransparencyHrefRegex().IsMatch(l.Url.AbsoluteUri) && NotSelf(l)).OrderBy(Age).FirstOrDefault().Url;
    }

    /// <summary>A link that says it leads to an archive ("fino al 31/12/2020"): never the section in use.</summary>
    public static bool IsArchive(HtmlLink link) => Age(link) == 3;

    /// <summary>A link that says, or whose host tells, that it leads to a section the municipality no longer keeps.</summary>
    public static bool IsPast(HtmlLink link) => Age(link) >= 2;

    /// <summary>
    /// 0 for the section "from" a date, 3 for the one "until" a date or an archive, 1 for the others; 2 for Gazzetta
    /// Amministrativa, the portal many used until about 2020 and still link at the foot of the page.
    /// </summary>
    public static int Age(HtmlLink link) =>
        ArchiveRegex().IsMatch(link.Text) ? 3
        : SinceRegex().IsMatch(link.Text) ? 0
        : link.Url.Host.EndsWith("gazzettaamministrativa.it", StringComparison.OrdinalIgnoreCase) ? 2 : 1;

    [GeneratedRegex(@"\b[fs]ino\s+al(?:l'anno)?\b|\barchivio\b|\bstoric[oa]\b|\bprecedente\b|\bvecchi[oa]\b|\bdal\b.*\d.*\bal\b.*\d|\bante\b|\bprima\s+del\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ArchiveRegex();

    [GeneratedRegex(@"\bdal(?:l'anno)?\s+(?:\d|[a-z]+\s+20\d\d)|\bnuov[oa]\b|\battuale\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SinceRegex();

    /// <summary>A link whose text says "Amministrazione trasparente".</summary>
    public static bool IsTransparency(HtmlLink link) => TransparencyTextRegex().IsMatch(link.Text);

    /// <summary>What a page says, its title included, without scripts and tags.</summary>
    public static string VisibleText(string html) => WebUtility.HtmlDecode(TagRegex().Replace(ScriptRegex().Replace(html, " "), " "));

    /// <summary>A link to the section by its text, or by an address with "amministrazione trasparente" in it.</summary>
    public static bool IsTransparencySection(HtmlLink link) =>
        IsTransparency(link) || SectionPathRegex().IsMatch(Uri.UnescapeDataString(link.Url.AbsolutePath));

    /// <summary>The address of the section itself for a page deep inside it; null for any other page.</summary>
    public static Uri? SectionAbove(Uri page) =>
        SectionPathRegex().Match(page.AbsolutePath) is { Success: true } m && page.AbsolutePath[(m.Index + m.Length)..].Trim('/').Length > 0
            ? new Uri(page, page.AbsolutePath[..(m.Index + m.Length)])
            : null;

    [GeneratedRegex(@"/amministrazione[-_ ]?trasparente(?=/|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SectionPathRegex();

    /// <summary>Whether two hosts are the same site: with and without "www." they are.</summary>
    public static bool SameSite(string a, string b) => string.Equals(WithoutWww(a), WithoutWww(b), StringComparison.OrdinalIgnoreCase);

    private static string WithoutWww(string host) => host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host;

    /// <summary>A button that shares the page on a social network: its address holds the page's own, "trasparenza" included.</summary>
    public static bool IsShare(HtmlLink link) => IsShare(link.Url);

    public static bool IsShare(Uri url) => ShareRegex().IsMatch(url.Host);

    [GeneratedRegex(@"(?:^|\.)(?:facebook|twitter|x|whatsapp|telegram|t|linkedin|pinterest|instagram)\.(?:com|me|org)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ShareRegex();

    /// <summary>
    /// A link to the albo pretorio (by its address or its text): the project never reads it. An address that ends with the
    /// transparency section is that section, even below a folder of the albo ("Amministrazione trasparente" →
    /// <c>/web/albo/menu-trasparenza</c>) or named with it ("Albo pretorio e Amministrazione trasparente" →
    /// <c>/amministrazione-trasparente</c>).
    /// </summary>
    public static bool IsAlboPretorio(HtmlLink link)
    {
        var path = Uri.UnescapeDataString(link.Url.AbsolutePath);
        var (inPath, inText) = (AlboRegex().IsMatch(path), AlboRegex().IsMatch(link.Text));
        var page = path.TrimEnd('/')[(path.TrimEnd('/').LastIndexOf('/') + 1)..];
        if (AlboRegex().IsMatch(page) || !TransparencyHrefRegex().IsMatch(page))
        {
            return inPath || inText || link.Url.Host.StartsWith("albo", StringComparison.OrdinalIgnoreCase);
        }

        return inPath ? inText || !TransparencyTextRegex().IsMatch(link.Text) : inText && !page.StartsWith("amministrazione", StringComparison.OrdinalIgnoreCase);
    }

    [GeneratedRegex(@"albo[\s_-]*(?:pretorio|on[\s_-]*line)|\balbo\b|/albo", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AlboRegex();

    /// <summary>
    /// The address written in IndicePA, as a URL: adds https:// when missing, drops a trailing dot in the host
    /// ("www.comune.x.fg.it.") and stray spaces. Returns null when nothing usable is left.
    /// </summary>
    public static Uri? NormalizeWebsite(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var text = raw.Trim();
        var separator = text.IndexOf("://", StringComparison.Ordinal);
        if (separator < 0)
        {
            text = "https://" + text;
        }
        else if (text[..separator].ToLowerInvariant() is "www" or "htp" or "htps" or "htttp" or "htttps" or "hhtp" or "hhtps")
        {
            text = "https://" + text[(separator + 3)..]; // a mistyped scheme, as in "www://comune.serrata.it"
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return null;
        }

        var builder = new UriBuilder(uri) { Host = uri.Host.TrimEnd('.').ToLowerInvariant() };
        if (builder.Uri.IsDefaultPort)
        {
            builder.Port = -1;
        }

        return builder.Uri;
    }

    private static readonly string[] ChallengeTitles =
        ["<title>One moment, please", "<title>Just a moment", "<title>Attention Required", "<title>Un momento", "<title>Bot Verification", "Verifica in corso</title>"];

    /// <summary>
    /// True for anti-bot interstitials ("One moment, please...", "Just a moment..."): small pages that only reload
    /// themselves with JavaScript. We report them; we do not try to get past them.
    /// </summary>
    public static bool IsBotChallenge(string html) =>
        html.Length < 64 * 1024 && ChallengeTitles.Any(t => html.Contains(t, StringComparison.OrdinalIgnoreCase));

    /// <summary>The same address over https (default port), or the address itself if it already is.</summary>
    public static Uri UpgradeToHttps(Uri url)
    {
        if (url.Scheme != Uri.UriSchemeHttp)
        {
            return url;
        }

        var builder = new UriBuilder(url) { Scheme = Uri.UriSchemeHttps };
        if (url.IsDefaultPort)
        {
            builder.Port = -1;
        }

        return builder.Uri;
    }

    internal static string Text(string html) =>
        SpaceRegex().Replace(WebUtility.HtmlDecode(TagRegex().Replace(html, " ")), " ").Trim();

    public static bool SamePage(Uri a, Uri b) =>
        string.Equals(a.GetLeftPart(UriPartial.Query).TrimEnd('/'), b.GetLeftPart(UriPartial.Query).TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
}
