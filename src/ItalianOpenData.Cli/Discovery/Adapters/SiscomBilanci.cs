using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// "Bilancio on line", the budget portal Siscom hosts for its municipalities (A01, A02):
/// <c>www.servizipubblicaamministrazione.it/cms/pubblicazioni/Home/tabid/21138/Default.aspx?Ente=Comune di &lt;nome&gt;</c>.
/// <list type="bullet">
/// <item>A municipality's "Bilancio preventivo e consuntivo" section links it, or leads to it directly, on the sites of
/// several vendors (Siscom, ComWeb, CIC, MyCity): the discoverer reads it for every platform.</item>
/// <item>Three levels: the years ("Bilancio 2025", <c>&amp;Anno=2025</c>), the kinds of budget of a year
/// (<c>&amp;Tipo=BILANCIO PREVENTIVO</c>, <c>BILANCIO CONSUNTIVO</c>, <c>BILANCIO CONSOLIDATO</c>), the files of a kind
/// (<c>/bilanci/&lt;ente&gt;/&lt;anno&gt;/&lt;tipo&gt;/…</c>, names and extensions only: files are never opened).</item>
/// <item>Each kind of a year becomes one publication, titled so the catalog's rules place it: "Bilancio di previsione
/// 2025" (A01) or "Rendiconto 2025" (A02). The consolidated budget is no dataset of the catalog and is not read.</item>
/// </list>
/// </summary>
public static partial class SiscomBilanci
{
    /// <summary>Years read, the most recent first: the scores look at the latest editions.</summary>
    public const int Years = 3;

    /// <summary>Whether a page is the portal itself (a section can redirect to it).</summary>
    public static bool IsPortal(string html) => html.Contains("SiscomBilanciTrasparenza", StringComparison.Ordinal);

    /// <summary>Whether an address is a municipality's page on the portal.</summary>
    public static bool Is(Uri url) => url.AbsolutePath.Contains("/cms/pubblicazioni/", StringComparison.OrdinalIgnoreCase) && EnteRegex().IsMatch(url.Query);

    /// <summary>Whether an address is a file of the portal.</summary>
    public static bool IsFile(string url) => url.StartsWith("https://www.servizipubblicaamministrazione.it/", StringComparison.OrdinalIgnoreCase) && url.Contains("/bilanci/", StringComparison.OrdinalIgnoreCase);

    /// <summary>The portal's index for the municipality a section links, without year or kind; null if none is linked.</summary>
    public static Uri? Link(string html, Uri sectionUrl)
    {
        foreach (Match m in LinkRegex().Matches(html))
        {
            var href = WebUtility.HtmlDecode(m.Groups[1].Value);
            if (!Uri.TryCreate(sectionUrl, href, out var url))
            {
                continue;
            }

            var ente = EnteRegex().Match(url.OriginalString) is { Success: true } e ? Uri.UnescapeDataString(e.Groups[1].Value).Trim() : null;
            if (string.IsNullOrEmpty(ente))
            {
                continue;
            }

            // The same portal is also served as www.siscom.sm: the address the municipalities' sections mostly use is kept.
            return new Uri($"https://www.servizipubblicaamministrazione.it/cms/pubblicazioni/Home/tabid/21138/Default.aspx?Ente={Uri.EscapeDataString(ente)}");
        }

        return null;
    }

    public static async Task<SectionListing> ReadAsync(PoliteFetcher web, Uri url, string? html, CancellationToken cancellationToken)
    {
        if (html is null || YearLinks(html, url).Count == 0)
        {
            var index = await web.GetAsync(url, cancellationToken);
            if (!index.Ok)
            {
                return new SectionListing { Url = url, Recognised = false, Note = $"the budget portal did not answer: {index.Problem}" };
            }

            html = index.Html!;
        }

        if (!IsPortal(html))
        {
            return new SectionListing { Url = url, Recognised = false, Note = "the budget portal answered with another page" };
        }

        var years = YearLinks(html, url);
        var items = new List<Publication>();
        var notes = new List<string>();
        foreach (var (year, yearUrl) in years.Take(Years))
        {
            var yearPage = await web.GetAsync(yearUrl, cancellationToken);
            if (!yearPage.Ok)
            {
                notes.Add($"the budget of {year} did not answer: {yearPage.Problem}");
                continue;
            }

            foreach (var (kind, kindUrl) in KindLinks(yearPage.Html!, yearUrl))
            {
                var title = Title(kind, year);
                if (title is null)
                {
                    continue;
                }

                var kindPage = await web.GetAsync(kindUrl, cancellationToken);
                if (!kindPage.Ok)
                {
                    notes.Add($"the {kind.ToLowerInvariant()} of {year} did not answer: {kindPage.Problem}");
                    continue;
                }

                var item = new Publication { Title = title };
                item.Documents.AddRange(Files(kindPage.Html!, kindUrl));
                if (item.Documents.Count > 0)
                {
                    items.Add(item);
                }
            }
        }

        if (years.Count == 0)
        {
            notes.Add("the budget portal lists no year");
        }

        return new SectionListing { Url = url, Recognised = true, Items = items, Note = notes.Count > 0 ? string.Join("; ", notes) : null };
    }

    /// <summary>The title that places a kind of budget in the catalog; null for a kind no dataset is about.</summary>
    internal static string? Title(string kind, int year) =>
        kind.Contains("PREVENTIV", StringComparison.OrdinalIgnoreCase) ? $"Bilancio di previsione {year}"
        : kind.Contains("CONSUNTIV", StringComparison.OrdinalIgnoreCase) || kind.Contains("RENDICONT", StringComparison.OrdinalIgnoreCase) ? $"Rendiconto {year}"
        : null;

    /// <summary>The years the index links, the most recent first.</summary>
    internal static List<(int Year, Uri Url)> YearLinks(string html, Uri baseUrl) =>
        PortalLinks(html, baseUrl)
            .Where(l => !l.Query.Contains("Tipo=", StringComparison.OrdinalIgnoreCase))
            .Select(l => (Year: AnnoRegex().Match(l.Query) is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0, Url: l.Url))
            .Where(l => l.Year > 0)
            .DistinctBy(l => l.Year)
            .OrderByDescending(l => l.Year)
            .ToList();

    /// <summary>The kinds of budget a year links ("BILANCIO PREVENTIVO"), with their pages.</summary>
    internal static List<(string Kind, Uri Url)> KindLinks(string html, Uri baseUrl) =>
        PortalLinks(html, baseUrl)
            .Select(l => (Kind: TipoRegex().Match(l.Query) is { Success: true } m ? Uri.UnescapeDataString(m.Groups[1].Value).Trim() : string.Empty, l.Url))
            .Where(l => l.Kind.Length > 0)
            .DistinctBy(l => l.Kind, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>The files of one kind of budget: name and extension, never opened.</summary>
    internal static IEnumerable<DiscoveredDocument> Files(string html, Uri baseUrl)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match a in FileRegex().Matches(html))
        {
            if (Uri.TryCreate(baseUrl, WebUtility.HtmlDecode(a.Groups[1].Value), out var url) && seen.Add(url.AbsoluteUri))
            {
                var name = WhitespaceRegex().Replace(WebUtility.HtmlDecode(TagRegex().Replace(a.Groups[2].Value, " ")), " ").Trim();
                yield return new DiscoveredDocument(url.AbsoluteUri, name.Length > 0 ? name : Path.GetFileName(url.AbsolutePath), TitleParser.Format(url.AbsolutePath));
            }
        }
    }

    private static IEnumerable<(Uri Url, string Query)> PortalLinks(string html, Uri baseUrl)
    {
        foreach (Match m in LinkRegex().Matches(html))
        {
            var href = WebUtility.HtmlDecode(m.Groups[1].Value);
            if (Uri.TryCreate(baseUrl, href, out var url))
            {
                yield return (url, href);
            }
        }
    }

    [GeneratedRegex(@"href=(?:""|')([^""']*/cms/pubblicazioni/[^""]*?\bEnte=[^""]*?)(?:""|'(?=[\s>]))", RegexOptions.IgnoreCase)]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"\bEnte=([^&]*)", RegexOptions.IgnoreCase)]
    private static partial Regex EnteRegex();

    [GeneratedRegex(@"[?&]Anno=((?:19|20)\d{2})\b", RegexOptions.IgnoreCase)]
    private static partial Regex AnnoRegex();

    [GeneratedRegex(@"[?&]Tipo=([^&]*)", RegexOptions.IgnoreCase)]
    private static partial Regex TipoRegex();

    [GeneratedRegex(@"<a\b[^>]*href=""([^""]*/bilanci/[^""]+)""[^>]*>(.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex FileRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
