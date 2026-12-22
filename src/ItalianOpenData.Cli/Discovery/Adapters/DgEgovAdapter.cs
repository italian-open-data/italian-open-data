using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// DG eGov PA by Datagraph (<c>dgegovpa.it/&lt;comune&gt;/AmministrazioneTrasparente/</c>), one site for every member.
/// robots.txt forbids the site and allows, name by name, the transparency pages of the members: those are read.
/// <list type="bullet">
/// <item>A section is a page (<c>Bilanci/BilancioPreventivoConsuntivo.aspx</c>) with a table of files: date, title and
/// <c>AllegatoTrasparenza.aspx?id=2466</c>, whose format is written below the title ("PDF • 1,31 Mb").</item>
/// <item>"Sottosezioni di dettaglio" are the same page with <c>?dettaglio=206</c>, often one for every year.</item>
/// </list>
/// </summary>
public sealed partial class DgEgovAdapter : ITransparencyAdapter
{
    public string PlatformId => "dg-egov";

    /// <summary>Detail pages read at most below a section.</summary>
    public const int MaxDetails = 12;

    /// <summary>Levels of detail pages (kind → year).</summary>
    public const int MaxDepth = 2;

    public Uri Root(Uri transparencyUrl) => transparencyUrl;

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        if (Content(html).Length == 0)
        {
            return new SectionListing { Url = sectionUrl, Recognised = false };
        }

        var items = Files(html, sectionUrl, null);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { sectionUrl.AbsoluteUri };
        var queue = new Queue<(Markup.Link Link, string Name, int Depth)>(Details(html, sectionUrl).Select(l => (l, l.Text, 1)));
        var read = 0;
        var left = 0;
        while (queue.TryDequeue(out var next))
        {
            if (!seen.Add(next.Link.Url.AbsoluteUri))
            {
                continue;
            }

            if (read == MaxDetails)
            {
                left++;
                continue;
            }

            read++;
            if (await web.GetAsync(next.Link.Url, cancellationToken) is not { Ok: true } page)
            {
                continue;
            }

            items.AddRange(Files(page.Html!, next.Link.Url, next.Name));
            if (next.Depth < MaxDepth)
            {
                foreach (var child in Details(page.Html!, next.Link.Url))
                {
                    queue.Enqueue((child, child.Text, next.Depth + 1));
                }
            }
        }

        return new SectionListing { Url = sectionUrl, Recognised = true, Items = items, Note = left > 0 ? $"only {MaxDetails} detail pages read ({left} left)" : null };
    }

    public Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken) =>
        Task.CompletedTask; // the files come with the listing

    /// <summary>The files of a page, one publication each; "I trimestre" in the page "Anno 2026" takes the page's name.</summary>
    internal static List<Publication> Files(string html, Uri page, string? context)
    {
        var content = Content(html);
        var links = Markup.Links(content, page).Where(l => l.Url.AbsolutePath.EndsWith("/AllegatoTrasparenza.aspx", StringComparison.OrdinalIgnoreCase)).ToList();
        var items = new List<Publication>();
        for (var i = 0; i < links.Count; i++)
        {
            var link = links[i];
            if (items.Any(x => x.Documents[0].Url == link.Url.AbsoluteUri))
            {
                continue;
            }

            var after = content[link.Index..(i + 1 < links.Count ? links[i + 1].Index : Math.Min(content.Length, link.Index + 800))];
            var before = content[(i > 0 ? links[i - 1].Index : Math.Max(0, link.Index - 500))..link.Index];
            var file = FileNameRegex().Match(link.Tag) is { Success: true } name ? name.Groups[1].Value : string.Empty;
            var title = link.Text.Length > 0 ? link.Text : file;
            if (context is not null && Markup.Year(title) == 0 && Markup.Year(context) > 0)
            {
                title = $"{title} · {context}";
            }

            var row = before.LastIndexOf("<tr", StringComparison.OrdinalIgnoreCase);
            var item = new Publication { Title = title, PublishedOn = row >= 0 ? Markup.Date(Markup.Text(before[row..])) : null };
            var format = TitleParser.Format(file) ?? (SizeRegex().Match(Markup.Text(after)) is { Success: true } size ? TitleParser.Format("file." + size.Groups[1].Value) : null);
            item.Documents.Add(new DiscoveredDocument(link.Url.AbsoluteUri, link.Text.Length > 0 ? link.Text : "documento", format));
            items.Add(item);
        }

        return items;
    }

    internal static List<Markup.Link> Details(string html, Uri page) =>
        Markup.LatestFirst(Markup.Links(Content(html), page).Where(l => l.Url.Query.Contains("dettaglio=", StringComparison.OrdinalIgnoreCase)
            && string.Equals(Name(l.Url), Name(page), StringComparison.OrdinalIgnoreCase)));

    /// <summary>The site answers without the ".aspx" its links have.</summary>
    private static string Name(Uri page) => Path.GetFileNameWithoutExtension(page.AbsolutePath);

    private static string Content(string html) => Markup.Between(Markup.Clean(html), "<main", "<footer");

    [GeneratedRegex(@"Nome file:\s*([^)""]+)\)?")]
    private static partial Regex FileNameRegex();

    [GeneratedRegex(@"\b([A-Z0-9]{3,4})\s*•")]
    private static partial Regex SizeRegex();
}
