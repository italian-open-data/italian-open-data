using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// Asmenet, the transparency portal of the ASMEL consortium, built on AV2 Framework
/// (<c>trasparenza&lt;nome&gt;.asmenet.it</c>, <c>asmecal.it</c> in Calabria, or a copy on the municipality's own domain).
/// <list type="bullet">
/// <item>The home page lists the Allegato 1 sections, <c>index.php?action=index&amp;p=&lt;id&gt;</c>; a section page lists
/// its subsections the same way, in the content column (<c>id="col1"</c>; the right column repeats the whole tree).</item>
/// <item>A subsection may hold further subsections (a year, "annuale" and "trimestrale"...) and a table,
/// <c>tabella_risultati</c>, with every row in the page (the pager is client-side): publication date, update date,
/// obligation, subject, notes and the attached files, <c>index.php?...&amp;event=vediallegato&amp;...</c>.</item>
/// <item>robots.txt forbids only <c>/cache/</c>.</item>
/// </list>
/// </summary>
public sealed partial class AsmenetAdapter : ITransparencyAdapter
{
    public string PlatformId => "asmenet-av2";

    /// <summary>2: older portals, where "Opere pubbliche" is one list without subsections; names of sections written in another way.</summary>
    public int ReaderVersion => 2;

    public bool ReadsMoreOf(DatasetDiscovery previous) =>
        previous is { Outcome: "section_not_found", Dataset: "A09" or "A12" or "A14" or "A18" or "A20" or "A22" or "A25" or "A30" };

    public bool ListsWithoutSubsections(string html, Uri url) => TableRegex().IsMatch(Content(html)) && !Subsections(html, url).Any();

    /// <summary>Subsections read at most per section, over all levels.</summary>
    public const int MaxSubsections = 12;

    /// <summary>Levels of subsections followed below a section.</summary>
    public const int MaxDepth = 2;

    public Uri Root(Uri transparencyUrl) => new(transparencyUrl, "/");

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        var listing = Read(sectionUrl, html);
        if (!listing.Recognised)
        {
            return listing;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal) { PageId(sectionUrl) ?? sectionUrl.AbsoluteUri };
        var queue = new Queue<(Uri Url, string Name, int Depth)>();
        foreach (var (url, name) in Subsections(html, sectionUrl))
        {
            queue.Enqueue((url, name, 1));
        }

        var read = 0;
        var skipped = 0;
        while (queue.Count > 0)
        {
            var (url, name, depth) = queue.Dequeue();
            if (!seen.Add(PageId(url) ?? url.AbsoluteUri))
            {
                continue;
            }

            if (read == MaxSubsections)
            {
                skipped++;
                continue;
            }

            var page = await web.GetAsync(url, cancellationToken);
            read++;
            if (!page.Ok)
            {
                continue;
            }

            listing.Items.AddRange(Read(url, page.Html!, name).Items);
            if (depth < MaxDepth)
            {
                foreach (var (child, childName) in Subsections(page.Html!, url))
                {
                    queue.Enqueue((child, childName, depth + 1));
                }
            }
        }

        return skipped == 0
            ? listing
            : new SectionListing { Url = listing.Url, Recognised = true, Items = listing.Items, Note = $"only {MaxSubsections} subsections read ({skipped} older left)" };
    }

    public Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken) =>
        Task.CompletedTask; // the files come with the listing

    /// <summary>The rows of a section page's table, one publication each; recognised when the page is an AV2 page.</summary>
    internal static SectionListing Read(Uri sectionUrl, string html, string? context = null)
    {
        if (!html.Contains("AV2 Framework", StringComparison.OrdinalIgnoreCase) && !html.Contains("id=\"col1\"", StringComparison.Ordinal))
        {
            return new SectionListing { Url = sectionUrl, Recognised = false };
        }

        var items = new List<Publication>();
        var content = Content(html);
        var table = TableRegex().Match(content);
        if (table.Success)
        {
            foreach (Match row in RowRegex().Matches(table.Value))
            {
                var cells = CellRegex().Matches(row.Groups[1].Value).Select(c => c.Groups[1].Value).ToList();
                if (cells.Count < 6)
                {
                    continue;
                }

                var obligation = Text(cells[2]);
                var subject = Text(cells[3]);
                var notes = Text(cells[4]);
                var title = new[] { subject, notes, obligation }.FirstOrDefault(t => t.Length > 0);
                if (title is null)
                {
                    continue;
                }

                if (context is not null && !Normalize(title).Contains(Normalize(context), StringComparison.Ordinal) && !Normalize(notes).Contains(Normalize(context), StringComparison.Ordinal))
                {
                    title = $"{title} · {context}";
                }

                var item = new Publication
                {
                    Title = title,
                    Content = notes.Length > 0 && notes != subject ? notes : null,
                    PublishedOn = Date(cells[0]),
                    ModifiedOn = Date(cells[1]),
                };
                foreach (Match a in AttachmentRegex().Matches(cells[5]))
                {
                    var name = Text(a.Groups[2].Value);
                    var url = new Uri(sectionUrl, WebUtility.HtmlDecode(a.Groups[1].Value));
                    item.Documents.Add(new DiscoveredDocument(url.AbsoluteUri, name.Length > 0 ? name : "allegato", TitleParser.Format(name)));
                }

                items.Add(item);
            }
        }

        return new SectionListing { Url = sectionUrl, Recognised = true, Items = items };
    }

    /// <summary>
    /// The subsections a section page lists in its content column: those without a year in their name first
    /// ("Indicatore annuale", which hold the current rows), then the newest years.
    /// </summary>
    internal static IEnumerable<(Uri Url, string Name)> Subsections(string html, Uri sectionUrl)
    {
        var self = PageId(sectionUrl);
        var found = new List<(Uri Url, string Name)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match a in SubsectionRegex().Matches(Content(html)))
        {
            var url = new Uri(sectionUrl, WebUtility.HtmlDecode(a.Groups[1].Value));
            var id = PageId(url);
            var name = Text(a.Groups[2].Value);
            if (id is null || id == self || id == "1" || name.Length == 0 || !seen.Add(id))
            {
                continue;
            }

            found.Add((url, name));
        }

        return found.OrderBy(s => LatestYear(s.Name) == 0 ? 0 : 1).ThenByDescending(s => LatestYear(s.Name));
    }

    /// <summary>The latest year a name mentions, 0 if none.</summary>
    internal static int LatestYear(string name) =>
        YearRegex().Matches(name).Select(m => int.Parse(m.Value, CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Max();

    /// <summary>The content column: the right column repeats the whole tree and must not be read as subsections.</summary>
    private static string Content(string html)
    {
        var start = html.IndexOf("id=\"col1\"", StringComparison.Ordinal);
        if (start < 0)
        {
            return html;
        }

        var end = html.IndexOf("id=\"col3\"", start, StringComparison.Ordinal);
        return end < 0 ? html[start..] : html[start..end];
    }

    private static string? PageId(Uri url) => PageIdRegex().Match(url.Query) is { Success: true } m ? m.Groups[1].Value : null;

    private static DateOnly? Date(string cell) =>
        DateRegex().Match(Text(cell)) is { Success: true } m && DateOnly.TryParseExact(m.Value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static string Normalize(string text) => text.ToLowerInvariant();

    private static string Text(string html) =>
        WhitespaceRegex().Replace(WebUtility.HtmlDecode(TagRegex().Replace(html, " ")), " ").Trim();

    [GeneratedRegex(@"<table\b[^>]*id=""tabella_risultati"".*?</table>", RegexOptions.Singleline)]
    private static partial Regex TableRegex();

    [GeneratedRegex(@"<tr>\s*(<td\b.*?)</tr>", RegexOptions.Singleline)]
    private static partial Regex RowRegex();

    [GeneratedRegex(@"<td\b[^>]*>(.*?)</td>", RegexOptions.Singleline)]
    private static partial Regex CellRegex();

    [GeneratedRegex(@"<a\b[^>]*href=""([^""]*event=vediallegato[^""]*)""[^>]*>(.*?)</a>", RegexOptions.Singleline)]
    private static partial Regex AttachmentRegex();

    [GeneratedRegex(@"<a\b[^>]*href=""((?:index\.php)?\?action=index&(?:amp;)?p=\d+)""[^>]*>(.*?)</a>", RegexOptions.Singleline)]
    private static partial Regex SubsectionRegex();

    [GeneratedRegex(@"(?:^|[?&])p=(\d+)(?:&|$)")]
    private static partial Regex PageIdRegex();

    [GeneratedRegex(@"\b\d{2}/\d{2}/\d{4}\b")]
    private static partial Regex DateRegex();

    [GeneratedRegex(@"\b(?:19|20)\d{2}\b")]
    private static partial Regex YearRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
