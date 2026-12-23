using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// APKAPPA Hypersic, the transparency portal of the "servizi online" (ASP.NET) of many municipalities, hosted by
/// the municipality (portalehypersic.comune.foggia.it, servizionline.comune.manfredonia.fg.it) or by the vendor
/// (servizionline.*.hypersicapp.net/cms&lt;comune&gt;/).
/// <list type="bullet">
/// <item>The index, <c>trasparenzaamministrativa.aspx</c>, links every section with its Allegato 1 name:
/// <c>trasparenzaamministrativadocs.aspx?CP=&lt;id&gt;</c>.</item>
/// <item>A section lists its publications in groups ("Bilancio di Previsione", "Anno 2025"…), each with a title,
/// a date and a link to its page, <c>trasparenzaamministrativadettaglio.aspx?CP=&lt;id&gt;&amp;CDOC=&lt;id&gt;</c>.
/// There is no paging: the whole section is one page.</item>
/// <item>A publication's page lists its files, <c>getfile.aspx?ref=&lt;id&gt;</c>, each with a label.</item>
/// </list>
/// The portal keeps an ASP.NET session: a section opened without one redirects through the index and back,
/// which works for any client that keeps cookies, as a browser does.
/// </summary>
public sealed partial class HypersicAdapter : ITransparencyAdapter
{
    public string PlatformId => "apkappa-hypersic";

    /// <summary>2: the index of the sections, when the municipality's site links another page of the portal.</summary>
    public int ReaderVersion => 2;

    public Uri Root(Uri transparencyUrl) => transparencyUrl;

    /// <summary>The survey may have found the portal's list of services or a single register: the index has one address on every portal.</summary>
    public Uri? OtherRoot(Uri transparencyUrl) =>
        PortalRegex().Match(transparencyUrl.AbsolutePath) is { Success: true } m ? new Uri(transparencyUrl, $"{m.Value}portale/trasparenza/trasparenzaamministrativa.aspx") : null;

    /// <summary>The folder of a municipality's portal on the shared servers.</summary>
    [GeneratedRegex(@"^/cms[^/]+/", RegexOptions.IgnoreCase)]
    private static partial Regex PortalRegex();

    /// <summary>Subsections read at most per section: municipalities add their own third level ("Conto annuale del personale").</summary>
    public const int MaxSubsections = 12;

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        var listing = Read(sectionUrl, html);
        if (!listing.Recognised)
        {
            return listing;
        }

        // The publications of the subsections belong to the section; one level only.
        var subsections = Subsections(html, sectionUrl).ToList();
        foreach (var (url, name) in subsections.Take(MaxSubsections))
        {
            var page = await web.GetAsync(url, cancellationToken);
            if (!page.Ok)
            {
                continue;
            }

            foreach (var item in Read(url, page.Html!, name).Items)
            {
                listing.Items.Add(item);
            }
        }

        return subsections.Count <= MaxSubsections
            ? listing
            : new SectionListing
            {
                Url = listing.Url,
                Recognised = true,
                Items = listing.Items,
                Note = $"only the first {MaxSubsections} of {subsections.Count} subsections read",
            };
    }

    /// <summary>The municipality's own subsections of a section (the "Sottosezioni" box), without repeats.</summary>
    internal static IEnumerable<(Uri Url, string Name)> Subsections(string html, Uri sectionUrl)
    {
        var start = html.IndexOf("title=\"Sottosezioni\"", StringComparison.Ordinal);
        if (start < 0)
        {
            yield break;
        }

        var end = html.IndexOf("</article>", start, StringComparison.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match a in AnchorRegex().Matches(end < 0 ? html[start..] : html[start..end]))
        {
            var href = WebUtility.HtmlDecode(a.Groups[1].Value);
            if (!href.Contains("trasparenzaamministrativadocs.aspx", StringComparison.OrdinalIgnoreCase)
                || !Uri.TryCreate(sectionUrl, href, out var url) || url.Host != sectionUrl.Host || !seen.Add(url.AbsoluteUri))
            {
                continue;
            }

            yield return (url, Text(a.Groups[2].Value));
        }
    }

    /// <param name="context">For a subsection: its name, which tells what its publications are.</param>
    internal static SectionListing Read(Uri sectionUrl, string html, string? context = null)
    {
        // Every page of the portal's transparency area is built in this container; the error page is not.
        if (!html.Contains("trasparenza_container", StringComparison.Ordinal))
        {
            return new SectionListing { Url = sectionUrl, Recognised = false };
        }

        var items = new List<Publication>();
        string? group = null;
        var position = 0;
        foreach (Match block in BlockRegex().Matches(html))
        {
            // The group heading that precedes this publication, if any.
            foreach (Match heading in GroupRegex().Matches(html[position..block.Index]))
            {
                group = Text(heading.Groups[1].Value);
            }

            position = block.Index + block.Length;
            var link = DetailLinkRegex().Match(block.Value);
            if (!link.Success || !Uri.TryCreate(sectionUrl, WebUtility.HtmlDecode(link.Groups[1].Value), out var detail))
            {
                continue;
            }

            var title = TitleRegex().Match(block.Value) is { Success: true } t ? Text(t.Groups[1].Value) : string.Empty;
            items.Add(new Publication
            {
                Title = Combine(Combine(title, group), context),
                PublishedOn = Date(block.Value, "Pubblicato il"),
                ModifiedOn = Date(block.Value, "Aggiornato al"),
                DocumentsKey = detail.AbsoluteUri,
            });
        }

        return new SectionListing { Url = sectionUrl, Recognised = true, Items = items };
    }

    public async Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken)
    {
        foreach (var item in items)
        {
            if (item.DocumentsKey is null || !Uri.TryCreate(item.DocumentsKey, UriKind.Absolute, out var url))
            {
                continue;
            }

            var page = await web.GetAsync(url, cancellationToken);
            if (page.Ok)
            {
                item.Documents.AddRange(Documents(page.Html!, page.FinalUrl ?? url));
            }
        }
    }

    /// <summary>The files of a publication's page: links of its "Allegati" list.</summary>
    internal static IEnumerable<DiscoveredDocument> Documents(string html, Uri pageUrl)
    {
        var start = html.IndexOf("_allegati\"", StringComparison.Ordinal);
        if (start < 0)
        {
            yield break;
        }

        var end = html.IndexOf("</article>", start, StringComparison.Ordinal);
        var list = end < 0 ? html[start..] : html[start..end];
        foreach (Match a in AnchorRegex().Matches(list))
        {
            var href = WebUtility.HtmlDecode(a.Groups[1].Value);
            if (href.StartsWith('#') || href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)
                || !Uri.TryCreate(pageUrl, href, out var url) || url.Scheme is not ("http" or "https"))
            {
                continue;
            }

            var label = LabelRegex().Match(a.Groups[2].Value) is { Success: true } l ? Text(l.Groups[1].Value) : Text(a.Groups[2].Value);
            yield return new DiscoveredDocument(url.AbsoluteUri, label.Length > 0 ? label : url.AbsoluteUri, TitleParser.Format(label) ?? TitleParser.Format(url.AbsolutePath));
        }
    }

    /// <summary>
    /// "File Scaricabili · Dati sui pagamenti 2026": the group says what a generic title does not. The title comes
    /// first, so a period in the title wins over one in the group ("Rendiconto 2023" in "Anno 2024").
    /// </summary>
    internal static string Combine(string title, string? group)
    {
        if (string.IsNullOrWhiteSpace(group))
        {
            return title;
        }

        if (title.Length == 0)
        {
            return group;
        }

        var t = SectionNames.Normalize(title);
        var g = SectionNames.Normalize(group);
        return t.Contains(g, StringComparison.Ordinal) ? title : $"{title} · {group}";
    }

    private static DateOnly? Date(string block, string label)
    {
        var match = Regex.Match(block, Regex.Escape(label) + @"\s*(\d{2}/\d{2}/\d{4})", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        return match.Success && DateOnly.TryParseExact(match.Groups[1].Value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;
    }

    private static string Text(string html) =>
        string.Join(' ', WebUtility.HtmlDecode(TagRegex().Replace(html, " ")).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>One publication of a section: a list item up to the next one.</summary>
    [GeneratedRegex(@"<li\b.*?</li>", RegexOptions.Singleline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex BlockRegex();

    [GeneratedRegex(@"class=""accordion-header"".*?<span class=""fs-5[^""]*"">(.*?)</span>", RegexOptions.Singleline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex GroupRegex();

    [GeneratedRegex(@"href=""([^""]*trasparenzaamministrativadettaglio\.aspx\?[^""]*)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DetailLinkRegex();

    [GeneratedRegex(@"<div class=""text-dark fs-6"">(.*?)</div>", RegexOptions.Singleline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TitleRegex();

    [GeneratedRegex(@"<a\b[^>]*\bhref=""([^""]+)""[^>]*>(.*?)</a>", RegexOptions.Singleline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex AnchorRegex();

    [GeneratedRegex(@"<div class=""text-dark fs-6[^""]*""[^>]*>(.*?)</div>", RegexOptions.Singleline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LabelRegex();

    [GeneratedRegex(@"<[^>]+>", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TagRegex();
}
