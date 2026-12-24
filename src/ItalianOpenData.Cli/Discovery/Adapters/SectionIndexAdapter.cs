using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ItalianOpenData.Survey;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// Sites of no known vendor whose "Amministrazione trasparente" is an index of the sections of the law. Nothing is known
/// of how they are made, so what a page adds is told by comparison: a link that the index, or a page above, already has
/// is the menu; the others are the section's own files, publications and subsections.
/// </summary>
public sealed partial class SectionIndexAdapter : ITransparencyAdapter
{
    public const string Platform = "section-index";

    /// <summary>Pages read at most for one section, below its own.</summary>
    public const int MaxPages = 20;

    /// <summary>Of these, at most so many linked by the section page itself.</summary>
    public const int MaxFirstPages = 10;

    /// <summary>Folders of a tree of documents: a few hundred bytes each, one per year and one per kind of document (Asti).</summary>
    private const int MaxFolders = 30;

    /// <summary>How many levels below the section are read: a subsection, a publication of it.</summary>
    public const int MaxDepth = 2;

    public string PlatformId => Platform;

    public Uri Root(Uri transparencyUrl) => transparencyUrl;

    /// <summary>Every link by its text and, when the text says more than the name of the section, by its address.</summary>
    public IReadOnlyList<(string Text, Uri Url)> SectionLinks(string html, Uri url) =>
        Markup.Links(Markup.Clean(html), url).SelectMany(l => new[] { (l.Text, l.Url), (SectionNames.FromAddress(l.Url), l.Url) }).ToList();

    public Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken) =>
        ReadAsync(web, [], sectionUrl, html, cancellationToken);

    public Task<SectionListing> ReadSectionAsync(PoliteFetcher web, WebPage index, Uri sectionUrl, string html, CancellationToken cancellationToken) =>
        ReadAsync(web, Markup.Links(Markup.Clean(index.Html!), index.FinalUrl!), sectionUrl, html, cancellationToken);

    /// <summary>The files come with the listing.</summary>
    public Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken) => Task.CompletedTask;

    private static async Task<SectionListing> ReadAsync(PoliteFetcher web, IReadOnlyList<Markup.Link> menu, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        var seen = menu.Select(l => Key(l.Url)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var entries = menu.Select(Entry).ToHashSet();
        seen.Add(Key(sectionUrl));
        var items = new List<Publication>();
        var left = MaxPages;
        var foldersLeft = MaxFolders;
        var skipped = 0;
        string? failure = null;
        string? unread = null;
        var own = SectionNames.Normalize(Markup.Text(HeadingRegex().Match(Markup.Clean(html)).Groups[1].Value));
        var fileShapes = new HashSet<string>(StringComparer.Ordinal);
        var level = new List<(Uri Url, string Html, string Part)> { (sectionUrl, html, string.Empty) };
        for (var depth = 0; level.Count > 0; depth++)
        {
            var below = new List<(int Rank, Markup.Link Link)>();
            foreach (var (url, pageHtml, part) in level)
            {
                var (folder, folderProblem) = await FolderAsync(web, url, pageHtml, cancellationToken);
                failure ??= folderProblem ?? (pageHtml.Contains("data-big-pipe-placeholder-id", StringComparison.Ordinal) ? "it came in pieces, to be completed by JavaScript" : null);
                var content = NavigationRegex().Replace(Markup.Clean(pageHtml), " ") + folder;
                var fresh = Markup.Links(content, url).GroupBy(l => Key(l.Url), StringComparer.OrdinalIgnoreCase).Where(g => seen.Add(g.Key) && !g.Any(l => entries.Contains(Entry(l))))
                    .Select(g => g.MaxBy(l => l.Text.Length)! with { Index = g.Min(l => l.Index) }).ToList();
                var files = fresh.Where(l => IsFile(l, url)).ToList();
                var headings = YearHeadings(content);
                string? HeadingOf(Markup.Link link) => headings.LastOrDefault(h => h.Index < link.Index).Text;
                for (var i = 0; i < files.Count; i++)
                {
                    // What is written before the next file is about this one: its date, its format.
                    var end = i + 1 < files.Count ? files[i + 1].Index : content.Length;
                    var after = Markup.Text(content[files[i].Index..Math.Min(end, files[i].Index + 1500)]);
                    items.Add(File(files[i], part, HeadingOf(files[i]), Markup.Date(after), TitleParser.Format(FileName(files[i].Url)) ?? FormatIn(after)));
                }

                var pages = fresh.Where(l => !IsFile(l, url) && IsPage(l, url) && !IsAnotherSection(l, sectionUrl, own)).ToList();
                unread ??= fresh.FirstOrDefault(l => LeadsElsewhere(l, url))?.Url.Host;
                below.AddRange(Markup.LatestFirst(pages).Select((l, rank) => (rank, l with { Text = Named(l.Text, part, HeadingOf(l)) })));

                // Figures written in the page itself: the page is the publication.
                if (files.Count == 0 && pages.Count == 0 && Markup.Tables(content).Any(t => Markup.Table(t).Rows.Count > 1))
                {
                    var title = part.Length > 0 ? part : Markup.Text(HeadingRegex().Match(content).Groups[1].Value);
                    items.Add(Single(title, null, new DiscoveredDocument(url.AbsoluteUri, title, "HTML")));
                }
            }

            // The first level (often one page a year) leaves some pages for what is below it.
            var reserved = depth == 0 ? MaxPages - MaxFirstPages : 0;
            level = [];
            foreach (var (_, link) in below.OrderBy(b => b.Rank))
            {
                // One address of a kind that served a file tells of the others ("/media/2301", "/media/2302"): no need to open them.
                if (fileShapes.Contains(Shape(link.Url)))
                {
                    items.Add(Single(link.Text, null, new DiscoveredDocument(link.Url.AbsoluteUri, link.Text, null)));
                    continue;
                }

                var isFolder = link.Url.AbsolutePath.StartsWith(FolderPath, StringComparison.Ordinal);
                if (depth >= MaxDepth || (isFolder ? foldersLeft : left - reserved) <= 0)
                {
                    skipped++;
                    continue;
                }

                _ = isFolder ? foldersLeft-- : left--;
                var page = await web.GetAsync(link.Url, cancellationToken);
                if (!page.Ok)
                {
                    failure ??= page.Problem;
                    continue;
                }

                if (page.IsFile)
                {
                    fileShapes.Add(Shape(link.Url));
                    items.Add(Single(link.Text, null, new DiscoveredDocument(link.Url.AbsoluteUri, link.Text, page.FileFormat)));
                }
                else
                {
                    level.Add((page.FinalUrl!, page.Html!, link.Text));
                }
            }
        }

        // With nothing found the section is empty when the page says so, or has its title and nothing else: not when it embeds
        // something, has no title (a page made by JavaScript), or sends to pages that were not read.
        var clean = Markup.Clean(html);
        var empty = items.Count == 0 && failure is null && unread is null && skipped == 0 && (NothingRegex().IsMatch(Markup.Text(clean)) || (HeadingRegex().IsMatch(clean) && !EmbedRegex().IsMatch(clean)));
        return new SectionListing
        {
            Url = sectionUrl,
            Recognised = items.Count > 0 || empty,
            Items = items,
            Note = items.Count == 0 && failure is not null ? $"a page of the section could not be read: {failure}"
                : items.Count == 0 && unread is not null ? $"no file on the page, which sends to another site, not read: {unread}"
                : items.Count == 0 ? "no file and no publication on the page"
                : skipped > 0 ? $"{skipped} older or minor subsections not read" : null,
        };
    }

    /// <summary>
    /// A tree of documents loaded after the page (Drupal, "visualizzazione alberatura": Torino, Cremona, Asti): the page asks
    /// /folder-content/&lt;number&gt; for the files and folders of one level, as JSON. Given as links, like any other page.
    /// </summary>
    private static async Task<(string Links, string? Problem)> FolderAsync(PoliteFetcher web, Uri url, string html, CancellationToken cancellationToken)
    {
        if (url.AbsolutePath.StartsWith(FolderPath, StringComparison.Ordinal))
        {
            return Tree(html);
        }

        if (FolderRegex().Match(html) is not { Success: true } root)
        {
            return (string.Empty, null);
        }

        var folder = await web.GetAsync(new Uri(url, FolderPath + root.Groups[1].Value), cancellationToken);
        return folder.Ok ? Tree(folder.Html!) : (string.Empty, folder.Problem);

        static (string, string?) Tree(string json) => FolderLinks(json) is { } links ? (links, null) : (string.Empty, "the list of documents came in another form");
    }

    private const string FolderPath = "/folder-content/";

    /// <summary>Null when the answer is not the tree we know: a page of error, not a folder without files.</summary>
    internal static string? FolderLinks(string json)
    {
        var links = new StringBuilder();
        try
        {
            using var folder = JsonDocument.Parse(json);
            if (folder.RootElement.ValueKind != JsonValueKind.Object || !folder.RootElement.TryGetProperty("files", out _))
            {
                return null;
            }

            foreach (var (list, address, tail) in new[] { ("files", "/media/", "/download"), ("subfolders", FolderPath, string.Empty) })
            {
                if (!folder.RootElement.TryGetProperty(list, out var entries) || entries.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var entry in entries.EnumerateArray())
                {
                    if (Value(entry, "id") is { Length: > 0 } id && id.All(char.IsAsciiDigit) && Value(entry, "nome") is { } name)
                    {
                        links.Append($"<a href=\"{address}{id}{tail}\">{WebUtility.HtmlEncode(name)}</a> {HttpText.FileFormat(Value(entry, "mime_type"))} ");
                    }
                }
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return links.ToString();
    }

    private static string? Value(JsonElement entry, string name) =>
        entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty(name, out var value) ? value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText() : null;

    private static Publication File(Markup.Link link, string part, string? heading, DateOnly? date, string? format)
    {
        var name = Uri.UnescapeDataString(FileName(link.Url));
        var text = GenericRegex().IsMatch(link.Text) ? (TitleParser.Format(name) is null ? string.Empty : name) : link.Text;
        var title = Named(text, part, heading);
        return Single(title.Length > 0 ? title : name, date, new DiscoveredDocument(link.Url.AbsoluteUri, text.Length > 0 ? text : name, format));
    }

    private static Publication Single(string title, DateOnly? date, DiscoveredDocument document)
    {
        var item = new Publication { Title = title, PublishedOn = date };
        item.Documents.Add(document);
        return item;
    }

    /// <summary>
    /// The titles inside a page, null for one that does not say the year of its files: "Bilancio di previsione 2026-2028" above
    /// "Allegato A" says what the file is; "Documenti" does not, and ends what the title before it said.
    /// </summary>
    private static List<(int Index, string? Text)> YearHeadings(string content) =>
        SubheadingRegex().Matches(content).Select(m => (m.Index, Text: Markup.Text(m.Groups[2].Value)))
            .Select(h => (h.Index, h.Text.Length <= 160 && Markup.Year(h.Text) > 0 && !OtherYearRegex().IsMatch(h.Text) ? h.Text : null)).ToList();

    /// <summary>"Rendiconto · Anno 2025": the page a file is on completes a title that does not say its year.</summary>
    private static string Named(string title, string part, string? heading) =>
        heading is not null && !title.Contains(heading, StringComparison.OrdinalIgnoreCase) && Markup.Year(title) is var year && (year == 0 || year == Markup.Year(heading))
            ? (GenericRegex().IsMatch(title) ? heading : $"{title} · {heading}") : Named(title, part);

    private static string Named(string title, string part) =>
        title.Length == 0 || GenericRegex().IsMatch(title) ? part
        : part.Length == 0 || title.Contains(part, StringComparison.OrdinalIgnoreCase) || (Markup.Year(title) > 0 && Markup.Year(part) > 0) ? title : $"{title} · {part}";

    /// <summary>A file, by the extension in its address (on any site) or by an address made to serve one (on this site only).</summary>
    private static bool IsFile(Markup.Link link, Uri page) =>
        !IsElsewhere(link) && ExtensionRegex().IsMatch(link.Url.AbsoluteUri)
        || (HtmlLinks.SameSite(link.Url.Host, page.Host) && (DownloadRegex().IsMatch(link.Url.PathAndQuery) || SizeRegex().IsMatch(link.Text)));

    /// <summary>A page of the section: not a tool of the site (search, print, login) nor a page of a list.</summary>
    private static bool IsPage(Markup.Link link, Uri page) =>
        HtmlLinks.SameSite(link.Url.Host, page.Host) && link.Text.Any(char.IsLetterOrDigit) && !IsElsewhere(link) && !link.Text.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !link.Text.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
        && !ToolRegex().IsMatch(link.Url.PathAndQuery) && !ToolTextRegex().IsMatch(link.Text) && !PersonalPapers.Is(link.Text);

    /// <summary>
    /// An entry of the menu by its text and the end of its address: Firenze writes its own at times below another folder
    /// ("/riscossioneonline/pagina/…").
    /// </summary>
    private static (string Text, string End) Entry(Markup.Link link) => (SectionNames.Normalize(link.Text), link.Url.PathAndQuery.TrimEnd('/').Split('/')[^1]);

    /// <summary>
    /// A link named like a section of the law is the menu, which some portals show whole only inside the sections: unless its
    /// address is below this section's, or it has this section's own name ("Atti di concessione" leading to the list of them).
    /// </summary>
    private static bool IsAnotherSection(Markup.Link link, Uri section, string own) =>
        SectionNames.IsOfTheLaw(SectionNames.Normalize(link.Text)) && SectionNames.Normalize(link.Text) != own && SectionNames.Normalize(link.Text) != SectionNames.FromAddress(section)
        && !(section.AbsolutePath.Length > 1 && link.Url.AbsolutePath.StartsWith(section.AbsolutePath.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase));

    /// <summary>Laws and guidelines of other institutions, which portals quote in every section ("Riferimenti").</summary>
    private static bool IsElsewhere(Markup.Link link) => InstitutionRegex().IsMatch(link.Url.Host) || ReferenceRegex().IsMatch(link.Text);

    /// <summary>A link to another site that is neither an institution's nor a button to share the page: data may be there.</summary>
    private static bool LeadsElsewhere(Markup.Link link, Uri page) =>
        link.Url.Scheme.StartsWith("http", StringComparison.Ordinal) && !HtmlLinks.SameSite(link.Url.Host, page.Host) && !IsElsewhere(link) && !HtmlLinks.IsShare(link.Url)
        && !ToolRegex().IsMatch(link.Url.PathAndQuery) && !ToolTextRegex().IsMatch(link.Text);

    /// <summary>An address with its numbers left out: what addresses of the same kind share.</summary>
    private static string Shape(Uri url) => DigitsRegex().Replace(url.PathAndQuery.TrimEnd('/'), "#");

    private static string FileName(Uri url) => url.AbsolutePath.Split('/')[^1];

    private static string? FormatIn(string text) =>
        FormatRegex().Match(text) is { Success: true } format ? format.Groups[1].Value.ToUpperInvariant() : null;

    private static string Key(Uri url) => (url.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? url.Host[4..] : url.Host) + url.PathAndQuery.TrimEnd('/');

    [GeneratedRegex(@"<(nav|footer)\b.*?</\1\s*>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex NavigationRegex();

    [GeneratedRegex(@"<(h[2-6])\b[^>]*>(.*?)</\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex SubheadingRegex();

    /// <summary>The year of a law, or of the page: not of the files.</summary>
    [GeneratedRegex(@"\b(?:decreto|d\.? ?lgs|legge|l\.|art\.|artt\.|articol[oi]|dpcm|dpr|aggiornat[oa]|aggiornamento|pubblicat[oa])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OtherYearRegex();

    [GeneratedRegex(@"<h1\b[^>]*>(.*?)</h1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"\.(?:pdf|p7m|xlsx?|xlsm|xml|csv|ods|odt|docx?|rtf|zip|rar|7z|json)(?:$|[?#&/])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExtensionRegex();

    [GeneratedRegex(@"task=document\.download|/download(?:[/?.]|$)|download_?file|/media/\d+/?$|visualizzadocumento|get_?file|serveblob[^?]*/blob|[?&]mode=download|serveattachment|@@download|scaricafile|[?&]event=vediallegato&", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DownloadRegex();

    /// <summary>"III Trimestre 2026 [.pdf 54,57 Kb]": the text of a link to a file says how big it is.</summary>
    [GeneratedRegex(@"\d\s*(?:kb|mb|kib|mib|byte)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SizeRegex();

    [GeneratedRegex(@"\b(pdf|p7m|xlsx?|xml|csv|ods|odt|docx?|rtf|zip)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FormatRegex();

    /// <summary>Texts that say what to do with a link, not what it is.</summary>
    [GeneratedRegex(@"^\W*(?:scarica|download|apri|visualizza|vedi|pdf|allegat[oi]|file|leggi|continua|vai|dettagli[oi]?|clicca|qui|link|consulta|documento)\b(?:\W+(?:qui|il|lo|la|i|gli|di|tutto|altro|più|file|documento|allegato|pdf|al|alla|pagina|dettagli[oi]?|la pagina))*\W*$|^\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GenericRegex();

    /// <summary>"csv-download" starts a job on the server and opens a session, after which Drupal serves its pages in pieces (Torino).</summary>
    [GeneratedRegex(@"/(?:login|csv-download|batch|systemprint|accedi|search|cerca|ricerca|tag|tags|author|feed|rss|calendar\w*|share\w*|print|stampa|argoment[oi]|privacy\w*|cookie\w*|albo\w*|user|registrat\w*|wp-admin|wp-login\.php)(?:[/?.]|$)|[?&](?:print|share|replytocom|sort|order|tmpl=component|format=(?:feed|pdf))\b|albo-?pretorio", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ToolRegex();

    [GeneratedRegex(@"^\W*(?:\d{1,3}|stampa|condividi|login|accedi|area riservata|registrati|torna\b.*|indietro|avanti|(?:pagina )?(?:successiv|precedent)\w*|ultima|prima|pagina \d+|mappa.*|rss|e-?mail|invia.*|home|homepage|albo pretorio.*|privacy.*|cookie.*|accessibilit.*)\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ToolTextRegex();

    [GeneratedRegex(@"(?:^|\.)(?:anticorruzione|normattiva|gazzettaufficiale|governo|funzionepubblica|parlamento|camera|senato|garanteprivacy|agid)(?:\.gov)?\.it$|(?:^|\.)eur-lex\.europa\.eu$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InstitutionRegex();

    [GeneratedRegex(@"^\W*(?:riferiment[oi]\b|normativa\b|linee guida (?:anac|agid)|(?:decreto legislativo|d\.? ?lgs\.?|legge|l\.|dpr|dpcm)\s*(?:n\.?\s*)?\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReferenceRegex();

    [GeneratedRegex(@"\bdocument-browser-root-(\d+)\b")]
    private static partial Regex FolderRegex();

    [GeneratedRegex(@"\d+")]
    private static partial Regex DigitsRegex();

    [GeneratedRegex(@"<(?:iframe|frame|object|embed)\b", RegexOptions.IgnoreCase)]
    private static partial Regex EmbedRegex();

    [GeneratedRegex(@"non (?:ci sono|sono (?:presenti|disponibili|stati)|è presente|vi sono|risultano)|nessun[ao]?\b|in (?:fase di )?(?:aggiornamento|allestimento|lavorazione)|contenuto non disponibile|sezione (?:vuota|in costruzione)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NothingRegex();
}
