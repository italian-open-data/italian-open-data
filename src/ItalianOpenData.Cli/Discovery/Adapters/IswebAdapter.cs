using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using ItalianOpenData.Util;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// ISWEB "PAT, Portale Amministrazione Trasparente", on the vendor's hosts or on the municipality's own
/// (<c>trasparenza.comune.*.it</c>), in two versions with the same sections and tables:
/// <list type="bullet">
/// <item>the first: <c>/pagina54_tassi-di-assenza.html</c>, subpages <c>/contenuto123_title_54.html</c>, rows <c>/archivio29_...html</c>,
/// files under <c>/archiviofile/</c> or <c>/moduli/downloadFile.php?file=</c> (the latter forbidden by robots.txt: listed, never opened);</item>
/// <item>the second (patisweb): <c>/page/66/tassi-di-assenza.html</c>, subpages in "Esplora le sottosezioni di ...", rows
/// <c>/page/130/details/...</c>, files under <c>/media/</c> or <c>/download/123.html</c>.</item>
/// </list>
/// Absences, payments, grants and real estate are data in a table of the page, one row per figure: the publication is the page, one
/// for each period. The first version also gives the table as a CSV at an address of its own; the CSV of the second asks for
/// a session's token, and is not used. Tables with beneficiaries name people: only the periods are read; the table of the staff
/// is not read at all, like any other of a kind not known here.
/// </summary>
public sealed partial class IswebAdapter : ITransparencyAdapter
{
    public string PlatformId => "isweb";

    /// <summary>2: the list of the job competitions.</summary>
    public int ReaderVersion => 2;

    public bool ReadsMoreOf(DatasetDiscovery previous) => previous is { Dataset: "A32", Outcome: "section_empty" };

    /// <summary>Subpages of a section read at most, the latest years first.</summary>
    public const int MaxSubpages = 12;

    /// <summary>Pages of a table of figures read at most (20 rows each, the latest first).</summary>
    public const int MaxTablePages = 3;

    /// <summary>The index is the home page of the portal; the survey may have found one of its sections.</summary>
    public Uri Root(Uri transparencyUrl) =>
        InnerPageRegex().IsMatch(transparencyUrl.AbsolutePath)
            ? new Uri(transparencyUrl, "/")
            : transparencyUrl;

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        if (PageContent(html) is not { } main)
        {
            return new SectionListing { Url = sectionUrl, Recognised = false };
        }

        var items = new List<Publication>();
        var notes = new List<string>();
        items.AddRange(Files(main, sectionUrl, null));
        items.AddRange(await TablesAsync(web, sectionUrl, html, main, notes, cancellationToken));

        var subpages = Subpages(html, sectionUrl);
        foreach (var (name, url) in subpages.Take(MaxSubpages))
        {
            var page = await web.GetAsync(url, cancellationToken);
            if (!page.Ok || PageContent(page.Html!) is not { } content)
            {
                notes.Add($"\"{name}\" could not be read: {page.Problem ?? "not a page of the portal"}");
                continue;
            }

            items.AddRange(Files(content, url, name));
            items.AddRange(await TablesAsync(web, url, page.Html!, content, notes, cancellationToken));
        }

        if (subpages.Count > MaxSubpages)
        {
            notes.Add($"only {MaxSubpages} of {subpages.Count} subpages read");
        }

        if (items.Count == 0)
        {
            var hosts = Links(main, sectionUrl).Select(l => l.Url.Host).Where(h => h != sectionUrl.Host && !NotDataHostRegex().IsMatch(h))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToList();
            if (hosts.Count > 0)
            {
                notes.Add($"the section only links elsewhere: {string.Join(", ", hosts)}");
            }
        }

        return new SectionListing { Url = sectionUrl, Recognised = true, Items = items, Note = notes.Count > 0 ? string.Join("; ", notes.Distinct()) : null };
    }

    /// <summary>Opens the page of each row: its files are there.</summary>
    public async Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken)
    {
        foreach (var item in items)
        {
            if (item.DocumentsKey is not null && Uri.TryCreate(item.DocumentsKey, UriKind.Absolute, out var url)
                && await web.GetAsync(url, cancellationToken) is { Ok: true } page && PageContent(page.Html!) is { } main)
            {
                item.Documents.AddRange(Links(main, url).Where(l => IsFile(l.Url)).DistinctBy(l => l.Url.AbsoluteUri).Select(Document));
            }
        }
    }

    /// <summary>
    /// The subpages of a section: in the first version their address ends with the section's number; in the second they
    /// are under "Esplora le sottosezioni di (this section)", which in a page without any lists its siblings instead.
    /// </summary>
    internal static List<(string Name, Uri Url)> Subpages(string html, Uri section)
    {
        html = ScriptRegex().Replace(html, " ");
        IEnumerable<Link> links = [];
        if (SectionNumberRegex().Match(section.AbsolutePath) is { Success: true } number)
        {
            links = Links(html, section).Where(l => l.Url.AbsolutePath.StartsWith("/contenuto", StringComparison.Ordinal)
                && l.Url.AbsolutePath.EndsWith($"_{number.Groups[1].Value}.html", StringComparison.Ordinal));
        }
        else if (SubsectionsRegex().Match(html) is { Success: true } block && Slug(Text(block.Groups["name"].Value)) == Slug(PageNameRegex().Match(section.AbsolutePath).Groups[1].Value))
        {
            links = Links(block.Groups["list"].Value, section).Where(l => PageNameRegex().IsMatch(l.Url.AbsolutePath));
        }

        return links.Where(l => l.Url.Host == section.Host && l.Url.AbsoluteUri != section.AbsoluteUri)
            .DistinctBy(l => l.Url.AbsoluteUri)
            .OrderByDescending(l => YearRegex().Match(l.Text) is { Success: true } y ? int.Parse(y.Value, CultureInfo.InvariantCulture) : 0)
            .Select(l => (l.Text, l.Url))
            .ToList();
    }

    /// <summary>
    /// The files linked in a page. "I trimestre" or "vedi" say little: a title without a year takes the subpage's name if that
    /// has one, else the name of the file.
    /// </summary>
    internal static IEnumerable<Publication> Files(string main, Uri page, string? subpage)
    {
        foreach (var link in Links(TableRegex().Replace(main, " "), page).Where(l => IsFile(l.Url)).DistinctBy(l => l.Url.AbsoluteUri))
        {
            var title = link.Text;
            if (!YearRegex().IsMatch(title))
            {
                title = subpage is not null && YearRegex().IsMatch(subpage) ? $"{title} · {subpage}"
                    : FileName(link.Url) is { Length: > 0 } file && !Slug(title).Contains(Slug(file), StringComparison.Ordinal) ? $"{title} · {file}"
                    : title;
            }

            var item = new Publication { Title = title };
            item.Documents.Add(Document(link));
            yield return item;
        }
    }

    private static async Task<List<Publication>> TablesAsync(PoliteFetcher web, Uri page, string html, string main, List<string> notes, CancellationToken cancellationToken)
    {
        var items = new List<Publication>();
        foreach (Match match in TableRegex().Matches(main))
        {
            var table = new Table(match.Value);
            if (!table.IsFigures)
            {
                // Any other table is left alone: that of the staff lists people.
                items.AddRange(table.Has("nome") && table.Has("indirizzo") ? RealEstate(html, main, page)
                    : table.IsCalls && CallsPageRegex().IsMatch(page.AbsolutePath) ? Rows(table, page)
                    : table.IsActs ? Rows(table, page)
                    : []);
                continue;
            }

            // Every row is in the CSV, where there is one; otherwise in the next pages of the table.
            var csv = OpenData(main, page);
            var periods = table.Periods().ToList();
            var read = csv is null ? null : await web.GetAsync(csv, cancellationToken);
            if (read is { Ok: true } && Periods(read.Html!) is { Count: > 0 } all)
            {
                periods = all;
            }
            else
            {
                csv = null;
                var last = 1;
                while (last < MaxTablePages && html.Contains($"?p={last + 1}\"", StringComparison.Ordinal))
                {
                    last++;
                    var next = await web.GetAsync(new Uri(page, $"?p={last}"), cancellationToken);
                    if (!next.Ok || PageContent(next.Html!) is not { } more || TableRegex().Match(more) is not { Success: true } rows)
                    {
                        break;
                    }

                    periods.AddRange(new Table(rows.Value).Periods());
                    html = next.Html!;
                }

                if (html.Contains($"?p={last + 1}\"", StringComparison.Ordinal))
                {
                    notes.Add($"only the latest rows of the table read ({last} pages)");
                }
            }

            var name = table.NamesPeople ? table.Has("trimestre") ? "Dati sui pagamenti" : "Atti di concessione" : "Tassi di assenza";
            // Grants are counted one by one; of the other figures only the periods matter.
            foreach (var period in table.NamesPeople && !table.Has("trimestre") ? periods : periods.Distinct())
            {
                items.Add(OnPage($"{name} {period}", page, name, csv));
            }
        }

        return items;
    }

    /// <summary>The rows that lead to a page with files (budgets, plans).</summary>
    internal static List<Publication> Rows(Table table, Uri page)
    {
        var items = new List<Publication>();
        foreach (var row in table.Rows)
        {
            var link = Links(row.Html, page).FirstOrDefault(l => l.Url.Host == page.Host);
            var published = row.Cell(table, table.IsCalls ? "data-di-pubblicazione" : "data");
            if (link is null)
            {
                continue;
            }

            var kind = row.Cell(table, "tipologia");
            var year = YearRegex().Match(row.Cell(table, "anno"));
            var title = link.Text;
            if (!YearRegex().IsMatch(title) && year.Success)
            {
                // The accounts are approved, and filed, the year after.
                var y = int.Parse(year.Value, CultureInfo.InvariantCulture);
                title = $"{title} · {(kind.Contains("consuntivo", StringComparison.OrdinalIgnoreCase) ? y - 1 : y)}";
            }

            var item = new Publication
            {
                Title = title,
                Content = kind.Length > 0 ? kind : null,
                PublishedOn = DateOnly.TryParseExact(published.Replace('-', '/'), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null,
                DocumentsKey = IsFile(link.Url) ? null : link.Url.AbsoluteUri,
            };
            if (IsFile(link.Url))
            {
                item.Documents.Add(Document(link));
            }

            items.Add(item);
        }

        return items;
    }

    /// <summary>The list of the buildings has no year: it is as of its last update.</summary>
    private static IEnumerable<Publication> RealEstate(string html, string main, Uri page)
    {
        var updated = UpdatedRegex().Matches(Text(ScriptRegex().Replace(html, " "))).LastOrDefault();
        yield return OnPage(updated is null ? "Patrimonio immobiliare" : $"Patrimonio immobiliare · aggiornato nel {updated.Groups[1].Value}", page, "Patrimonio immobiliare", OpenData(main, page));
    }

    private static Publication OnPage(string title, Uri page, string name, Uri? csv)
    {
        var item = new Publication { Title = title };
        item.Documents.Add(new DiscoveredDocument(page.AbsoluteUri, name, "HTML"));
        if (csv is not null)
        {
            item.Documents.Add(new DiscoveredDocument(csv.AbsoluteUri, $"{name} (Open Data)", "CSV"));
        }

        return item;
    }

    /// <summary>The address of "Scarica Open Data", in the first version of the portal.</summary>
    internal static Uri? OpenData(string main, Uri page) =>
        OpenDataRegex().Match(main) is { Success: true } form && Uri.TryCreate(page, WebUtility.HtmlDecode(form.Groups[1].Value), out var url) ? url : null;

    /// <summary>The period of each row of the CSV; nothing else of it is kept.</summary>
    internal static List<string> Periods(string csv)
    {
        var rows = Csv.Parse(csv, ';');
        if (rows.Count < 2)
        {
            return [];
        }

        var header = rows[0].Select(Slug).ToList();
        var (period, year) = (header.IndexOf("periodo"), header.IndexOf("anno"));
        year = year >= 0 ? year : header.IndexOf("data-di-riferimento");
        return year < 0 ? [] : rows.Skip(1).Where(r => r.Length > year)
            .Select(r => Period(period >= 0 && r.Length > period ? r[period] : string.Empty, r[year]))
            .OfType<string>()
            .ToList();
    }

    /// <summary>"ottobre", "II Trimestre" or "1" with a year: "4° trimestre 2026", as the dataset is quarterly.</summary>
    internal static string? Period(string period, string year)
    {
        if (YearRegex().Match(year) is not { Success: true } y)
        {
            return null;
        }

        var month = Array.IndexOf(Months, period.Trim().ToLowerInvariant());
        return month >= 0 ? $"{(month / 3) + 1}° trimestre {y.Value}"
            : period.Trim() is ['1' or '2' or '3' or '4'] ? $"{period.Trim()}° trimestre {y.Value}"
            : $"{period.Trim()} {y.Value}".Trim();
    }

    private static readonly string[] Months =
        ["gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre"];

    internal sealed class Table
    {
        private readonly List<string> _names;

        public Table(string html)
        {
            _names = HeaderRegex().Matches(html).Select(h => Slug(Text(h.Groups[1].Value))).ToList();
            Rows = RowRegex().Matches(html).Select(r => new Row(r.Value, CellRegex().Matches(r.Value).Select(c => Text(c.Groups[1].Value)).ToList())).Where(r => r.Cells.Count > 0).ToList();
        }

        public IReadOnlyList<Row> Rows { get; }

        public bool NamesPeople => Has("beneficiario");

        /// <summary>Each row is a figure of a period, not a publication.</summary>
        public bool IsFigures => Has("anno") && (NamesPeople || (Has("periodo") && _names.Any(n => n.Contains("assenza", StringComparison.Ordinal))));

        /// <summary>Budgets (name, year, kind) or programmes (subject, date): each row leads to a page with files.</summary>
        public bool IsActs => (Has("nome") && Has("anno") && Has("tipologia")) || (_names is ["oggetto", "data"]);

        /// <summary>Job competitions, or tenders: each row leads to the page of a call.</summary>
        public bool IsCalls => Has("oggetto") && Has("data-di-pubblicazione") && Has("data-di-scadenza");

        public bool Has(string name) => _names.Contains(name);

        public int Index(string name) => _names.IndexOf(name);

        public IEnumerable<string> Periods() =>
            Rows.Select(r => Period(Has("periodo") ? r.Cell(this, "periodo") : r.Cell(this, "trimestre"), r.Cell(this, "anno"))).OfType<string>();
    }

    internal sealed record Row(string Html, IReadOnlyList<string> Cells)
    {
        public string Cell(Table table, string name) => table.Index(name) is >= 0 and var i && i < Cells.Count ? Cells[i] : string.Empty;
    }

    /// <summary>The page between the menu and the footer, without the side menu; null when it is not a page of the portal.</summary>
    private static string? PageContent(string html)
    {
        html = ScriptRegex().Replace(html, " ");
        return MainRegex().Match(html) is { Success: true } main ? main.Groups[1].Value : null;
    }

    private sealed record Link(string Text, Uri Url);

    private static List<Link> Links(string html, Uri baseUrl)
    {
        var links = new List<Link>();
        foreach (Match a in LinkRegex().Matches(html))
        {
            var href = WebUtility.HtmlDecode(a.Groups["href"].Value).Trim();
            if (!href.StartsWith('#') && Uri.TryCreate(baseUrl, href, out var url) && url.Scheme is "http" or "https")
            {
                var text = Text(a.Groups["text"].Value);
                links.Add(new Link(text.Length > 0 ? text : "documento", url));
            }
        }

        return links;
    }

    private static bool IsFile(Uri url) => FileRegex().IsMatch(url.AbsolutePath);

    /// <summary>"Rendiconto (pdf, 1402.65 Kb)" tells the format of an address that does not.</summary>
    private static DiscoveredDocument Document(Link link) =>
        SizeRegex().Match(link.Text) is { Success: true } size
            ? new(link.Url.AbsoluteUri, link.Text[..size.Index].Trim() is { Length: > 0 } name ? name : link.Text, TitleParser.Format($"file.{size.Groups[1].Value}"))
            : new(link.Url.AbsoluteUri, link.Text, TitleParser.Format(Uri.UnescapeDataString(link.Url.Query.Length > 0 ? link.Url.Query[1..] : link.Url.AbsolutePath)) ?? TitleParser.Format(link.Text));

    private static string FileName(Uri url)
    {
        if (url.AbsolutePath.StartsWith("/download/", StringComparison.Ordinal))
        {
            return string.Empty;
        }

        var name = Uri.UnescapeDataString(url.Query.Length > 0 ? url.Query : url.AbsolutePath);
        name = name[(name.LastIndexOf('/') + 1)..];
        var prefix = name.IndexOf("O__O", StringComparison.Ordinal);
        name = prefix >= 0 ? name[(prefix + 4)..] : name;
        return WhitespaceRegex().Replace(Path.GetFileNameWithoutExtension(name).Replace('_', ' '), " ").Trim();
    }

    /// <summary>"Indicatore di tempestività" and "indicatore-di-tempestivita": the same name.</summary>
    private static string Slug(string text) => SectionNames.Normalize(text).Replace(' ', '-');

    private static string Text(string html) =>
        WhitespaceRegex().Replace(WebUtility.HtmlDecode(TagRegex().Replace(html, " ")), " ").Trim();

    [GeneratedRegex(@"^/(?:pagina\d+_|page/\d+/|contenuto\d+_|archivio\d+_|index\.php)", RegexOptions.IgnoreCase)]
    private static partial Regex InnerPageRegex();

    [GeneratedRegex(@"<script\b.*?</script>|<style\b.*?</style>|<!--.*?-->", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ScriptRegex();

    [GeneratedRegex(@"(?:\bcontenutoCentrale\b[^>]*>|<\w+\b[^>]*\bid=""main""[^>]*>)(.*?)(?:\bcolonna-dx\b|\bexplorePage\b|\bid=""banner-cards""|<footer\b|$)", RegexOptions.Singleline)]
    private static partial Regex MainRegex();

    [GeneratedRegex(@"\bexplorePage\b[^>]*>(?<name>.*?)</span>(?<list>.*?)</ul>", RegexOptions.Singleline)]
    private static partial Regex SubsectionsRegex();

    [GeneratedRegex(@"^/(?:pagina\d+_|page/\d+/)bandi-di-concorso(?:\.html)?$")]
    private static partial Regex CallsPageRegex();

    [GeneratedRegex(@"^/pagina(\d+)_")]
    private static partial Regex SectionNumberRegex();

    [GeneratedRegex(@"^/page/\d+/([^/]+?)(?:\.html)?$")]
    private static partial Regex PageNameRegex();

    [GeneratedRegex(@"<a\b[^>]*?\bhref=(?<q>[""'])(?<href>.*?)\k<q>[^>]*>(?<text>.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"^/(?:archiviofile/|media/.*file_archive/|moduli/downloadFile\.php$|download/\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex FileRegex();

    [GeneratedRegex(@"\baction=""([^""]*export_open_data_csv\.php[^""]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex OpenDataRegex();

    [GeneratedRegex(@"<table\b.*?</table>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex TableRegex();

    [GeneratedRegex(@"<th\b[^>]*>(.*?)</th>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex HeaderRegex();

    [GeneratedRegex(@"<tr\b[^>]*>.*?</tr>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex RowRegex();

    [GeneratedRegex(@"<td\b[^>]*>(.*?)</td>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex CellRegex();

    [GeneratedRegex(@"\baggiornato (?:al|il) \d{1,2}[-/]\d{1,2}[-/](20\d{2})\b", RegexOptions.IgnoreCase)]
    private static partial Regex UpdatedRegex();

    [GeneratedRegex(@"\(\s*(\w{2,5}(?:\.p7m)?)\s*,\s*[\d.,]+\s*[KMG]b\s*\)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex SizeRegex();

    [GeneratedRegex(@"(?:^|\.)(?:isweb\.it|gazzettaufficiale\.it|normattiva\.it|facebook\.com|twitter\.com|x\.com|linkedin\.com|whatsapp\.com|telegram\.me|t\.me)$", RegexOptions.IgnoreCase)]
    private static partial Regex NotDataHostRegex();

    [GeneratedRegex(@"(?<!\d)20\d{2}(?!\d)")]
    private static partial Regex YearRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
