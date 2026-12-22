using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// Soluzioni PA, "OpenWeb" portal: <c>/openweb/trasparenza/</c> on the municipality's own host or on
/// <c>&lt;municipality&gt;.soluzionipa.it</c>.
/// <list type="bullet">
/// <item>The index carries the whole menu; a section is <c>pagina.php?id=&lt;n&gt;</c>: some text and the links to its registers,
/// <c>/openweb/pratiche/registri.php?sezione=&lt;name&gt;</c>.</item>
/// <item>A register is a table of acts, the latest first: year, description, number, date. Only its first page is read
/// (15 acts): the others need a session's token. Its "open format" CSV has nothing but the header.</item>
/// <item>The files are in the page of each act (<c>dett_registri.php</c>), as <c>/openweb/portal/doc.php?id=...</c> links with
/// the format in the "type" attribute. The portal remembers the last register seen, and says "Documento non trovato"
/// (with HTTP 200) for the acts of another: a register is opened again before its acts.</item>
/// <item>"Dati sui pagamenti" is a table in the page; <c>flussiPresenti.php</c> tells its quarters. Their ZIP files are under
/// <c>/data</c>, which robots.txt forbids: the page is given instead.</item>
/// <item>The registers of grants name people: only the year of each row is read, and no act is opened.</item>
/// </list>
/// Most copies sit behind a firewall that refuses programs (HTTP 403): those stay closed.
/// </summary>
public sealed partial class OpenWebAdapter : ITransparencyAdapter
{
    public string PlatformId => "soluzionipa-openweb";

    /// <summary>Registers read at most per section.</summary>
    public const int MaxRegisters = 8;

    /// <summary>A shorter title ("1° trimestre 2026") is completed with the register's name.</summary>
    public const int ShortTitle = 25;

    /// <summary>For each host, the register its session is on.</summary>
    private readonly ConcurrentDictionary<string, string> _open = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The survey may have found a register or the grants of the same portal.</summary>
    public Uri Root(Uri transparencyUrl) =>
        transparencyUrl.AbsolutePath.StartsWith("/openweb/", StringComparison.OrdinalIgnoreCase) ? new Uri(transparencyUrl, "/openweb/trasparenza/") : transparencyUrl;

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        if (!html.Contains("/openweb/", StringComparison.Ordinal) || Content(html) is not { } content)
        {
            return new SectionListing { Url = sectionUrl, Recognised = false };
        }

        var items = new List<Publication>();
        var notes = new List<string>();
        var links = Links(content, sectionUrl);
        foreach (var file in links.Where(l => FileRegex().IsMatch(l.Url.AbsolutePath)))
        {
            var item = new Publication { Title = file.Text };
            item.Documents.Add(Document(file));
            items.Add(item);
        }

        var pages = links.Where(l => ReadablePageRegex().IsMatch(l.Url.AbsolutePath) && !l.Url.Query.Contains("page%5D", StringComparison.OrdinalIgnoreCase) && !l.Url.Query.Contains("page]", StringComparison.Ordinal))
            .DistinctBy(l => l.Url.AbsoluteUri)
            .ToList();
        foreach (var link in pages.Take(MaxRegisters))
        {
            var page = await web.GetAsync(link.Url, cancellationToken);
            _open[link.Url.Host] = RegisterRegex().Match(link.Url.Query).Value;
            if (!page.Ok)
            {
                notes.Add($"\"{link.Text}\" could not be downloaded: {page.Problem}");
                continue;
            }

            if (link.Url.AbsolutePath.EndsWith("/flussiPresenti.php", StringComparison.OrdinalIgnoreCase))
            {
                items.AddRange(Payments(page.Html!, sectionUrl));
                continue;
            }

            items.AddRange(Register(page.Html!, link.Url, link.Text));
            if (NextPageRegex().IsMatch(page.Html!))
            {
                notes.Add($"\"{link.Text}\": only the latest acts read (first page)");
            }
        }

        if (pages.Count > MaxRegisters)
        {
            notes.Add($"only {MaxRegisters} of {pages.Count} registers read");
        }

        if (items.Count == 0 && pages.Count == 0)
        {
            var hosts = links.Where(l => l.Url.Host != sectionUrl.Host).Select(l => l.Url.Host).Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToList();
            if (hosts.Count > 0)
            {
                notes.Add($"the section only links elsewhere: {string.Join(", ", hosts)}");
            }
        }

        return new SectionListing { Url = sectionUrl, Recognised = true, Items = items, Note = notes.Count > 0 ? string.Join("; ", notes) : null };
    }

    /// <summary>Opens the page of each act: its files are there.</summary>
    public async Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken)
    {
        foreach (var item in items)
        {
            if (item.DocumentsKey is null || !Uri.TryCreate(item.DocumentsKey, UriKind.Absolute, out var url))
            {
                continue;
            }

            var register = RegisterRegex().Match(url.Query).Value;
            if (_open.GetValueOrDefault(url.Host) != register)
            {
                await web.GetAsync(new Uri(url, $"registri.php?{register}"), cancellationToken);
                _open[url.Host] = register;
            }

            var page = await web.GetAsync(url, cancellationToken);
            if (page.Ok)
            {
                item.Documents.AddRange(Documents(page.Html!, url));
            }
        }
    }

    internal static IEnumerable<DiscoveredDocument> Documents(string html, Uri url) =>
        Links(ScriptRegex().Replace(html, " "), url).Where(l => FileRegex().IsMatch(l.Url.AbsolutePath)).Select(Document);

    /// <summary>The acts of a register, or the grants of the "albo dei beneficiari" (years only).</summary>
    internal static List<Publication> Register(string html, Uri url, string name)
    {
        var items = new List<Publication>();
        var grants = GrantsRegex().IsMatch(url.AbsoluteUri);
        var accounts = url.Query.Contains("consuntivo", StringComparison.OrdinalIgnoreCase);
        foreach (Match row in RowRegex().Matches(ScriptRegex().Replace(html, " ")))
        {
            var cells = CellRegex().Matches(row.Value).Select(c => c.Groups[1].Value).ToList();
            var texts = cells.Select(Text).ToList();
            var dates = texts.Select(Date).OfType<DateOnly>().ToList();
            var year = texts.Where(t => YearOnlyRegex().IsMatch(t)).Select(t => int.Parse(t, CultureInfo.InvariantCulture)).FirstOrDefault();
            if (grants)
            {
                year = year > 0 ? year : dates.Count > 0 ? dates[0].Year : 0;
                if (year > 0)
                {
                    var grant = new Publication { Title = $"Atti di concessione {year}" };
                    grant.Documents.Add(new DiscoveredDocument(url.AbsoluteUri, "Atti di concessione", "HTML"));
                    items.Add(grant);
                }

                continue;
            }

            if (LinkRegex().Match(row.Value) is not { Success: true } link || !link.Groups["href"].Value.Contains("dett_registri.php", StringComparison.OrdinalIgnoreCase)
                || year == 0 || !Uri.TryCreate(url, WebUtility.HtmlDecode(link.Groups["href"].Value).Trim(), out var act))
            {
                continue;
            }

            var description = texts.Skip(texts.FindIndex(t => YearOnlyRegex().IsMatch(t)) + 1).FirstOrDefault(t => t.Length > 0) ?? name;
            items.Add(new Publication
            {
                Title = Title(description, name, year, accounts),
                PublishedOn = dates.Count > 0 ? dates[^1] : null,
                DocumentsKey = act.AbsoluteUri,
            });
        }

        return items;
    }

    /// <summary>
    /// "2026 - Conto annuale 2025" is of 2025: the leading year is the register's, dropped when the title has its own. A title
    /// without any takes it; for the accounts, approved the year after, the year before.
    /// </summary>
    internal static string Title(string description, string register, int year, bool accounts)
    {
        var rest = LeadingYearRegex().Replace(description, string.Empty);
        var title = YearRegex().IsMatch(rest) ? rest : description;
        if (title.Length < ShortTitle)
        {
            title = $"{title} · {register}";
        }

        return YearRegex().IsMatch(title) ? title : $"{title} · {(accounts ? year - 1 : year)}";
    }

    /// <summary>The quarters listed under each year, one publication each: the page has them all in its table.</summary>
    internal static List<Publication> Payments(string html, Uri section)
    {
        var items = new List<Publication>();
        var year = 0;
        foreach (Match m in QuarterRegex().Matches(Text(Content(html) ?? string.Empty)))
        {
            if (m.Groups["year"].Success)
            {
                year = int.Parse(m.Groups["year"].Value, CultureInfo.InvariantCulture);
                continue;
            }

            if (year > 0)
            {
                var item = new Publication { Title = $"Dati sui pagamenti {m.Groups["quarter"].Value}° trimestre {year}" };
                item.Documents.Add(new DiscoveredDocument(section.AbsoluteUri, "Dati sui pagamenti", "HTML"));
                items.Add(item);
            }
        }

        return items;
    }

    /// <summary>What follows the title of the page (before it: the breadcrumb, whose links are not the section's).</summary>
    private static string? Content(string html)
    {
        var start = html.IndexOf("TITOLO PAGINA", StringComparison.Ordinal);
        if (start < 0)
        {
            start = html.IndexOf("id=\"testo_pagina\"", StringComparison.Ordinal);
        }

        return start < 0 ? null : ScriptRegex().Replace(html[(html.IndexOf('>', start) + 1)..], " ");
    }

    private sealed record Link(string Text, Uri Url, string? Type);

    private static List<Link> Links(string html, Uri baseUrl)
    {
        var links = new List<Link>();
        foreach (Match a in LinkRegex().Matches(html))
        {
            var href = WebUtility.HtmlDecode(a.Groups["href"].Value).Trim();
            if (href.StartsWith('#') || !Uri.TryCreate(baseUrl, href, out var url) || url.Scheme is not ("http" or "https"))
            {
                continue;
            }

            var text = Text(a.Groups["text"].Value);
            links.Add(new Link(text.Length > 0 ? text : "documento", url, TypeRegex().Match(a.Value) is { Success: true } t ? t.Groups[1].Value : null));
        }

        return links;
    }

    private static DiscoveredDocument Document(Link link) =>
        new(link.Url.AbsoluteUri, link.Text, (link.Type is { Length: > 1 } type ? TitleParser.Format("file" + type) : null) ?? TitleParser.Format(link.Text));

    private static DateOnly? Date(string text) =>
        DateOnly.TryParseExact(text, ["dd/MM/yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static string Text(string html) =>
        WhitespaceRegex().Replace(WebUtility.HtmlDecode(TagRegex().Replace(html, " ")), " ").Trim();

    [GeneratedRegex(@"<script\b.*?</script>|<style\b.*?</style>|<!--.*?-->", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ScriptRegex();

    [GeneratedRegex(@"<a\b[^>]*?\bhref=(?<q>[""'])(?<href>.*?)\k<q>[^>]*>(?<text>.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"^<a\b[^>]*?\btype=[""'](\.\w+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex TypeRegex();

    [GeneratedRegex(@"/(?:portal/doc|(?:portal|pratiche)/getDoc)\.php$", RegexOptions.IgnoreCase)]
    private static partial Regex FileRegex();

    [GeneratedRegex(@"/openweb/(?:pratiche/registri|benefici/benefici|benefici/index|trasparenza/flussiPresenti)\.php$", RegexOptions.IgnoreCase)]
    private static partial Regex ReadablePageRegex();

    [GeneratedRegex(@"\bsezione=\w+")]
    private static partial Regex RegisterRegex();

    [GeneratedRegex(@"/benefici/|[?&]sezione=benefici\b", RegexOptions.IgnoreCase)]
    private static partial Regex GrantsRegex();

    [GeneratedRegex(@"\[page\]=2\b|%5Bpage%5D=2\b", RegexOptions.IgnoreCase)]
    private static partial Regex NextPageRegex();

    [GeneratedRegex(@"<tr\b[^>]*>(?:(?!<tr\b).)*?</tr>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex RowRegex();

    [GeneratedRegex(@"<td\b[^>]*>(.*?)</td>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex CellRegex();

    [GeneratedRegex(@"^20\d{2}$")]
    private static partial Regex YearOnlyRegex();

    [GeneratedRegex(@"(?<!\d)20\d{2}(?!\d)")]
    private static partial Regex YearRegex();

    [GeneratedRegex(@"^20\d{2}\s*[-–]\s*")]
    private static partial Regex LeadingYearRegex();

    [GeneratedRegex(@"(?<year>(?<!\d)20\d{2}(?!\d))|\bTrimestre\s+(?<quarter>[1-4])\b", RegexOptions.IgnoreCase)]
    private static partial Regex QuarterRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
