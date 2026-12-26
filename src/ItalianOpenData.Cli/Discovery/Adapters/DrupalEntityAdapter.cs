using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ItalianOpenData.Survey;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// The site of Padova, with "Amministrazione trasparente" on the site itself: pages built by JavaScript (Angular) from the
/// contents of a Drupal, which the site's public API gives by the address of the page.
/// <list type="bullet">
/// <item><c>/api/entity?path=/bilanci</c> has the page's title, its text, and its parts: other texts, attachments, and lists
/// of the pages below it, whose addresses need not start with the section's.</item>
/// <item>The files are links in the texts ("GENNAIO" under a "2026" in bold), attachments, or the files of a document of the
/// site (<c>field_documenti</c>).</item>
/// <item>The pages copied from the site before have their links written twice, one inside the other: they are put right.</item>
/// <item>The payment times of each quarter and the total debts are written in the page itself: the page is the publication.</item>
/// <item>Each call for a job, and the procedures of each office, have a page of their own: that page is the publication.</item>
/// <item>Of the grants only years and formats are kept: titles and names of files may name people.</item>
/// </list>
/// </summary>
public sealed partial class DrupalEntityAdapter : ITransparencyAdapter
{
    public const string SectionPath = "/amministrazione-trasparente";

    /// <summary>Pages read at most for one section, below its own.</summary>
    public const int MaxPages = 14;

    /// <summary>How many levels below the section are read: a subsection, a publication of it.</summary>
    public const int MaxDepth = 2;

    /// <summary>The page of the budgets.</summary>
    private const string BudgetPath = "/bilancio-preventivo-e-consuntivo";

    /// <summary>The sections of the first level whose subsections are read for the index (the law has 23).</summary>
    private const int MaxSections = 30;

    /// <summary>The pages read in this run: sections link each other's, and the index has read the first level of them.</summary>
    private readonly ConcurrentDictionary<string, (Entity? Page, string? Problem)> _read = new(StringComparer.OrdinalIgnoreCase);

    public string PlatformId => "drupal-entity";

    public Uri Root(Uri transparencyUrl) => transparencyUrl;

    /// <summary>The address of the data of a page of the site.</summary>
    public static Uri Data(Uri page) => new(page, "/api/entity?path=" + page.AbsolutePath.TrimEnd('/'));

    private async Task<(Entity? Page, string? Problem)> ReadAsync(PoliteFetcher web, Uri page, CancellationToken cancellationToken)
    {
        var data = Data(page);
        if (!_read.TryGetValue(data.AbsoluteUri, out var read))
        {
            var answer = await web.GetScriptAsync(data, cancellationToken);
            read = answer.Ok && Parse(answer.Html!, page) is { } parsed ? (parsed, null) : (null, answer.Problem ?? "not the expected answer");
            _read[data.AbsoluteUri] = read;
        }

        return read;
    }

    /// <summary>The first two levels of the sections: each page only lists those right below it.</summary>
    public async Task<WebPage> IndexAsync(PoliteFetcher web, WebPage root, CancellationToken cancellationToken)
    {
        var (index, problem) = await ReadAsync(web, root.FinalUrl!, cancellationToken);
        if (index is null)
        {
            return root with { Ok = false, Html = null, Problem = $"the site's data of the page: {problem}" };
        }

        var links = new List<HtmlLink>();
        foreach (var section in index.Below.Take(MaxSections))
        {
            links.Add(section.Link);
            links.AddRange((await ReadAsync(web, section.Link.Url, cancellationToken)).Page?.Below.Select(b => b.Link) ?? []);
        }

        return root with { Html = Index(links) };
    }

    internal static string Index(IEnumerable<HtmlLink> links) =>
        links.DistinctBy(l => (l.Text, l.Url)).Aggregate(new StringBuilder("<ul>"), (html, l) => html.Append(CultureInfo.InvariantCulture, $"<li><a href=\"{WebUtility.HtmlEncode(l.Url.AbsoluteUri)}\">{WebUtility.HtmlEncode(l.Text)}</a></li>")).Append("</ul>").ToString();

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        var (section, problem) = await ReadAsync(web, sectionUrl, cancellationToken);
        if (section is null)
        {
            return new SectionListing { Url = sectionUrl, Recognised = false, Note = $"the site's data of the page: {problem}" };
        }

        if (GrantsRegex().IsMatch(sectionUrl.AbsolutePath))
        {
            return new SectionListing { Url = sectionUrl, Recognised = true, Items = Grants(section, sectionUrl), Note = "the lists that open in a program of their own are not read" };
        }

        var items = new List<Publication>();
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { sectionUrl.AbsolutePath.TrimEnd('/'), SectionPath };
        var lists = ListsRegex().IsMatch(sectionUrl.AbsolutePath);
        var calls = CallsRegex().IsMatch(sectionUrl.AbsolutePath);
        var skipped = 0;
        string? failure = null;
        Take(section, own: true);
        items.AddRange(section.Figures.Select(f => Page(f, sectionUrl, null)));
        var level = PagesOf(section).ToList();
        if (WorksRegex().IsMatch(sectionUrl.AbsolutePath) && (await ReadAsync(web, new Uri(sectionUrl, BudgetPath), cancellationToken)).Page is { } budget)
        {
            // The programme of public works is among the papers of the budget, which its own section does not link.
            level.AddRange(PagesOf(budget).Where(l => l.Text.Contains("lavori pubblici", StringComparison.OrdinalIgnoreCase)));
        }

        var left = MaxPages;
        for (var depth = 1; level.Count > 0; depth++)
        {
            var next = new List<HtmlLink>();
            foreach (var link in LatestFirst(level.Where(l => !PersonalPapers.Is(l.Text) && seen.Add(l.Url.AbsolutePath.TrimEnd('/')))))
            {
                if (depth > MaxDepth || left == 0)
                {
                    skipped++;
                    continue;
                }

                left--;
                var (read, unread) = await ReadAsync(web, link.Url, cancellationToken);
                if (read is null)
                {
                    failure ??= unread;
                    continue;
                }

                Take(read, own: false);
                next.AddRange(PagesOf(read));
            }

            level = next;
        }

        return new SectionListing
        {
            Url = sectionUrl,
            Recognised = items.Count > 0 || (failure is null && skipped == 0), // what was not read may have something
            Items = items,
            Note = items.Count == 0 && failure is not null ? $"a page of the section could not be read: {failure}" : skipped > 0 ? $"{skipped} older or minor subsections not read" : null,
        };

        IEnumerable<HtmlLink> PagesOf(Entity page)
        {
            if (!lists && !calls)
            {
                return page.Below.Select(b => b.Link).Concat(page.Linked);
            }

            // A page that is no list of others is a publication: its address is enough, there is no need to open it.
            items.AddRange(page.Below.Where(b => lists || !b.HasList).Where(b => !PersonalPapers.Is(b.Link.Text) && seen.Add(b.Link.Url.AbsolutePath.TrimEnd('/'))).Select(b => Page(b.Link.Text, b.Link.Url, b.Created)));
            return page.Below.Where(b => calls && b.HasList).Select(b => b.Link);
        }

        static Publication Page(string title, Uri url, DateOnly? created)
        {
            var item = new Publication { Title = title, PublishedOn = created };
            item.Documents.Add(new DiscoveredDocument(url.AbsoluteUri, title, "HTML"));
            return item;
        }

        void Take(Entity page, bool own)
        {
            foreach (var file in page.Files.Where(f => files.Add(f.Url)))
            {
                var context = YearRegex().IsMatch(file.Name) ? null : file.Heading ?? (own ? null : page.Title);
                var item = new Publication { Title = file.Name, Content = context, ModifiedOn = page.Changed };
                item.Documents.Add(new DiscoveredDocument(file.Url, file.Name, file.Format));
                items.Add(item);
            }
        }
    }

    public Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken) =>
        Task.CompletedTask; // the files come with the pages

    /// <summary>The grants, without anything that may name a person: year and format, at the address of the section.</summary>
    internal static List<Publication> Grants(Entity section, Uri sectionUrl) =>
        section.Files.Select(file =>
        {
            // The name of a file of grants may be a beneficiary's: its year is where the site put it, "/files/2026-06/".
            var title = $"Atti di concessione {FolderYearRegex().Match(file.Url).Groups[1].Value}".TrimEnd();
            var item = new Publication { Title = title };
            item.Documents.Add(new DiscoveredDocument(sectionUrl.AbsoluteUri, title, file.Format));
            return item;
        }).ToList();

    /// <summary>A file of a page; its heading is the title above it that says the year, when its name does not.</summary>
    internal sealed record EntityFile(string Name, string Url, string? Format, string? Heading);

    /// <summary>A page in the list of another; <paramref name="HasList"/> when it has a list of its own.</summary>
    internal sealed record EntityBelow(HtmlLink Link, DateOnly? Created, bool HasList);

    /// <summary>A page of the site as the API gives it.</summary>
    /// <param name="Below">The pages its lists have.</param>
    /// <param name="Linked">The pages of the site its texts link.</param>
    /// <param name="Figures">What the data written in its texts are, with their period.</param>
    internal sealed record Entity(string Title, DateOnly? Changed, IReadOnlyList<EntityBelow> Below, IReadOnlyList<HtmlLink> Linked, IReadOnlyList<EntityFile> Files, IReadOnlyList<string> Figures);

    /// <summary>What a page has, or null for any other answer.</summary>
    internal static Entity? Parse(string json, Uri page)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement is not { ValueKind: JsonValueKind.Object } root || !root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object || Text(data, "title") is not { Length: > 0 } title)
            {
                return null;
            }

            var below = new List<EntityBelow>();
            var figures = new List<string>();
            var linked = new List<HtmlLink>();
            var files = new List<EntityFile>();
            foreach (var property in data.EnumerateObject())
            {
                if (property.Name.EndsWith("_body", StringComparison.Ordinal))
                {
                    ReadText(property.Value);
                }
                else if (property.Name.EndsWith("_partials", StringComparison.Ordinal))
                {
                    foreach (var part in Array(property.Value))
                    {
                        ReadPart(part);
                    }
                }
                else if (property.Name == "field_documenti")
                {
                    foreach (var file in Array(property.Value))
                    {
                        AddFile(Text(file, "furl"), Text(file, "fname"), null);
                    }
                }
            }

            return new Entity(title, Date(data, "changed"), below, linked, files, figures);

            void ReadPart(JsonElement part)
            {
                foreach (var property in part.EnumerateObject())
                {
                    if (property.Name == "text_body")
                    {
                        ReadText(property.Value);
                    }
                    else if (property.Name == "information_loader_informazioni")
                    {
                        foreach (var item in Array(property.Value))
                        {
                            if (item.TryGetProperty("path", out var path) && path.ValueKind == JsonValueKind.Object && Text(path, "alias") is { Length: > 1 } alias && Uri.TryCreate(page, alias, out var url))
                            {
                                var hasList = item.TryGetProperty("information_partials", out var parts) && Array(parts).Any(p => Text(p, "type") == "information_loader");
                                below.Add(new EntityBelow(new HtmlLink(Text(item, "title"), url), Date(item, "created"), hasList));
                            }
                        }
                    }
                    else if (property.Name == "attachments_attachments")
                    {
                        foreach (var item in Array(property.Value))
                        {
                            if (item.TryGetProperty("field_media_file", out var file) && file.ValueKind == JsonValueKind.Object && file.TryGetProperty("uri", out var uri) && uri.ValueKind == JsonValueKind.Object)
                            {
                                AddFile(Text(uri, "url"), Text(item, "field_descrizione") is { Length: > 0 } described ? described : Text(file, "filename"), null);
                            }
                        }
                    }
                }
            }

            void ReadText(JsonElement body)
            {
                if (body.ValueKind != JsonValueKind.Object || Text(body, "processed") is not { Length: > 0 } text)
                {
                    return;
                }

                var html = Mended(text);
                figures.AddRange(FiguresIn(html));
                var headings = HeadingRegex().Matches(html).Select(m => (m.Index, Text: Markup.Text(m.Groups[2].Value))).Where(h => h.Text.Length <= 120 && YearRegex().IsMatch(h.Text)).ToList();
                foreach (var link in Markup.Links(html, page).Where(l => l.Url.Scheme is "http" or "https"))
                {
                    if (TitleParser.Format(link.Url.AbsolutePath) is not null || link.Url.AbsolutePath.StartsWith("/sites/default/files/", StringComparison.OrdinalIgnoreCase))
                    {
                        AddFile(link.Url.AbsoluteUri, link.Text, headings.LastOrDefault(h => h.Index < link.Index).Text);
                    }
                    else if (HtmlLinks.SameSite(link.Url.Host, page.Host) && link.Url.AbsolutePath.Length > 1 && !ToolRegex().IsMatch(link.Url.AbsolutePath) && link.Text.Length > 0)
                    {
                        linked.Add(new HtmlLink(link.Text, link.Url));
                    }
                }
            }

            void AddFile(string address, string name, string? heading)
            {
                if (address.Length > 0 && Uri.TryCreate(page, address, out var url) && url.Scheme is "http" or "https")
                {
                    var shown = name.Length > 0 && !name.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? name : Uri.UnescapeDataString(url.Segments[^1]).Replace('_', ' ');
                    files.Add(new EntityFile(shown, url.AbsoluteUri, TitleParser.Format(url.AbsolutePath), heading));
                }
            }
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>"Anno 2026 … III trimestre: -18,94", and a table of the debts by date: what they are and of when.</summary>
    internal static IEnumerable<string> FiguresIn(string html)
    {
        foreach (Match quarter in QuarterRegex().Matches(Markup.Text(html)))
        {
            foreach (Capture number in quarter.Groups["quarter"].Captures)
            {
                yield return $"Indicatore di tempestività dei pagamenti {number.Value} trimestre {quarter.Groups["year"].Value}";
            }
        }

        foreach (var table in Markup.Tables(html).Select(Markup.Text).Where(t => DebtsRegex().IsMatch(t)))
        {
            foreach (var year in YearRegex().Matches(table).Select(m => m.Value).Distinct())
            {
                yield return $"Ammontare complessivo dei debiti e numero delle imprese creditrici {year}";
            }
        }
    }

    /// <summary>
    /// A text whose HTML was taken for plain text and had its addresses made into links: <c>&amp;lt;a href=&amp;quot;&lt;a
    /// href="http://…&amp;quot;&amp;gt;Bilancio"&gt;http://…&lt;/a&gt; 2020&amp;lt;/a&amp;gt;</c>. The links added are taken away, the others read.
    /// </summary>
    internal static string Mended(string html)
    {
        if (!html.Contains("&lt;a href=", StringComparison.OrdinalIgnoreCase))
        {
            return html;
        }

        var plain = WebUtility.HtmlDecode(AddedLinkRegex().Replace(html, "$1"));
        return plain.Contains("=&quot;", StringComparison.Ordinal) ? WebUtility.HtmlDecode(plain) : plain;
    }

    private static List<HtmlLink> LatestFirst(IEnumerable<HtmlLink> links) => links.OrderByDescending(l => Markup.Year(l.Text)).ToList();

    private static IEnumerable<JsonElement> Array(JsonElement list) =>
        list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object) : [];

    private static DateOnly? Date(JsonElement content, string name) =>
        DateTimeOffset.TryParse(Text(content, name), CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? DateOnly.FromDateTime(date.DateTime) : null;

    private static string Text(JsonElement content, string name) =>
        content.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? SpaceRegex().Replace(value.GetString()!, " ").Trim() : string.Empty;

    [GeneratedRegex(@"\b(?:19|20)\d\d\b", RegexOptions.CultureInvariant)]
    private static partial Regex YearRegex();

    [GeneratedRegex(@"/files/((?:19|20)\d\d)-\d\d/", RegexOptions.CultureInvariant)]
    private static partial Regex FolderYearRegex();

    [GeneratedRegex(@"<(h[2-6]|strong|b)\b[^>]*>((?:(?!<a\b).)*?)</\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"<a href=""([^""]*)""[^>]*>[^<]*</a>", RegexOptions.IgnoreCase)]
    private static partial Regex AddedLinkRegex();

    [GeneratedRegex(@"/(?:sovvenzioni|atti-di-concessione)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GrantsRegex();

    [GeneratedRegex(@"/bandi-di-concorso\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CallsRegex();

    [GeneratedRegex(@"/tipologie-di-procedimento/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ListsRegex();

    [GeneratedRegex(@"/atti-di-programmazione-delle-opere", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WorksRegex();

    [GeneratedRegex(@"\bAnno (?<year>20\d\d)\b[^:]{0,60}?(?:\b(?<quarter>I{1,3}|IV) trimestre\s*:\s*-?\d+(?:[.,]\d+)?\W*)+", RegexOptions.CultureInvariant)]
    private static partial Regex QuarterRegex();

    /// <summary>The debts to suppliers, not those outside the budget, which the auditors write about.</summary>
    [GeneratedRegex(@"totale debit|imprese creditrici", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DebtsRegex();

    /// <summary>Pages of the site that are lists of everything on a subject, news, or people.</summary>
    [GeneratedRegex(@"^/(?:argomenti|novita|api|search|servizi|amministrazione/(?:personale|politici|uffici|aree))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ToolRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRegex();
}
