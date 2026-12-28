using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// Halley Informatica, "eGov" portal: <c>/&lt;municipality&gt;/zf/index.php/trasparenza/index/index</c> on Halley's servers, on those
/// of its partners (Halley Sud, Halley Sardegna...) or on the municipality's own. The software is the same everywhere.
/// <list type="bullet">
/// <item>Every page carries the whole menu. An entry with subsections is a folder: its visible link is "#", and a hidden
/// link with the same name leads to an unrelated page, so the folder's name stands for its subsections here.</item>
/// <item>A section (<c>.../index/categoria/&lt;id&gt;</c>) is a table of ten rows a page (<c>/page/2</c>), the last inserted
/// first: title with the file's size, "Inserita il", "Modificata il". The file is
/// <c>.../visualizza-documento-generico/categoria/&lt;id&gt;/documento/&lt;n&gt;</c>: its format is known only when it is opened.
/// "Esporta CSV" lists every row of the section, without the files: in a long section it tells which pages to open.</item>
/// <item>"Atti di concessione" may be instead a search of the acts by beneficiary: only the years of its menu are read,
/// never the rows, which name people.</item>
/// <item>robots.txt, where it allows the portal, forbids <c>/mc/</c> (the albo pretorio) and <c>/de/</c>: rows that lead
/// there, or to another albo pretorio, are not read.</item>
/// </list>
/// Many copies forbid every unnamed robot, or reset connections from cloud networks: those stay closed.
/// </summary>
public sealed partial class HalleyAdapter : ITransparencyAdapter
{
    public string PlatformId => "halley";

    /// <summary>2: names of sections written in another way ("Altri contenuti - Accesso civico").</summary>
    public int ReaderVersion => 2;

    public bool ReadsMoreOf(DatasetDiscovery previous) =>
        previous is { Outcome: "section_not_found", Dataset: "A16" or "A18" or "A22" or "A23" or "A24" or "A28" or "A32" };

    /// <summary>Pages of a section read one after the other; a longer section is read through its CSV list.</summary>
    public const int MaxPages = 3;

    public const int RowsPerPage = 10;

    /// <summary>The next page is not read when this one already reaches so many years before the newest row.</summary>
    public const int YearsBack = 4;

    private const string Index = "/zf/index.php/trasparenza/index/index";

    /// <summary>
    /// The index of the sections: the survey may have found one section, the tenders or the login of the same portal.
    /// </summary>
    public Uri Root(Uri transparencyUrl)
    {
        var path = transparencyUrl.AbsolutePath;
        var app = path.IndexOf("/zf/index.php", StringComparison.Ordinal);
        if (app >= 0)
        {
            return new Uri(transparencyUrl, path[..app] + Index);
        }

        return MunicipalityFolderRegex().Match(path) is { Success: true } m ? new Uri(transparencyUrl, m.Value.TrimEnd('/') + Index) : transparencyUrl;
    }

    public IReadOnlyList<(string Text, Uri Url)>? SectionLinks(string html, Uri url)
    {
        var links = Menu(html, url);
        return links.Count > 0 ? links : null;
    }

    /// <summary>The menu's sections; a folder's name comes once for each of the sections in it.</summary>
    internal static List<(string Text, Uri Url)> Menu(string html, Uri url)
    {
        var links = new List<(string Text, Uri Url)>();
        var folders = new Stack<string?>();
        string? last = null;
        foreach (Match token in MenuTokenRegex().Matches(ScriptRegex().Replace(html, " ")))
        {
            if (token.Groups["open"].Success)
            {
                folders.Push(last);
                last = null;
            }
            else if (token.Groups["close"].Success)
            {
                folders.TryPop(out _);
                last = null;
            }
            else
            {
                var href = WebUtility.HtmlDecode(token.Groups["href"].Value);
                var text = Text(token.Groups["text"].Value);
                last = href == "#" ? text : null;
                if (SectionRegex().IsMatch(href) && !token.Value.Contains("display:none", StringComparison.Ordinal) && Uri.TryCreate(url, href, out var section))
                {
                    section = Stable(section, url);
                    links.Add((text, section));
                    links.AddRange(folders.OfType<string>().Select(f => (f, section)));
                }
            }
        }

        return links;
    }

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        var first = Read(sectionUrl, html);
        if (!first.Recognised)
        {
            return new SectionListing { Url = sectionUrl, Recognised = false };
        }

        var notes = new List<string>();
        var pages = LastPage(html);
        var section = PageSuffixRegex().Replace(sectionUrl.AbsoluteUri, string.Empty);
        if (pages > MaxPages && await ReadListAsync(web, new Uri(section), first, cancellationToken) is { } whole)
        {
            return new SectionListing { Url = sectionUrl, Recognised = true, Items = whole, State = section };
        }

        var read = 1;
        var albo = first.Albo;
        while (read < Math.Min(pages, MaxPages) && !ReachesFarBack(first.Items))
        {
            var url = new Uri($"{section}/page/{read + 1}");
            var page = await web.GetAsync(url, cancellationToken);
            if (!page.Ok)
            {
                notes.Add($"page {read + 1} of {pages} could not be downloaded: {page.Problem}");
                break;
            }

            var next = Read(url, page.Html!);
            first.Items.AddRange(next.Items);
            albo += next.Albo;
            read++;
        }

        if (read < pages && notes.Count == 0)
        {
            notes.Add($"only the latest {read} of {pages} pages read");
        }

        if (albo > 0)
        {
            notes.Add($"{albo} publications only lead to the albo pretorio, which is not read");
        }

        return new SectionListing { Url = sectionUrl, Recognised = true, Items = first.Items, Note = notes.Count > 0 ? string.Join("; ", notes) : null };
    }

    /// <summary>
    /// Every row of a long section, from its CSV: those of the first page with their file, the others with the page and
    /// the place where it is. Null when the list does not match the first page.
    /// </summary>
    private static async Task<List<Publication>?> ReadListAsync(PoliteFetcher web, Uri section, Page first, CancellationToken cancellationToken)
    {
        var answer = await web.GetAsync(new Uri(section.AbsoluteUri.Replace("/index/index/categoria/", "/index/esporta-csv/categoria/", StringComparison.Ordinal)), cancellationToken);
        var rows = answer.Ok ? List(answer.Html!) : [];
        return Matches(rows, first)
            ? [.. first.Items, .. rows.Skip(RowsPerPage).Select((r, i) => new Publication
            {
                Title = r.Title,
                PublishedOn = r.Inserted,
                DocumentsKey = $"{(i / RowsPerPage) + 2}/{i % RowsPerPage}",
            })]
            : null;
    }

    /// <summary>The list is that of the page: ten rows a page, inserted on the same days.</summary>
    internal static bool Matches(List<(string Title, DateOnly? Inserted)> rows, Page first) =>
        first.Rows.Count == RowsPerPage && rows.Count > RowsPerPage
        && rows.Take(RowsPerPage).Zip(first.Rows).All(r => r.Second.Inserted is null || r.First.Inserted == r.Second.Inserted);

    /// <summary>The rows of "Esporta CSV": "Descrizione";"Peso";"Data inserimento";"Data ultima modifica".</summary>
    internal static List<(string Title, DateOnly? Inserted)> List(string csv) =>
        CsvRowRegex().Matches(csv)
            .Select(m => (Text(m.Groups[1].Value.Replace("\"\"", "\"", StringComparison.Ordinal)), Date(CsvDateRegex().Match(m.Groups[2].Value))))
            .ToList();

    /// <summary>Opens the pages where the given rows are: each page gives the files of all its rows.</summary>
    public async Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken)
    {
        foreach (var number in items.Where(i => i.Documents.Count == 0).Select(i => PageOf(i.DocumentsKey)).OfType<string>().Distinct(StringComparer.Ordinal).ToList())
        {
            var url = new Uri($"{listing.State}/page/{number}");
            var answer = await web.GetAsync(url, cancellationToken);
            if (!answer.Ok)
            {
                continue;
            }

            var rows = Read(url, answer.Html!).Rows;
            foreach (var item in listing.Items.Where(i => i.Documents.Count == 0 && PageOf(i.DocumentsKey) == number))
            {
                var place = int.Parse(item.DocumentsKey![(number.Length + 1)..], CultureInfo.InvariantCulture);
                if (place < rows.Count && rows[place].Inserted == item.PublishedOn && rows[place].Item is { } row)
                {
                    item.Documents.AddRange(row.Documents);
                }
            }
        }
    }

    private static string? PageOf(string? key) => key?[..key.IndexOf('/', StringComparison.Ordinal)];

    /// <param name="Rows">Every row of the table in its place; no item for those without a file or that lead to the albo pretorio.</param>
    /// <param name="Albo">How many lead to the albo pretorio.</param>
    internal sealed record Page(bool Recognised, List<Publication> Items, List<(DateOnly? Inserted, Publication? Item)> Rows, int Albo);

    internal static Page Read(Uri url, string html)
    {
        var clean = ScriptRegex().Replace(html, " ");
        var items = new List<Publication>();
        var rows = new List<(DateOnly? Inserted, Publication? Item)>();
        var albo = 0;
        foreach (Match row in RowRegex().Matches(clean))
        {
            if (LinkRegex().Match(row.Value) is not { Success: true } link || InsertedRegex().Match(row.Value) is var inserted && !inserted.Success
                || !Uri.TryCreate(url, WebUtility.HtmlDecode(link.Groups["href"].Value), out var file) || file.Scheme is not ("http" or "https"))
            {
                continue;
            }

            if (link.Groups["href"].Value.StartsWith('#'))
            {
                rows.Add((Date(inserted), null)); // a title without a file
                continue;
            }

            file = Stable(file, url);
            if (IsAlbo(file))
            {
                albo++;
                rows.Add((Date(inserted), null));
                continue;
            }

            var title = SizeRegex().Replace(Text(link.Groups["text"].Value), string.Empty).Trim();
            title = title.Length > 0 ? title : "documento";
            var item = new Publication { Title = title, PublishedOn = Date(inserted), ModifiedOn = Date(ModifiedRegex().Match(row.Value)) };
            item.Documents.Add(new DiscoveredDocument(file.AbsoluteUri, title, TitleParser.Format(title) ?? TitleParser.Format(file.AbsolutePath)));
            items.Add(item);
            rows.Add((item.PublishedOn, item));
        }

        var grants = GrantYearsRegex().Match(clean);
        if (grants.Success)
        {
            foreach (var year in OptionYearRegex().Matches(grants.Value).Select(m => m.Groups[1].Value).Distinct(StringComparer.Ordinal))
            {
                var item = new Publication { Title = $"Atti di concessione {year}" };
                item.Documents.Add(new DiscoveredDocument(url.AbsoluteUri, "Atti di concessione", "HTML"));
                items.Add(item);
            }
        }

        var recognised = rows.Count > 0 || grants.Success || EmptyRegex().IsMatch(clean)
            || clean.Contains("/trasparenza/index/esporta-csv/", StringComparison.Ordinal);
        return new Page(recognised, items, rows, albo);
    }

    /// <summary>
    /// One address for one file: the portal writes the page of the list in it (<c>/page/4/documento/12</c>), which changes
    /// with every new publication, and at times leaves out the municipality's folder. Both forms open the same file.
    /// </summary>
    internal static Uri Stable(Uri link, Uri page)
    {
        if (link.Host != page.Host || !link.AbsolutePath.Contains("/zf/index.php/trasparenza/", StringComparison.Ordinal))
        {
            return link;
        }

        var path = PageOfFileRegex().Replace(link.PathAndQuery, "/documento/");
        var folder = page.AbsolutePath.IndexOf("/zf/index.php/", StringComparison.Ordinal);
        return new Uri(page, folder > 0 && path.StartsWith("/zf/", StringComparison.Ordinal) ? page.AbsolutePath[..folder] + path : path);
    }

    /// <summary>The albo pretorio, whose acts name people and expire: never read, wherever it is.</summary>
    private static bool IsAlbo(Uri url) =>
        url.Host.StartsWith("albo", StringComparison.OrdinalIgnoreCase) || AlboPathRegex().IsMatch(url.AbsolutePath);

    private static bool ReachesFarBack(List<Publication> items)
    {
        var dates = items.Select(i => i.PublishedOn).OfType<DateOnly>().ToList();
        return dates.Count > 0 && dates[^1] < dates.Max().AddYears(-YearsBack);
    }

    private static int LastPage(string html) =>
        PageRegex().Matches(html).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).DefaultIfEmpty(1).Max();

    private static DateOnly? Date(Match m) =>
        m.Success && DateOnly.TryParseExact(m.Groups[1].Value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static string Text(string html) =>
        WhitespaceRegex().Replace(WebUtility.HtmlDecode(TagRegex().Replace(html, " ")), " ").Trim();

    [GeneratedRegex(@"^/c\d{6}(?:_s)?/")]
    private static partial Regex MunicipalityFolderRegex();

    [GeneratedRegex(@"<script\b.*?</script>|<style\b.*?</style>|<!--.*?-->", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ScriptRegex();

    [GeneratedRegex(@"(?<open><ul\b)|(?<close></ul>)|<a\b[^>]*?\bhref=(?<q>[""'])(?<href>.*?)\k<q>[^>]*>(?<text>.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex MenuTokenRegex();

    [GeneratedRegex(@"/zf/index\.php/trasparenza/index/index/categoria/\d+/?$")]
    private static partial Regex SectionRegex();

    [GeneratedRegex(@"<tr\b[^>]*>(?:(?!<tr\b).)*?</tr>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex RowRegex();

    [GeneratedRegex(@"<a\b[^>]*?\bhref=(?<q>[""'])(?<href>.*?)\k<q>[^>]*>(?<text>.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"(?:^|\n)""((?:[^""]|"""")*)"";([^\r\n]*""\d{2}/\d{2}/\d{4}""[^\r\n]*)")]
    private static partial Regex CsvRowRegex();

    [GeneratedRegex(@"(\d{2}/\d{2}/\d{4})")]
    private static partial Regex CsvDateRegex();

    [GeneratedRegex(@"Inserit[ao] il\s+(\d{2}/\d{2}/\d{4}|-)", RegexOptions.IgnoreCase)]
    private static partial Regex InsertedRegex();

    [GeneratedRegex(@"Modificat[ao] il\s+(\d{2}/\d{2}/\d{4})", RegexOptions.IgnoreCase)]
    private static partial Regex ModifiedRegex();

    [GeneratedRegex(@"\s*\([\d.,]+\s*(?:bytes?|[KMG]?B)\)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex SizeRegex();

    [GeneratedRegex(@"<select\b[^>]*\bname=[""']anno_operazione[""'].*?</select>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex GrantYearsRegex();

    [GeneratedRegex(@"<option\b[^>]*>\s*(20\d{2})\s*</option>", RegexOptions.IgnoreCase)]
    private static partial Regex OptionYearRegex();

    [GeneratedRegex(@"Nessun (?:documento caricato|elemento estratto)", RegexOptions.IgnoreCase)]
    private static partial Regex EmptyRegex();

    [GeneratedRegex(@"/(?:mc|de)/|albo[-_]?(?:pretorio|online)", RegexOptions.IgnoreCase)]
    private static partial Regex AlboPathRegex();

    [GeneratedRegex(@"/trasparenza/index/index/categoria/\d+/page/(\d+)")]
    private static partial Regex PageRegex();

    [GeneratedRegex(@"/page/\d+/documento/")]
    private static partial Regex PageOfFileRegex();

    [GeneratedRegex(@"/page/\d+/?$|/$")]
    private static partial Regex PageSuffixRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
