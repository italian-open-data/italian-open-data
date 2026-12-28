using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ItalianOpenData.Transit;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// ComWeb (epublic.it, Siscom), municipal websites of Piedmont and Lombardy above all, whose "Amministrazione trasparente"
/// is part of the site: <c>/it-it/amministrazione-trasparente/&lt;section&gt;/&lt;subsection&gt;</c>.
/// <list type="bullet">
/// <item>Pages come whole from the server, in two themes with the same parts: "Documenti" (cards, each with a heading
/// and its files), "Tabella", "Obblighi normativi" (the subsections), "Sezioni collegate" (links).</item>
/// <item>Files are at <c>/it-it/download/&lt;name&gt;-&lt;ids&gt;</c>, with no extension: the format and the date are written
/// beside the link, "[.pdf 224,89 Kb - 28/04/2026 ]".</item>
/// <item>A section may have a menu of years (<c>…/2025/</c>). The municipality chooses the year: the one of the data,
/// the one of publication, or every year a document stays valid. So a year in the title or in the files comes first, and
/// the menu's only completes a title without one ("I trimestre"), for a file listed under that year alone.</item>
/// <item>Budgets are cards with tens of attachments ("All. b - fondo pluriennale 2027"): each card is one publication.</item>
/// <item>Grants are a table that names the beneficiaries: the adapter counts its rows and reads nothing else.</item>
/// <item>Job competitions are a table of a year, with a page for each call; the same list is a CSV file, <c>/it-it/csv/concorsi/2026</c>,
/// with the dates and the files of every call: that is what the adapter reads.</item>
/// <item>Sections link the applications Siscom hosts, read by <see cref="SiscomBilanci"/> and <see cref="SaturnWeb"/>,
/// and the town plan's page elsewhere on the site.</item>
/// </list>
/// </summary>
public sealed partial class ComWebAdapter : ITransparencyAdapter
{
    /// <summary>Years read per section, the most recent first: the scores look at the latest editions.</summary>
    public const int Years = 3;

    /// <summary>Subsections read at most per section.</summary>
    public const int MaxSubsections = 8;

    /// <summary>Other pages of the site read at most, when a section links them.</summary>
    public const int MaxLinkedPages = 4;

    /// <summary>Years of job competitions read: a call is of use for twelve months.</summary>
    public const int CallYears = 2;

    /// <summary>The list of a year has a few dozen calls.</summary>
    private const int MaxCallsBytes = 5 * 1024 * 1024;

    public string PlatformId => "comweb";

    /// <summary>2: the budgets in the portal Siscom hosts. 3: the job competitions.</summary>
    public int ReaderVersion => 3;

    public bool ReadsMoreOf(DatasetDiscovery previous) => previous.Dataset == "A32" && previous.Outcome == "section_empty";

    public Uri Root(Uri transparencyUrl) => transparencyUrl;

    /// <summary>"Atti di concessione" in the index often is a link to SaturnWeb.</summary>
    public bool ReadsOffSite(Uri url) => SaturnWeb.Is(url);

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        if (SaturnWeb.Is(sectionUrl))
        {
            return await SaturnWeb.ReadAsync(web, sectionUrl, html, cancellationToken);
        }

        if (Read(sectionUrl, html) is not { } page)
        {
            return new SectionListing { Url = sectionUrl, Recognised = false };
        }

        var notes = new List<string>();
        var items = await ReadYearsAsync(web, page, null, notes, cancellationToken);
        foreach (var (url, name) in page.Subsections.Take(MaxSubsections))
        {
            var answer = await web.GetAsync(url, cancellationToken);
            if (answer.Ok && Read(url, answer.Html!) is { } subsection)
            {
                items.AddRange(await ReadYearsAsync(web, subsection, name, notes, cancellationToken));
            }
            else
            {
                notes.Add($"subsection not read: {answer.Problem ?? "not a page the adapter knows"}");
            }
        }

        if (page.Subsections.Count > MaxSubsections)
        {
            notes.Add($"only {MaxSubsections} of {page.Subsections.Count} subsections read");
        }

        foreach (var list in CallLists(sectionUrl, html))
        {
            var file = await web.DownloadAsync(list, MaxCallsBytes, cancellationToken);
            if (!file.Ok || Calls(file.Content!) is not { } calls)
            {
                return new SectionListing { Url = sectionUrl, Recognised = false, Note = $"the list of the job competitions was not read: {file.Problem ?? "it is not a table of them"}" };
            }

            items.AddRange(calls);
        }

        await ReadLinksAsync(web, page, items, notes, cancellationToken);
        return new SectionListing { Url = sectionUrl, Recognised = true, Items = items, Note = notes.Count > 0 ? string.Join("; ", notes.Distinct(StringComparer.Ordinal)) : null };
    }

    public Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken) =>
        Task.CompletedTask; // files come with the listing

    /// <summary>For the section of the job competitions, the CSV files of the latest years in its menu; none for the others.</summary>
    internal static List<Uri> CallLists(Uri section, string html) =>
        CallsPathRegex().Match(section.AbsolutePath) is { Success: true } path
            ? CallsYearRegex().Matches(html).Select(m => int.Parse(m.Groups[1].ValueSpan, CultureInfo.InvariantCulture)).Where(y => y <= DateTime.UtcNow.Year).Distinct().OrderDescending().Take(CallYears)
                .Select(y => new Uri(section, $"/{path.Groups[1].Value}/csv/concorsi/{y}")).ToList()
            : [];

    /// <summary>
    /// The calls of a year with their files: which are of the call, and which are results or ranking lists that stay out, the names say
    /// afterwards. The column with the results is not looked at. Null when it is not that list.
    /// </summary>
    internal static List<Publication>? Calls(byte[] csv)
    {
        using var text = new StreamReader(new MemoryStream(csv, writable: false), Encoding.UTF8);
        var rows = new CsvRows(text, ';');
        if (!rows.Read() || (rows.Column("Data di pubblicazione"), rows.Column("Oggetto"), rows.Column("Allegati")) is not (>= 0 and var date, >= 0 and var subject, >= 0 and var attached))
        {
            return null;
        }

        var items = new List<Publication>();
        while (rows.Read())
        {
            var item = new Publication
            {
                Title = Text(rows[subject].ToString()),
                PublishedOn = DateOnly.TryParseExact(rows[date], "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null,
            };
            foreach (var address in rows[attached].ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (Uri.TryCreate(address, UriKind.Absolute, out var url) && url.Scheme is "http" or "https" && url.AbsolutePath.Contains("/download/", StringComparison.OrdinalIgnoreCase))
                {
                    var name = FileIdsRegex().Replace(url.Segments[^1], string.Empty).Replace('-', ' ');
                    item.Documents.Add(new DiscoveredDocument(url.AbsoluteUri, name, null)); // the list does not say the format
                }
            }

            items.Add(item);
        }

        return items;
    }

    /// <summary>The publications of a page and of the latest years of its menu.</summary>
    private static async Task<List<Publication>> ReadYearsAsync(PoliteFetcher web, Page page, string? subsection, List<string> notes, CancellationToken cancellationToken)
    {
        var pages = new List<Page> { page };
        var latest = page.Menu.Where(y => y.Year <= DateTime.UtcNow.Year + 1).OrderByDescending(y => y.Year).Take(Years);
        foreach (var (year, url) in latest.Where(y => y.Year != page.Year))
        {
            var answer = await web.GetAsync(url, cancellationToken);
            if (answer.Ok && Read(url, answer.Html!) is { } other)
            {
                pages.Add(other with { Year = year });
            }
            else
            {
                notes.Add($"year {year} not read: {answer.Problem ?? "not a page the adapter knows"}");
            }
        }

        return Publications(pages, subsection);
    }

    /// <summary>What the pages of a section, one per year, publish.</summary>
    internal static List<Publication> Publications(IReadOnlyList<Page> pages, string? subsection = null)
    {
        // A menu that reaches years to come lists how long documents stay valid, not the years they are about.
        var validity = pages.Any(p => p.Menu.Any(y => y.Year > DateTime.UtcNow.Year + 1));
        var timesListed = pages.SelectMany(p => p.Cards.SelectMany(c => c.Files).Select(f => f.Url).Distinct()).GroupBy(u => u, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var items = new List<Publication>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var page in pages)
        {
            var budget = page.Url.AbsolutePath.Contains("/bilancio-preventivo", StringComparison.OrdinalIgnoreCase);
            foreach (var card in page.Cards)
            {
                var files = card.Files.Where(f => seen.Add(f.Url)).ToList();
                if (files.Count == 0)
                {
                    continue;
                }

                if (budget && card.Heading.Length > 0)
                {
                    var year = HasYear(card.Heading) ? null : BudgetYear(card.Heading, files, validity ? null : page.Year);
                    var item = new Publication { Title = Join(card.Heading, year?.ToString(CultureInfo.InvariantCulture)), PublishedOn = files.Min(f => f.PublishedOn) };
                    item.Documents.AddRange(files.Select(f => new DiscoveredDocument(f.Url, f.Name, f.Format)));
                    items.Add(item);
                    continue;
                }

                foreach (var file in files)
                {
                    var title = Join(Join(file.Name, card.Heading), subsection);
                    if (!validity && page.Year is { } menuYear && timesListed[file.Url] == 1 && !HasYear(title))
                    {
                        title = Join(title, menuYear.ToString(CultureInfo.InvariantCulture));
                    }

                    var item = new Publication { Title = title, PublishedOn = file.PublishedOn };
                    item.Documents.Add(new DiscoveredDocument(file.Url, file.Name, file.Format));
                    items.Add(item);
                }
            }

            for (var row = 0; row < page.Grants; row++)
            {
                var item = new Publication { Title = page.Year is { } y ? $"Atti di concessione {y}" : "Atti di concessione" };
                item.Documents.Add(new DiscoveredDocument(page.Url.AbsoluteUri, item.Title, "HTML"));
                items.Add(item);
            }
        }

        return items;
    }

    /// <summary>
    /// The year of a budget card: the first of the three years its files name ("2026-2028") or, for the accounts, the one
    /// after "rendiconto". Without them the menu's year, less one for accounts published within it: a year's accounts are
    /// approved in the year that follows.
    /// </summary>
    internal static int? BudgetYear(string heading, IReadOnlyList<File> files, int? menuYear)
    {
        var accounts = AccountsRegex().IsMatch(heading);
        var named = files
            .Select(f => (accounts ? AccountsYearRegex() : ThreeYearsRegex()).Match(f.Name.Replace('_', ' ')))
            .Where(m => m.Success)
            .Select(m => int.Parse(m.Groups[1].ValueSpan, CultureInfo.InvariantCulture))
            .Where(y => y <= TitleParser.MaxYear)
            .GroupBy(y => y)
            .OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key)
            .FirstOrDefault();
        if (named is not null)
        {
            return named.Key;
        }

        return accounts && menuYear is { } year && files.Min(f => f.PublishedOn) is { } published && published.Year <= year ? year - 1 : menuYear;
    }

    /// <summary>The applications and pages a section links under "Sezioni collegate".</summary>
    private static async Task ReadLinksAsync(PoliteFetcher web, Page page, List<Publication> items, List<string> notes, CancellationToken cancellationToken)
    {
        var hosts = new List<string>();
        var read = 0;
        foreach (var (url, name) in page.Links)
        {
            SectionListing? portal = null;
            if (page.Url.AbsolutePath.Contains("/bilancio-preventivo", StringComparison.OrdinalIgnoreCase) && SiscomBilanci.Link($"<a href=\"{WebUtility.HtmlEncode(url.AbsoluteUri)}\">", page.Url) is { } budget)
            {
                portal = await SiscomBilanci.ReadAsync(web, budget, null, cancellationToken);
            }
            else if (SaturnWeb.Is(url))
            {
                // The table on the site often stops where the application begins ("Atti di concessione (dal 2017)").
                var lastYear = DateTime.UtcNow.Year - 1;
                if (items.Any(i => TitleParser.Period(i.Title, Model.PeriodKind.Year) is { } p && p.Year >= lastYear))
                {
                    continue;
                }

                var answer = await web.GetAsync(url, cancellationToken);
                portal = answer.Ok
                    ? await SaturnWeb.ReadAsync(web, answer.FinalUrl ?? url, answer.Html!, cancellationToken)
                    : new SectionListing { Url = url, Recognised = false, Note = $"the SaturnWeb page the section links did not answer: {answer.Problem}" };
            }
            else if (SameSite(url, page.Url))
            {
                // Another section is read only in place of an empty one; the rest of the site (the town plan) always.
                var section = url.AbsolutePath.Contains("/amministrazione-trasparente", StringComparison.OrdinalIgnoreCase);
                if ((section && items.Count > 0) || read++ >= MaxLinkedPages)
                {
                    continue;
                }

                var answer = await web.GetAsync(url, cancellationToken);
                if (answer.Ok && Read(answer.FinalUrl ?? url, answer.Html!, wholePage: !section) is { } other)
                {
                    items.AddRange(Publications([other], name));
                }
            }
            else
            {
                hosts.Add(url.Host);
            }

            if (portal is not null)
            {
                items.AddRange(portal.Items);
                if (portal.Note is not null)
                {
                    notes.Add(portal.Note);
                }
            }
        }

        if (items.Count == 0 && hosts.Count > 0)
        {
            notes.Add($"the section only links elsewhere: {string.Join(", ", hosts.Distinct(StringComparer.OrdinalIgnoreCase).Take(3))}");
        }
    }

    /// <summary>One page, or null when it is not ComWeb's.</summary>
    /// <param name="wholePage">For the pages outside "Amministrazione trasparente": files are under any heading.</param>
    internal static Page? Read(Uri url, string html, bool wholePage = false)
    {
        var start = ContentRegex().Match(html);
        if (!start.Success || !html.Contains("ComWeb", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var end = EndRegex().Match(html, start.Index);
        var content = end.Success ? html[start.Index..end.Index] : html[start.Index..];
        content = NoiseRegex().Replace(content, " ");

        var page = new Page(url, null, [], [], [], [], 0);
        foreach (Match m in YearLinkRegex().Matches(content))
        {
            if (Uri.TryCreate(url, WebUtility.HtmlDecode(m.Groups["href"].Value), out var yearUrl))
            {
                var year = int.Parse(m.Groups["year"].ValueSpan, CultureInfo.InvariantCulture);
                page.Menu.Add((year, new Uri(yearUrl.GetLeftPart(UriPartial.Path))));
                if (m.Groups["class"].Value.Split(' ').Contains("active", StringComparer.Ordinal))
                {
                    page = page with { Year = year };
                }
            }
        }

        var part = wholePage ? Part.Documents : Part.None;
        foreach (Match m in TokenRegex().Matches(content))
        {
            if (m.Groups["heading"].Success)
            {
                var heading = Text(m.Groups["heading"].Value);
                if (m.Groups["attributes"].Value.Contains("card-header", StringComparison.Ordinal))
                {
                    page.Cards.Add(new Card(heading, []));
                }
                else if (!wholePage)
                {
                    part = heading.ToLowerInvariant() switch
                    {
                        "documenti" => Part.Documents,
                        "sezioni collegate" => Part.Links,
                        "obblighi normativi" => Part.Subsections,
                        _ => Part.None,
                    };
                }

                continue;
            }

            if (part == Part.None || !Uri.TryCreate(url, WebUtility.HtmlDecode(m.Groups["href"].Value), out var target) || target.Scheme is not ("http" or "https"))
            {
                continue;
            }

            var label = LinkNoteRegex().Replace(Text(m.Groups["label"].Value), string.Empty).Trim();
            if (part == Part.Documents)
            {
                AddFile(page, target, label, Text(m.Groups["info"].Value), wholePage);
            }
            else if (label.Length > 0 && target.AbsoluteUri != url.AbsoluteUri)
            {
                (part == Part.Links ? page.Links : page.Subsections).Add((target, label));
            }
        }

        // Subsections that lead to a ministry's site are not the municipality's publications.
        page.Subsections.RemoveAll(s => !SameSite(s.Url, url));
        return page with { Grants = Grants(content) };
    }

    private static void AddFile(Page page, Uri target, string label, string info, bool wholePage)
    {
        var details = FileInfoRegex().Match(info.Length > 0 ? info : label);
        var name = info.Length > 0 || !details.Success ? label : label[..details.Index].Trim();
        var download = SameSite(target, page.Url) && target.AbsolutePath.Contains("/download/", StringComparison.OrdinalIgnoreCase);
        var format = details.Success ? details.Groups["format"].Value.ToUpperInvariant() : TitleParser.Format(target.AbsolutePath);
        if (name.Length == 0 || (!download && format is null) || (wholePage && (!download || ServiceFileRegex().IsMatch(name))))
        {
            return;
        }

        if (page.Cards.Count == 0)
        {
            page.Cards.Add(new Card(string.Empty, []));
        }

        page.Cards[^1].Files.Add(new File(
            target.AbsoluteUri,
            name,
            format,
            details.Success && DateOnly.TryParseExact(details.Groups["date"].Value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null));
    }

    /// <summary>The rows of the table of grants, which name people and firms: only how many.</summary>
    private static int Grants(string content) =>
        GrantsTableRegex().Match(content) is { Success: true } table ? RowRegex().Count(table.Groups[1].Value) : 0;

    private static bool HasYear(string title) => TitleParser.Exact(title, Model.PeriodKind.Year) is not null;

    private static bool SameSite(Uri a, Uri b) => HostName(a) == HostName(b);

    private static string HostName(Uri url) => url.Host.StartsWith("www.", StringComparison.Ordinal) ? url.Host[4..] : url.Host;

    /// <summary>"name · context", unless one already says the other.</summary>
    private static string Join(string name, string? context) =>
        string.IsNullOrEmpty(context) || Plain(name).Contains(Plain(context), StringComparison.Ordinal) ? name
        : name.Length == 0 ? context
        : $"{name} · {context}";

    private static string Plain(string text) => string.Concat(text.ToLowerInvariant().Where(char.IsLetterOrDigit));

    private static string Text(string html) => SpacesRegex().Replace(WebUtility.HtmlDecode(TagRegex().Replace(html, " ")), " ").Trim();

    private enum Part
    {
        None,
        Documents,
        Links,
        Subsections,
    }

    internal sealed record File(string Url, string Name, string? Format, DateOnly? PublishedOn);

    internal sealed record Card(string Heading, List<File> Files);

    /// <param name="Year">The year selected in the menu, if the page has one.</param>
    /// <param name="Grants">Rows of the table of grants.</param>
    internal sealed record Page(Uri Url, int? Year, List<(int Year, Uri Url)> Menu, List<Card> Cards, List<(Uri Url, string Name)> Subsections, List<(Uri Url, string Name)> Links, int Grants);

    [GeneratedRegex(@"id=""(?:main-container|content)""", RegexOptions.IgnoreCase)]
    private static partial Regex ContentRegex();

    [GeneratedRegex(@"^/([a-z]{2}-[a-z]{2})/(?:[^/]+/)*bandi-di-concorso(?:/\d{4})?/?$", RegexOptions.IgnoreCase)]
    private static partial Regex CallsPathRegex();

    [GeneratedRegex(@"href=""[^""]*/bandi-di-concorso/(20\d\d)/?#", RegexOptions.IgnoreCase)]
    private static partial Regex CallsYearRegex();

    // "bando-di-concorso-128878-2-896-f10f5fcd3f648648d8f8911bab93874a": the numbers are the site's own.
    [GeneratedRegex(@"-\d+(?:-\d+)*-[0-9a-f]{32}$", RegexOptions.IgnoreCase)]
    private static partial Regex FileIdsRegex();

    // The note on personal data, the menu of all sections (older theme), the opinion form, the footer.
    [GeneratedRegex(@"I dati personali pubblicati sono riutilizzabili|<h2 class=""nav-title""|Quanto sono chiare le informazioni|<footer\b", RegexOptions.IgnoreCase)]
    private static partial Regex EndRegex();

    [GeneratedRegex(@"<script\b.*?</script>|<style\b.*?</style>|<!--.*?-->", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex NoiseRegex();

    [GeneratedRegex(@"<a\s+class=""(?<class>[^""]*)""\s+href=""(?<href>[^""]*/(?<year>(?:19|20)\d\d)/#[^""]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex YearLinkRegex();

    [GeneratedRegex(@"<h(?<n>[2-5])(?<attributes>[^>]*)>(?<heading>.*?)</h\k<n>>|<a\b[^>]*?href=""(?<href>[^""]*)""[^>]*>(?<label>.*?)</a>(?:\s*<span[^>]*>\s*(?<info>\[\.[^\]]*\])\s*</span>)?", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex TokenRegex();

    // "[.pdf 224,89 Kb - 28/04/2026 ]": two dates are the first publication and the last change.
    [GeneratedRegex(@"\[\.(?<format>\w{1,5})\b[^\]]*?(?:-\s*(?<date>\d\d/\d\d/\d{4})[^\]]*)?\]", RegexOptions.IgnoreCase)]
    private static partial Regex FileInfoRegex();

    [GeneratedRegex(@"\(Apre il link in una nuova scheda\)", RegexOptions.IgnoreCase)]
    private static partial Regex LinkNoteRegex();

    [GeneratedRegex(@"<table id=""table-AttiConcessione"".*?<tbody>(.*?)</tbody>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex GrantsTableRegex();

    [GeneratedRegex(@"<tr\b", RegexOptions.IgnoreCase)]
    private static partial Regex RowRegex();

    [GeneratedRegex(@"rendicont|consuntiv|conto economico|stato patrimoniale", RegexOptions.IgnoreCase)]
    private static partial Regex AccountsRegex();

    [GeneratedRegex(@"(?:rendiconto|consuntivo|conto economico|stato patrimoniale)\D{0,40}\b(20\d\d)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AccountsYearRegex();

    [GeneratedRegex(@"\b(20\d\d)\s?[-/ ]\s?(?:20)?\d\d\b", RegexOptions.IgnoreCase)]
    private static partial Regex ThreeYearsRegex();

    // What the page of a service adds to its documents.
    [GeneratedRegex(@"termini e condizioni|condizioni di servizio|modul[oi]\b|\bmodulo|informativa|privacy", RegexOptions.IgnoreCase)]
    private static partial Regex ServiceFileRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpacesRegex();
}
