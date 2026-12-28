using System.Globalization;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>What tells one vendor's section pages from another's. Regular expressions, on the page without scripts.</summary>
/// <param name="Platform">The platform id in catalog/platforms.yaml.</param>
/// <param name="Section">The addresses (path and query) of the section pages, subsections included.</param>
/// <param name="Start">Where the section's own content starts: what is before is the menu.</param>
/// <param name="End">Where it ends.</param>
/// <param name="File">The addresses of the files.</param>
public sealed record SectionPages(string Platform, string Section, string Start, string End, string File)
{
    /// <summary>The addresses of publications with a page of their own, where the files are.</summary>
    public string? Item { get; init; }

    /// <summary>Lists of such publications kept in a page of their own; each says the date of its publications.</summary>
    public string? ItemLists { get; init; }

    /// <summary>Subsections are only the pages below the section's own address (their menu is inside the content).</summary>
    public bool Nested { get; init; }

    /// <summary>A section may hold only a link to another one, outside its own subsections.</summary>
    public bool PointsElsewhere { get; init; }

    /// <summary>What follows "?" in a file's address changes at every visit and is not needed to open it.</summary>
    public bool DropsFileQuery { get; init; }

    /// <summary>Lists kept in a page of their own, with an export of all their rows: the address of the page and of the export.</summary>
    public (string Page, string Export)? List { get; init; }

    /// <summary>Headings that say what the files below them are about ("Anno 2026"): one group, their text.</summary>
    public string? Heading { get; init; }
}

/// <summary>
/// The portals that publish in the plainest way: a page for each section, with its files and their dates, and links to
/// subsections (a year, a part) made in the same way. Vendors differ only in the addresses and in where the content starts.
/// </summary>
public sealed class SectionPagesAdapter(SectionPages vendor) : ITransparencyAdapter
{
    /// <summary>Subpages read at most for one section, at any depth.</summary>
    public const int MaxSubsections = 10;

    /// <summary>Publications named like their section that are opened, for their files to be publications of their own.</summary>
    public const int MaxFolders = 3;

    /// <summary>How many levels below the section are read.</summary>
    public const int MaxDepth = 2;

    /// <summary>MyCity: /amministrazione-trasparente/sezioni/1782684-bilanci, publications at …/contenuti/2338865-….</summary>
    public static readonly SectionPages MyCity = new(
        "mycity", @"^/amministrazione-trasparente/sezioni/\d+[^/]*$", @"</h1>", @"</main>", @"^https?://mycity\.s3\.|/allegati/|/storage/")
    {
        Item = @"^/amministrazione-trasparente/sezioni/\d+[^/]*/contenuti/\d+",
    };

    /// <summary>Comune Facile (OpenCms): /amministrazione-trasparente/personale/tassi-di-assenza/, with the index in every page.</summary>
    public static readonly SectionPages ComuneFacile = new(
        "comune-facile", @"^/amministrazione-trasparente/.+/$", @"<main\b", @"</main>|<footer\b", @"/export/sites/|/\.galleries/|\.(?:pdf|p7m|xlsx?|xml|csv|ods|odt|docx?|rtf|zip)$")
    {
        // Job competitions: a table of the open ones and one of those closed, each with a page.
        Item = @"^/amministrazione-trasparente/bandi-di-concorso/dettaglio[^/]*/.+",
        ItemLists = @"^/amministrazione-trasparente/bandi-di-concorso/bandi-di-concorsi-",
        Nested = true,
    };

    /// <summary>CIC (Piedmont): /servizi/amministrazione-trasparente-dett/43/Tassi-di-assenza/, and its older sites in ASP.</summary>
    public static readonly SectionPages Cic = new(
        "cic", @"^/servizi/amministrazione-trasparente-dett/\d+/|^/ita/dettaglio_trasparenza_amministrativa\.asp\?id=\d+", @"\bid=""descrizione""|\bclass=""separatore", @"Valuta da 1 a 5 stelle|<footer\b|\bid=""footer", @"^https?://[^/]+/cgi-bin/trasparenza/");

    /// <summary>Consorzio Servizi Comuni (Bergamo and Brescia), on CKube: one page, the section in ?code=AT.40.80.</summary>
    public static readonly SectionPages Csc = new(
        "csc-ckube", @"^/pages/amministrazione_trasparente[^/?]*/?\?code=AT\.", @"<main\b", @"</main>|<footer\b", @"/repository/get\.aspx\?file=")
    {
        // Job competitions: the open ones, and from there those closed.
        Item = @"^/pages/bandi/procedure/diconcorso/\?(?:.*&)?id=\d+",
        ItemLists = @"^/pages/bandi/procedure/diconcorso/(?:\?(?:pg=0|scadute=true))?$",

        // Subsections are code=AT.K0.10 below code=AT.K0. Grants and buildings are lists with a CSV of all their rows.
        Nested = true,
        PointsElsewhere = true,
        List = (@"^/pages/(?:payments|ta)/", @"/modules/[^?]+/csv\.aspx\?"),
        Heading = @"<h[3-6]\b[^>]*>(.*?)</h[3-6]>",
    };

    /// <summary>trasparenzaPA.it (A Software Factory): one portal for every member, ?comune= tells which.</summary>
    public static readonly SectionPages TrasparenzaPa = new(
        "trasparenzapa", @"^/ente/ammintraspa(?:tipo\d+|submenu)\.aspx\?", @"lblTitoloPagina", @"ctlSitemap2_|\bid=""rptAmminTraspa_|</form>", @"^https?://[^/]+/Allegati/");

    /// <summary>MEM Informatica (mostly Sardinia): /it/amministrazione-trasparente/adempimenti/…, ten files a page, the latest first.</summary>
    public static readonly SectionPages Mem = new(
        "mem-informatica", @"^/it/amministrazione-trasparente/adempimenti/[^?]+(?:\?page=[23])?$", @"</h1>", @"Altre sottosezioni|</main>", @"^https?://[^/]+/download/")
    {
        // "?b4778914…" after a file's name changes at every visit, and the file opens without it.
        DropsFileQuery = true,
        List = (@"/adempimenti/(?:tabellari|pagamenti)/", @"/it/export/[\w/]+$"),
    };

    private readonly Regex _section = Compile(vendor.Section);
    private readonly Regex _start = Compile(vendor.Start);
    private readonly Regex _end = Compile(vendor.End);
    private readonly Regex _file = Compile(vendor.File);
    private readonly Regex? _item = vendor.Item is null ? null : Compile(vendor.Item);
    private readonly Regex? _itemLists = vendor.ItemLists is null ? null : Compile(vendor.ItemLists);
    private readonly Regex? _list = vendor.List is { } list ? Compile(list.Page) : null;
    private readonly Regex? _export = vendor.List is { } exported ? Compile(exported.Export) : null;
    private readonly Regex? _heading = vendor.Heading is null ? null : Compile(vendor.Heading);

    public string PlatformId => vendor.Platform;

    /// <summary>2: the budgets in the portal Siscom hosts. 3: the job competitions, and names of sections written in another way.</summary>
    public int ReaderVersion => 3;

    public bool ReadsMoreOf(DatasetDiscovery previous) =>
        previous is { Outcome: "section_not_found", Dataset: "A04" or "A19" or "A20" or "A22" or "A32" }
        || (_itemLists is not null && previous is { Outcome: "section_empty" or "no_matching_items", Dataset: "A32" });

    public Uri Root(Uri transparencyUrl) => transparencyUrl;

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        // An index may link a publication in the place of a section with nothing else in it.
        if (_item?.IsMatch(sectionUrl.PathAndQuery) == true)
        {
            var only = new Publication { Title = Markup.Text(Heading.Match(Markup.Clean(html)).Groups[1].Value) };
            only.Documents.AddRange(ItemFiles(html, sectionUrl, only.Title));
            return new SectionListing { Url = sectionUrl, Recognised = only.Title.Length > 0, Items = [only] };
        }

        if (!_section.IsMatch(sectionUrl.PathAndQuery))
        {
            return new SectionListing { Url = sectionUrl, Recognised = false };
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Key(sectionUrl) };
        var items = new List<Publication>();
        var left = MaxSubsections;
        var skipped = 0;
        var elsewhere = new List<Markup.Link>();
        var names = new HashSet<string>(StringComparer.Ordinal) { SectionNames.Normalize(Markup.Text(Heading.Match(Markup.Clean(html)).Groups[1].Value)) };
        await ReadLevelsAsync([(sectionUrl, html, string.Empty)]);

        // "Atti di programmazione: vedi …": a section with nothing of its own may point to another one.
        if (items.Count == 0)
        {
            foreach (var link in elsewhere.Take(2))
            {
                if (await web.GetAsync(link.Url, cancellationToken) is { Ok: true } page)
                {
                    await ReadLevelsAsync([(link.Url, page.Html!, string.Empty)]);
                }
            }
        }

        // "Bilancio preventivo e consuntivo" inside the section of the same name is the section's folder: each of its files is a publication.
        foreach (var folder in items.Where(i => i.DocumentsKey is not null && names.Contains(SectionNames.Normalize(i.Title))).Take(MaxFolders).ToList())
        {
            var url = new Uri(folder.DocumentsKey!);
            if (await web.GetAsync(url, cancellationToken) is { Ok: true } page && Files(Content(page.Html!), url).ToList() is { Count: > 1 } files)
            {
                items.Remove(folder);
                items.AddRange(files.Select(f => Single(f.Title, f.Date, f.Document)));
            }
        }

        return new SectionListing
        {
            Url = sectionUrl,
            Recognised = true,
            Items = items.DistinctBy(i => i.DocumentsKey ?? (_export?.IsMatch(i.Documents[0].Url) == true ? i.Title : i.Documents[0].Url)).ToList(),
            Note = skipped > 0 ? $"{skipped} older or minor subsections not read" : null,
        };

        // One level at a time, and in each the first page of every branch before the second of any: the budget has both the
        // forecasts and the statements, each with a page a year.
        async Task ReadLevelsAsync(List<(Uri Url, string Html, string Part)> level)
        {
            for (var depth = 0; level.Count > 0; depth++)
            {
                var below = new List<(int Rank, Markup.Link Link)>();
                foreach (var (url, pageHtml, part) in level)
                {
                    var content = Content(pageHtml);
                    items.AddRange(Items(content, url, part));
                    if (_list?.IsMatch(url.PathAndQuery) == true)
                    {
                        var name = part.Length > 0 ? part : Markup.Text(Heading.Match(Markup.Clean(pageHtml)).Groups[1].Value);
                        items.AddRange(await ExportedAsync(web, url, name, pageHtml, cancellationToken));
                        continue;
                    }

                    var links = Markup.Links(content, url).Where(l => l.Text.Length > 0 && l.Url.Host == url.Host).Select(l => l with { Url = new Uri(l.Url.GetLeftPart(UriPartial.Query)) }).ToList();
                    foreach (var list in links.Where(l => _list?.IsMatch(l.Url.PathAndQuery) == true && !IsSection(l.Url) && seen.Add(Key(l.Url))).Take(2))
                    {
                        if (await web.GetAsync(list.Url, cancellationToken) is { Ok: true } page)
                        {
                            items.AddRange(await ExportedAsync(web, list.Url, list.Text, page.Html!, cancellationToken));
                        }
                    }

                    // The titles and the dates are those of the lists, whatever the section calls its own links.
                    var lists = new Queue<Uri>(links.Where(l => IsItemList(l.Url)).Select(l => l.Url));
                    while (lists.TryDequeue(out var next) && left > 0)
                    {
                        if (seen.Add(Key(next).ToLowerInvariant()) && --left >= 0 && await web.GetAsync(next, cancellationToken) is { Ok: true } page)
                        {
                            var listed = Content(page.Html!);
                            items.InsertRange(0, Items(listed, next, string.Empty));
                            Markup.Links(listed, next).Where(l => IsItemList(l.Url)).ToList().ForEach(l => lists.Enqueue(l.Url));
                        }
                    }

                    below.AddRange(Markup.LatestFirst(links.Where(l => IsBelow(l.Url, url) && !IsAddress(l.Text) && seen.Add(Key(l.Url)))).Select((l, rank) => (rank, l)));
                    if (vendor.PointsElsewhere)
                    {
                        elsewhere.AddRange(links.Where(l => IsSection(l.Url) && !sectionUrl.PathAndQuery.StartsWith(l.Url.PathAndQuery, StringComparison.OrdinalIgnoreCase) && seen.Add(Key(l.Url))));
                    }
                }

                level = [];
                foreach (var (_, link) in below.OrderBy(b => b.Rank))
                {
                    if (depth >= MaxDepth || left <= 0)
                    {
                        skipped++;
                        continue;
                    }

                    left--;
                    if (await web.GetAsync(link.Url, cancellationToken) is { Ok: true } page)
                    {
                        level.Add((link.Url, page.Html!, link.Text));
                        names.Add(SectionNames.Normalize(link.Text));
                    }
                }
            }
        }
    }

    public async Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken)
    {
        foreach (var item in items)
        {
            if (item.DocumentsKey is null || !Uri.TryCreate(item.DocumentsKey, UriKind.Absolute, out var url) || await web.GetAsync(url, cancellationToken) is not { Ok: true } page)
            {
                continue;
            }

            item.Documents.AddRange(ItemFiles(page.Html!, url, item.Title));
        }
    }

    /// <summary>The files of a publication's own page; the page itself when it has none and its figures are in a table.</summary>
    private List<DiscoveredDocument> ItemFiles(string html, Uri page, string title)
    {
        var content = Content(html);
        var files = Files(content, page).Select(f => f.Document).DistinctBy(d => d.Url).ToList();
        return files.Count == 0 && Markup.Tables(content).Any(t => Markup.Table(t).Rows.Count > 0) ? [new DiscoveredDocument(page.AbsoluteUri, title, "HTML")] : files;
    }

    /// <summary>
    /// A list by its export: one publication a year of its rows, or one for the whole when they have no date. From the rows,
    /// which may name people, only the years of the publication dates are read.
    /// </summary>
    private async Task<List<Publication>> ExportedAsync(PoliteFetcher web, Uri list, string name, string html, CancellationToken cancellationToken)
    {
        var items = new List<Publication>();
        if (Markup.Links(Markup.Clean(html), list).FirstOrDefault(l => _export!.IsMatch(l.Url.AbsoluteUri)) is not { } export)
        {
            return items;
        }

        // A long export may take minutes: the first page of the list then tells at least the latest years.
        var (rows, periods) = await web.GetAsync(export.Url, cancellationToken) is { Ok: true } csv ? CsvPeriods(csv.Html!) : TablePeriods(html);
        foreach (var title in periods.Count > 0 ? periods.Select(p => $"{name} {p}") : rows > 0 ? [name] : [])
        {
            items.Add(Single(title, null, new DiscoveredDocument(export.Url.AbsoluteUri, title, "CSV")));
        }

        return items;
    }

    /// <summary>How many rows a CSV has, and their periods: only the columns of dates, years and quarters are read.</summary>
    internal static (int Rows, List<string> Periods) CsvPeriods(string csv)
    {
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length < 2)
        {
            return (0, []);
        }

        var delimiter = lines[0].Contains(';') ? ';' : ',';
        return Periods(lines[0].Split(delimiter).Select(h => h.Trim('\uFEFF', '"', ' ')), lines.Skip(1).Select(l => l.Split(delimiter).Select(c => c.Trim('"', ' ')).ToList()));
    }

    private static (int Rows, List<string> Periods) TablePeriods(string html) =>
        Markup.Tables(Markup.Clean(html)).Select(Markup.Table).Where(t => t.Rows.Count > 0)
            .Select(t => Periods(t.Header, t.Rows.Select(r => r.Select(Markup.Text).ToList()))).FirstOrDefault((0, []));

    /// <summary>The periods of the rows, latest first: "3° trimestre 2026" where the list has quarters, else the year.</summary>
    private static (int Rows, List<string> Periods) Periods(IEnumerable<string> header, IEnumerable<List<string>> rows)
    {
        var names = header.Select(h => SectionNames.Normalize(h.Replace('_', ' '))).ToList();
        var (date, year, quarter) = (names.IndexOf("data pubblicazione"), names.IndexOf("anno"), names.IndexOf("trimestre"));
        var count = 0;
        var found = new HashSet<(int Year, int Quarter)>();
        foreach (var row in rows)
        {
            count++;
            var when = year >= 0 && year < row.Count && row[year].Length == 4 ? Markup.Year(row[year]) : date >= 0 && date < row.Count ? Markup.Date(row[date])?.Year ?? 0 : 0;
            if (when > 0)
            {
                found.Add((when, quarter >= 0 && quarter < row.Count && row[quarter].FirstOrDefault() is >= '1' and <= '4' and var q ? q - '0' : 0));
            }
        }

        return (count, found.OrderByDescending(p => p).Select(p => p.Quarter > 0 ? string.Create(CultureInfo.InvariantCulture, $"{p.Quarter}° trimestre {p.Year}") : p.Year.ToString(CultureInfo.InvariantCulture)).ToList());
    }

    private List<Publication> Items(string content, Uri page, string part)
    {
        var items = new List<Publication>();
        if (_item is not null)
        {
            var links = Markup.Links(content, page).Where(l => l.Text.Length > 0 && l.Url.Host == page.Host && _item.IsMatch(l.Url.PathAndQuery)).ToList();
            for (var i = 0; i < links.Count; i++)
            {
                items.Add(new Publication
                {
                    Title = Titled(ItemDates.Replace(links[i].Text, string.Empty), part),
                    DocumentsKey = links[i].Url.AbsoluteUri,
                    PublishedOn = IsItemList(page) ? Markup.Date(Markup.Text(content[links[i].Index..(i + 1 < links.Count ? links[i + 1].Index : content.Length)])) : null,
                });
            }
        }

        foreach (var (document, title, date) in Files(content, page))
        {
            items.Add(Single(Titled(title, part), date, document));
        }

        return items;
    }

    private static Publication Single(string title, DateOnly? date, DiscoveredDocument document)
    {
        var item = new Publication { Title = title, PublishedOn = date };
        item.Documents.Add(document);
        return item;
    }

    /// <summary>The files of a page, each with the heading above it and the first date before the next file.</summary>
    private IEnumerable<(DiscoveredDocument Document, string Title, DateOnly? Date)> Files(string content, Uri page)
    {
        var links = Markup.Links(content, page).Where(l => _file.IsMatch(l.Url.AbsoluteUri))
            .Select(l => vendor.DropsFileQuery ? l with { Url = new Uri(l.Url.GetLeftPart(UriPartial.Path)) } : l).ToList();
        var headings = _heading?.Matches(content).Select(m => (m.Index, Text: Markup.Text(m.Groups[1].Value))).ToList() ?? [];

        // The same file is often linked twice (its icon and its name): the longest text is its name.
        var groups = links.GroupBy(l => l.Url.AbsoluteUri, StringComparer.Ordinal).ToList();
        for (var i = 0; i < groups.Count; i++)
        {
            var group = groups[i];
            var first = group.Min(l => l.Index);
            var next = i + 1 < groups.Count ? groups[i + 1].Min(l => l.Index) : content.Length;
            var name = Uri.UnescapeDataString(group.First().Url.AbsolutePath.Split('/')[^1]);
            var title = group.Select(l => l.Text).MaxBy(t => t.Length) is { Length: > 0 } text ? text : name;
            var heading = headings.LastOrDefault(h => h.Index < first).Text;
            var format = TitleParser.Format(name) is { } known && !name.EndsWith(".aspx", StringComparison.OrdinalIgnoreCase) ? known : FormatIn(content[first..Math.Max(first, next)]);
            yield return (new DiscoveredDocument(group.Key, title, format), Titled(title, heading ?? string.Empty), Markup.Date(Markup.Text(content[first..Math.Max(first, next)])));
        }
    }

    /// <summary>The format a link declares in its hint ("Scarica il file: Tassi 2026.pdf (7 KB)"), when the address has none.</summary>
    private static string? FormatIn(string html) =>
        FileName.Match(html) is { Success: true } name ? TitleParser.Format(name.Value) : null;

    private static readonly Regex FileName = Compile(@"[\w)]\.(?:pdf|p7m|xlsx?|xml|csv|ods|odt|docx?|rtf|zip|html?)\b");

    private static readonly Regex Heading = Compile(@"<h1\b[^>]*>(.*?)</h1>");

    /// <summary>"Rendiconto · Anno 2025": the subsection completes a title that does not say its year (not "2", the list's second page).</summary>
    private static string Titled(string title, string part) =>
        part.Length == 0 || int.TryParse(part, out var number) && number < 10 || title.Contains(part, StringComparison.OrdinalIgnoreCase) || (Markup.Year(title) > 0 && Markup.Year(part) > 0) ? title : $"{title} · {part}";

    private bool IsItemList(Uri url) => _itemLists?.IsMatch(url.PathAndQuery) == true;

    /// <summary>Links that hold a whole row of a list: the title is what comes before its dates.</summary>
    private static readonly Regex ItemDates = Compile(@"\s+(?:Data di pubblicazione all.Albo|Termine di presentazione delle domande)\b.*$");

    private bool IsSection(Uri url) => _section.IsMatch(url.PathAndQuery) && _item?.IsMatch(url.PathAndQuery) != true;

    /// <summary>A link whose text is an address is a reference, not a subsection.</summary>
    private static bool IsAddress(string text) => text.StartsWith('/') || text.StartsWith("http", StringComparison.OrdinalIgnoreCase);

    private bool IsBelow(Uri url, Uri page) =>
        url.Host == page.Host && IsSection(url)
        && (!vendor.Nested || (url.PathAndQuery.Length > page.PathAndQuery.Length && url.PathAndQuery.StartsWith(page.PathAndQuery, StringComparison.OrdinalIgnoreCase)));

    private string Content(string html)
    {
        var clean = Markup.Clean(html);
        if (_start.Match(clean) is not { Success: true } start)
        {
            return string.Empty;
        }

        // The end is looked for after the start: a page may name its footer in the header too.
        var end = _end.Match(clean, start.Index + start.Length);
        return end.Success ? clean[start.Index..end.Index] : clean[start.Index..];
    }

    private static string Key(Uri url) => url.PathAndQuery;

    private static Regex Compile(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline);
}
