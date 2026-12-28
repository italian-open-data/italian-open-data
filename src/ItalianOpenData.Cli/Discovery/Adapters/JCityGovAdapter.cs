using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// Maggioli JCityGov ("Trasparenza, valutazione e merito", Liferay), hosted by the vendor on
/// <c>&lt;comune&gt;.trasparenza-valutazione-merito.it</c>.
/// <list type="bullet">
/// <item>The index, <c>/web/trasparenza/trasparenza</c>, links every section with its Allegato 1 name (newer versions
/// put "#" in the links and the grid's address in <c>data-mainurl</c>, which is then the section's address):
/// <c>dettaglio-trasparenza?…current-page=&lt;menu item&gt;</c>. That page fills its content with JavaScript, but its
/// menu links carry each item's <c>data-mainurl</c> (newer versions also as script data): the publication grid,
/// <c>/web/trasparenza/papca-g/-/papca/igrid/&lt;id&gt;</c> (other kinds: <c>pab</c> for grants, <c>pas</c>…).</item>
/// <item>A grid lists the publications, newest first, 20 a page: subject, publication period, and a link to the
/// publication's page, <c>…/papca/display/&lt;id&gt;</c>.</item>
/// <item>A publication's page lists its files with their MIME type. Each download address is written in the page
/// base64-encoded and opened with JavaScript; it is an ordinary public address once decoded.</item>
/// </list>
/// Job competitions (<c>pas</c>) are a table for each call, with a row for each kind of paper: only the row "Bando" is read,
/// never those of the results and of the ranking list.
/// The <c>papca-ap</c> grids are the albo pretorio: never read.
/// The grants grid (<c>pab</c>) names beneficiaries and officials: only the year and the date of each act are read.
/// </summary>
public sealed partial class JCityGovAdapter : ITransparencyAdapter
{
    public string PlatformId => "maggioli-jcitygov";

    /// <summary>2: newer menus that link the grids only through data-mainurl. 3: portals whose index is the page of the menu.
    /// 4: the job competitions.</summary>
    public int ReaderVersion => 4;

    /// <summary>The survey may have found any page of the portal (even the albo pretorio): start from the index.</summary>
    public Uri Root(Uri transparencyUrl) => new($"https://{transparencyUrl.Authority}/web/trasparenza/trasparenza");

    /// <summary>Some portals (Chivasso, Pinerolo) have only the page of the menu.</summary>
    public Uri? OtherRoot(Uri transparencyUrl) => new($"https://{transparencyUrl.Authority}/web/trasparenza/menu-trasparenza");

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        var grid = GridUrl(sectionUrl, html);
        if (grid is null)
        {
            return new SectionListing { Url = sectionUrl, Recognised = false };
        }

        // Newer menus link the grid itself: the page in hand is the grid.
        if (grid.AbsoluteUri == sectionUrl.AbsoluteUri)
        {
            return await _grids.GetOrAdd(grid.AbsoluteUri, _ => Task.FromResult(ReadGrid(grid, html)));
        }

        // Portals link the same section under more than one address: each grid is read once per run.
        return await _grids.GetOrAdd(grid.AbsoluteUri, async _ =>
        {
            var page = await web.GetAsync(grid, cancellationToken);
            return page.Ok
                ? ReadGrid(grid, page.Html!)
                : new SectionListing { Url = grid, Recognised = false, Note = $"publication grid: {page.Problem}" };
        });
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Task<SectionListing>> _grids = new(StringComparer.Ordinal);

    /// <summary>The publication grid of the section a <c>dettaglio-trasparenza</c> page stands for; null for any other page, and for the albo pretorio.</summary>
    internal static Uri? GridUrl(Uri sectionUrl, string html)
    {
        if (GridPathRegex().IsMatch(sectionUrl.AbsolutePath))
        {
            return sectionUrl.AbsolutePath.Contains("/papca-ap/", StringComparison.Ordinal) ? null : sectionUrl;
        }

        var current = CurrentPageRegex().Match(sectionUrl.Query);
        if (!current.Success)
        {
            return null;
        }

        // The menu links carry each item's grid (every version); newer versions also have the menu as script data.
        var id = current.Groups[1].Value;
        string? main = null;
        foreach (Match a in MenuAnchorRegex().Matches(html))
        {
            var tag = a.Value;
            if (AttributeRegex("data-idmenuitem").Match(tag) is { Success: true } item && item.Groups[1].Value == id
                && AttributeRegex("data-mainurl").Match(tag) is { Success: true } url && url.Groups[1].Value.Length > 0)
            {
                main = WebUtility.HtmlDecode(url.Groups[1].Value);
                break;
            }
        }

        if (main is null)
        {
            foreach (Match m in MenuItemRegex().Matches(html))
            {
                if (m.Groups[1].Value == id)
                {
                    main = m.Groups[2].Value;
                    break;
                }
            }
        }

        return main is null || !GridPathRegex().IsMatch(main) || main.Contains("/papca-ap/", StringComparison.Ordinal)
            ? null
            : new Uri(sectionUrl, main);
    }

    private static Regex AttributeRegex(string name) => name switch
    {
        "data-idmenuitem" => IdMenuItemAttributeRegex(),
        _ => MainUrlAttributeRegex(),
    };

    /// <summary>Reads a publication grid: the <c>papca</c> kind (subject and dates) or the grants kind (year and date of the act only).</summary>
    internal static SectionListing ReadGrid(Uri gridUrl, string html)
    {
        if (gridUrl.AbsolutePath.Contains("/pas/", StringComparison.Ordinal))
        {
            var calls = Calls(gridUrl, html);
            return new SectionListing { Url = gridUrl, Recognised = calls is not null, Items = calls ?? [] };
        }

        var start = html.IndexOf("<table", StringComparison.Ordinal);
        var end = start < 0 ? -1 : html.IndexOf("</table>", start, StringComparison.Ordinal);
        if (start < 0 || end < 0 || !html.Contains("master-detail-list-line", StringComparison.Ordinal))
        {
            return new SectionListing { Url = gridUrl, Recognised = html.Contains("Nessun risultato", StringComparison.OrdinalIgnoreCase) || html.Contains("0 risultati", StringComparison.Ordinal) };
        }

        var grants = gridUrl.AbsolutePath.Contains("/pab", StringComparison.Ordinal);
        var items = new List<Publication>();
        foreach (Match row in RowRegex().Matches(html[start..end]))
        {
            var cells = row.Value;
            var detail = DisplayRegex().Match(cells) is { Success: true } d ? new Uri(gridUrl, WebUtility.HtmlDecode(d.Groups[1].Value)).AbsoluteUri : null;
            if (grants)
            {
                // Never the beneficiary, the official or the amount: the year of the benefit and the date of the act.
                var year = Cell(cells, "anno-beneficio");
                var act = Date(Cell(cells, "data-atto"));
                if (year.Length == 0 && act is null)
                {
                    continue;
                }

                items.Add(new Publication
                {
                    Title = year.Length > 0 ? $"Anno beneficio {year}" : $"Atto del {act:dd/MM/yyyy}",
                    PublishedOn = act,
                });
                continue;
            }

            var subject = Cell(cells, "oggetto");
            if (subject.Length == 0)
            {
                continue;
            }

            var period = Cell(cells, "periodo-pubblicazione"); // older versions: one column per date
            var dates = DateRegex().Matches(period.Length > 0 ? period : Cell(cells, "data-inizio-pubblicazione"));
            items.Add(new Publication
            {
                Title = subject,
                PublishedOn = dates.Count > 0 ? Date(dates[0].Value) : null,
                DocumentsKey = detail,
            });
        }

        var pages = PagesRegex().Match(html);
        return new SectionListing
        {
            Url = gridUrl,
            Recognised = true,
            Items = items,
            Note = pages.Success && pages.Groups[1].Value != "1" ? $"first page of {pages.Groups[1].Value} read (newest publications)" : null,
        };
    }

    /// <summary>
    /// The job competitions of a page: the subject, until when each is open and the files of its row "Bando". Null when the page
    /// lists something else: consultants and managers have the same tables, and those are people.
    /// </summary>
    internal static List<Publication>? Calls(Uri page, string html)
    {
        var items = new List<Publication>();
        var others = !html.Contains("bodyContainerSogg", StringComparison.Ordinal);
        foreach (var call in html.Split("table-albi-soggetto table ", StringSplitOptions.None).Skip(1))
        {
            var rows = CallRowRegex().Matches(call).GroupBy(r => Text(r.Groups[1].Value), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Groups[2].Value, StringComparer.OrdinalIgnoreCase);
            if (!rows.TryGetValue("Oggetto", out var subject) || !rows.TryGetValue("Bando", out var files))
            {
                others = true;
                continue;
            }

            if (Text(subject) is not { Length: > 0 } title || title.StartsWith("Nessun", StringComparison.OrdinalIgnoreCase))
            {
                continue; // "Nessun concorso pubblicato in questo momento"
            }

            var item = new Publication { Title = title, ClosesOn = DateRegex().Match(call[..Math.Max(0, call.IndexOf("</thead>", StringComparison.Ordinal))]) is { Success: true } day ? Date(day.Value) : null };
            foreach (Match file in CallFileRegex().Matches(files))
            {
                // Signed and not: the same paper, and the second opens everywhere.
                if (CallLinkRegex().Matches(file.Value).LastOrDefault() is { } link && Uri.TryCreate(page, WebUtility.HtmlDecode(link.Groups[1].Value), out var url) && url.Host == page.Host)
                {
                    item.Documents.Add(new DiscoveredDocument(url.AbsoluteUri, Text(file.Groups[1].Value), null)); // the page does not say the format
                }
            }

            items.Add(item);
        }

        return items.Count == 0 && others ? null : items;
    }

    [GeneratedRegex(@"<th\b[^>]*\brow-albi-soggetto-header\b[^>]*>(.*?)</th>(.*?)</tr>", RegexOptions.Singleline)]
    private static partial Regex CallRowRegex();

    [GeneratedRegex(@"<li>\s*<span>(.*?)</span>.*?</li>", RegexOptions.Singleline)]
    private static partial Regex CallFileRegex();

    [GeneratedRegex(@"<a\b[^>]*\bhref=""([^""]*downloadAllegato[^""]*)""")]
    private static partial Regex CallLinkRegex();

    public async Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken)
    {
        foreach (var item in items.Where(i => i.DocumentsKey is not null && i.Documents.Count == 0))
        {
            var url = new Uri(item.DocumentsKey!);
            var page = await web.GetAsync(url, cancellationToken);
            if (page.Ok)
            {
                item.Documents.AddRange(Documents(page.Html!, url));
            }
        }
    }

    /// <summary>The files of a publication's page: label, MIME type and the download address.</summary>
    internal static IEnumerable<DiscoveredDocument> Documents(string html, Uri pageUrl)
    {
        foreach (Match row in AttachmentRegex().Matches(html))
        {
            var name = Text(FirstCellRegex().Match(row.Groups[2].Value).Groups[1].Value);
            var encoded = AtobRegex().Match(row.Groups[2].Value);
            if (!encoded.Success)
            {
                continue;
            }

            string address;
            try
            {
                address = Encoding.UTF8.GetString(Convert.FromBase64String(encoded.Groups[1].Value));
            }
            catch (FormatException)
            {
                continue;
            }

            if (!Uri.TryCreate(pageUrl, address, out var url) || url.Scheme is not ("http" or "https")
                || !string.Equals(url.Host, pageUrl.Host, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var mime = WebUtility.HtmlDecode(row.Groups[1].Value);
            yield return new DiscoveredDocument(url.AbsoluteUri, name.Length > 0 ? name : "allegato", FormatOf(mime) ?? TitleParser.Format(name));
        }
    }

    /// <summary>The format name used by the records for a MIME type; null when unknown.</summary>
    internal static string? FormatOf(string mime) => mime.Split(';')[0].Trim().ToLowerInvariant() switch
    {
        "application/pdf" => "PDF",
        "text/csv" => "CSV",
        "application/json" => "JSON",
        "application/xml" or "text/xml" => "XML",
        "application/vnd.ms-excel" => "XLS",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" => "XLSX",
        "application/vnd.oasis.opendocument.spreadsheet" => "ODS",
        "application/msword" => "DOC",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document" => "DOCX",
        "application/vnd.oasis.opendocument.text" => "ODT",
        "application/rtf" or "text/rtf" => "RTF",
        "application/zip" or "application/x-zip-compressed" => "ZIP",
        "application/pkcs7-mime" or "application/x-pkcs7-mime" => "P7M",
        "image/jpeg" => "JPG",
        "image/png" => "PNG",
        "image/tiff" => "TIF",
        _ => null,
    };

    private static string Cell(string row, string cls)
    {
        var m = Regex.Match(row, $"<td[^>]*class=\"{Regex.Escape(cls)}[ \"][^>]*>(.*?)(?=<td|</tr>)", RegexOptions.Singleline);
        return m.Success ? Text(m.Groups[1].Value) : string.Empty;
    }

    private static string Text(string html) =>
        WhitespaceRegex().Replace(WebUtility.HtmlDecode(TagRegex().Replace(html, " ")), " ").Trim();

    private static DateOnly? Date(string text) =>
        DateOnly.TryParseExact(text.Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    [GeneratedRegex(@"current-page=(\d+)")]
    private static partial Regex CurrentPageRegex();

    [GeneratedRegex(@"<a\s[^>]*data-idmenuitem=""\d+""[^>]*>")]
    private static partial Regex MenuAnchorRegex();

    [GeneratedRegex(@"\sdata-idmenuitem=""(\d+)""")]
    private static partial Regex IdMenuItemAttributeRegex();

    [GeneratedRegex(@"\sdata-mainurl=""([^""]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex MainUrlAttributeRegex();

    [GeneratedRegex(@"idMenuItem:(\d+),livello:\d+,mainUrl:""([^""]*)""")]
    private static partial Regex MenuItemRegex();

    [GeneratedRegex(@"^/web/trasparenza/[a-z-]+/-/[a-z]+/igrid/\d+$")]
    private static partial Regex GridPathRegex();

    [GeneratedRegex(@"<tr class=""master-detail-list-line[^""]*""[^>]*>.*?</tr>", RegexOptions.Singleline)]
    private static partial Regex RowRegex();

    [GeneratedRegex(@"href=""([^""]*/display/\d+[^""]*)""")]
    private static partial Regex DisplayRegex();

    [GeneratedRegex(@"\b\d{2}/\d{2}/\d{4}\b")]
    private static partial Regex DateRegex();

    [GeneratedRegex(@"Pagina\s+\d+\s+di\s+(\d+)")]
    private static partial Regex PagesRegex();

    [GeneratedRegex(@"<tr data-chiave-allegato=""\d+"" data-mimetype=""([^""]*)"">(.*?)</tr>", RegexOptions.Singleline)]
    private static partial Regex AttachmentRegex();

    [GeneratedRegex(@"<td[^>]*>(.*?)</td>", RegexOptions.Singleline)]
    private static partial Regex FirstCellRegex();

    [GeneratedRegex(@"atob\('([A-Za-z0-9+/=]+)'\)")]
    private static partial Regex AtobRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
