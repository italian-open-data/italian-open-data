using System.Globalization;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// ConTrasparenza (<c>&lt;comune&gt;.contrasparenza.it/trasparenza/</c>): one index of all the sections, plain pages.
/// <list type="bullet">
/// <item>A section (<c>/trasparenza/generale/360/bilancio-preventivo</c>) lists its publications, each a page of its own
/// (<c>/trasparenza/contenuto/878/…</c>) with "Pubblicato il 13/04/2026" and the files; and its subsections, sections too.</item>
/// <item>Grants are a table of who received what. Only the years of its rows are read: they give one publication a year, the
/// page itself, never a name.</item>
/// </list>
/// </summary>
public sealed partial class ContrasparenzaAdapter : ITransparencyAdapter
{
    public string PlatformId => "contrasparenza";

    /// <summary>Subsections read at most below a section, one level down.</summary>
    public const int MaxSubsections = 8;

    public Uri Root(Uri transparencyUrl) => new(transparencyUrl, "/trasparenza/");

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        if (!sectionUrl.AbsolutePath.StartsWith("/trasparenza/", StringComparison.OrdinalIgnoreCase) || Content(html).Length == 0)
        {
            return new SectionListing { Url = sectionUrl, Recognised = false };
        }

        var items = Items(html, sectionUrl);
        foreach (var subsection in Subsections(html, sectionUrl).Take(MaxSubsections))
        {
            if (await web.GetAsync(subsection.Url, cancellationToken) is { Ok: true } page)
            {
                items.AddRange(Items(page.Html!, subsection.Url));
            }
        }

        return new SectionListing { Url = sectionUrl, Recognised = true, Items = items.DistinctBy(i => i.DocumentsKey ?? i.Title).ToList() };
    }

    public async Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken)
    {
        foreach (var item in items)
        {
            if (item.DocumentsKey is not null && Uri.TryCreate(item.DocumentsKey, UriKind.Absolute, out var url) && await web.GetAsync(url, cancellationToken) is { Ok: true } page)
            {
                item.Documents.AddRange(Files(Content(page.Html!), url));
            }
        }
    }

    internal static List<Publication> Items(string html, Uri page)
    {
        var content = Content(html);
        var items = new List<Publication>();
        foreach (var link in Markup.Links(content, page).Where(l => l.Url.AbsolutePath.Contains("/trasparenza/contenuto/", StringComparison.Ordinal)))
        {
            var published = PublishedRegex().Match(link.Text);
            var title = published.Success ? link.Text[..published.Index].Trim() : link.Text;
            if (title.Length > 0)
            {
                items.Add(new Publication { Title = title, PublishedOn = published.Success ? Markup.Date(published.Value) : null, DocumentsKey = link.Url.AbsoluteUri });
            }
        }

        foreach (var file in Files(content, page))
        {
            var item = new Publication { Title = file.Name };
            item.Documents.Add(file);
            items.Add(item);
        }

        var name = Markup.Text(HeadingRegex().Match(content).Groups[1].Value);
        foreach (var (header, rows) in Markup.Tables(content).Select(Markup.Table))
        {
            var column = header.IndexOf("data pubblicazione");
            foreach (var year in rows.Where(r => column >= 0 && column < r.Count).Select(r => Markup.Date(Markup.Text(r[column]))?.Year).OfType<int>().Distinct().OrderDescending())
            {
                var item = new Publication { Title = string.Create(CultureInfo.InvariantCulture, $"{name} {year}").Trim() };
                item.Documents.Add(new DiscoveredDocument(page.AbsoluteUri, item.Title, "HTML"));
                items.Add(item);
            }
        }

        return items;
    }

    internal static List<Markup.Link> Subsections(string html, Uri section) =>
        Markup.LatestFirst(Markup.Links(Content(html), section).Where(l => l.Url.Host == section.Host && l.Url.AbsoluteUri != section.AbsoluteUri && SectionRegex().IsMatch(l.Url.AbsolutePath)));

    private static IEnumerable<DiscoveredDocument> Files(string content, Uri page) =>
        Markup.Links(content, page).Where(l => l.Url.AbsolutePath.Contains("/documenti/allegati/", StringComparison.Ordinal)).DistinctBy(l => l.Url.AbsoluteUri)
            .Select(l => new DiscoveredDocument(l.Url.AbsoluteUri, l.Text.Length > 0 ? l.Text : "allegato", TitleParser.Format(Uri.UnescapeDataString(l.Url.AbsolutePath))));

    /// <summary>From the page's path ("sei qui:") to the footer: the menu of all the sections is left out.</summary>
    private static string Content(string html) => Markup.Between(Markup.Clean(html), "\"sei qui:\"", "<footer");

    [GeneratedRegex(@"\bPubblicat[oa] il \d{2}/\d{2}/\d{4}")]
    private static partial Regex PublishedRegex();

    [GeneratedRegex(@"^/trasparenza/(?:generale|specifico)/\d+/")]
    private static partial Regex SectionRegex();

    [GeneratedRegex(@"<h[1-4]\b[^>]*>(.*?)</h[1-4]>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex HeadingRegex();
}
