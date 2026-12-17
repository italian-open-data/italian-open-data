using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// "Amministrazione trasparente" built as a tree of WordPress pages on the municipality's own site, as the AGID
/// municipal theme (Design Comuni Italia) does: <c>/amministrazione-trasparente/bilanci/bilancio-preventivo-e-consuntivo/
/// bilancio-preventivo/bilancio-preventivo-anni-2025-2027/</c>, each file uploaded to the page that shows it.
/// <list type="bullet">
/// <item>Sections are found by their Allegato 1 names, as on every platform.</item>
/// <item>Below a section, the adapter reads WordPress's public REST API instead of opening every page: one request per
/// level of the tree (<c>wp-json/wp/v2/pages?parent=…</c>) and, for the editions it keeps, one request for their files
/// (<c>wp-json/wp/v2/media?parent=…</c>). The API is the one every WordPress page announces in its own header
/// (<c>&lt;link rel="https://api.w.org/"&gt;</c>), open to anyone, and robots.txt is checked for it like for any page.</item>
/// <item>The pages at the bottom of the tree are the publications ("Bilancio preventivo – Anni 2025-2027"), with their
/// WordPress dates; files attached to a page further up are a publication of that page.</item>
/// <item>A page with no attached files may link its files in its text: those links are read instead.</item>
/// </list>
/// </summary>
public sealed partial class WordPressPagesAdapter : ITransparencyAdapter
{
    public string PlatformId => "wordpress-agid";

    /// <summary>Levels of pages read below a section (section → year → part).</summary>
    public const int MaxDepth = 3;

    /// <summary>Pages read at most below a section.</summary>
    public const int MaxPages = 400;

    /// <summary>Pages of 100 results read at most for one request.</summary>
    private const int MaxResultPages = 4;

    private const int PerPage = 100;

    public Uri Root(Uri transparencyUrl) => transparencyUrl;

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        var page = PageOf(sectionUrl, html);
        if (page is null)
        {
            return new SectionListing { Url = sectionUrl, Recognised = false };
        }

        var (api, sectionId) = page.Value;
        var tree = new List<WpPage>();
        var parents = new List<int> { sectionId };
        var partial = false;
        for (var depth = 1; depth <= MaxDepth && parents.Count > 0 && !partial; depth++)
        {
            var children = new List<WpPage>();
            foreach (var batch in parents.Chunk(50))
            {
                var (json, complete) = await GetAllAsync(web, api, "pages", $"parent={Ids(batch)}", PageFields, cancellationToken);
                if (json is null)
                {
                    return Unreadable(sectionUrl, depth);
                }

                children.AddRange(json.SelectMany(ParsePages));
                partial |= !complete;
            }

            children = children.Where(c => c.Id != sectionId && tree.All(t => t.Id != c.Id)).ToList();
            if (tree.Count + children.Count > MaxPages)
            {
                children = children.Take(MaxPages - tree.Count).ToList();
                partial = true;
            }

            tree.AddRange(children);
            parents = children.Select(c => c.Id).ToList();
        }

        // Files may also be attached to the pages that have pages below them, the section included.
        var branches = tree.Select(p => p.Parent).Append(sectionId).Distinct().Where(id => id == sectionId || tree.Any(t => t.Id == id)).ToList();
        var direct = new List<WpMedia>();
        foreach (var batch in branches.Chunk(50))
        {
            var (json, complete) = await GetAllAsync(web, api, "media", $"parent={Ids(batch)}", MediaFields, cancellationToken);
            if (json is null)
            {
                return Unreadable(sectionUrl, 0);
            }

            direct.AddRange(json.SelectMany(ParseMedia));
            partial |= !complete;
        }

        // No pages below: the section's text may link its files, or pages elsewhere in the tree ("Anno 2026",
        // "Anno 2025"… kept beside the section rather than below it). One request for the text, one for those pages.
        if (tree.Count == 0)
        {
            var own = await web.GetAsync(new Uri(api, $"wp/v2/pages/{sectionId}?_fields=content"), cancellationToken);
            if (!own.Ok)
            {
                return Unreadable(sectionUrl, 1);
            }

            var content = ContentOf(own.Html!);
            direct.AddRange(FileLinks(content, sectionUrl).Where(d => direct.All(m => m.Document.Url != d.Url)).Select(d => new WpMedia(sectionId, d, null)));
            var linked = PageLinks(content, sectionUrl).Take(PerPage).ToList();
            if (linked.Count > 0)
            {
                var slugs = string.Join(',', linked.Select(u => u.Segments[^1].TrimEnd('/')).Distinct(StringComparer.Ordinal));
                var (json, _) = await GetAllAsync(web, api, "pages", $"slug={slugs}", PageFields, cancellationToken);
                var paths = linked.Select(u => u.AbsolutePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
                tree.AddRange((json ?? []).SelectMany(ParsePages)
                    .Where(p => p.Id != sectionId && p.Link is not null && Uri.TryCreate(p.Link, UriKind.Absolute, out var link) && paths.Contains(link.AbsolutePath))
                    .DistinctBy(p => p.Id)
                    .Select(p => p with { Parent = sectionId }));
            }
        }

        var listing = Build(sectionUrl, sectionId, tree, direct, Title(html), api);
        return partial
            ? new SectionListing { Url = sectionUrl, Recognised = true, Items = listing.Items, Note = $"the section is larger than the adapter reads ({MaxPages} pages, {MaxDepth} levels): only part of it was read" }
            : listing;
    }

    public async Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken)
    {
        var byPage = items
            .Where(i => i.DocumentsKey is not null && i.Documents.Count == 0)
            .GroupBy(i => int.Parse(i.DocumentsKey!.Split('|')[1], CultureInfo.InvariantCulture))
            .ToDictionary(g => g.Key, g => g.ToList());
        if (byPage.Count == 0)
        {
            return;
        }

        var api = new Uri(items.First(i => i.DocumentsKey is not null).DocumentsKey!.Split('|')[0]);
        foreach (var batch in byPage.Keys.Chunk(50))
        {
            var (json, _) = await GetAllAsync(web, api, "media", $"parent={Ids(batch)}", MediaFields, cancellationToken);
            foreach (var media in (json ?? []).SelectMany(ParseMedia))
            {
                if (byPage.TryGetValue(media.Post, out var owners))
                {
                    owners.ForEach(o => o.Documents.Add(media.Document));
                }
            }
        }

        // No attached files: the page may link them in its text (uploaded to another page, or elsewhere on the site).
        foreach (var (id, owners) in byPage.Where(p => p.Value.All(o => o.Documents.Count == 0)))
        {
            var page = await web.GetAsync(new Uri(api, $"wp/v2/pages/{id}?_fields=content"), cancellationToken);
            if (!page.Ok)
            {
                continue;
            }

            var documents = FileLinks(ContentOf(page.Html!), listing.Url).ToList();
            owners.ForEach(o => o.Documents.AddRange(documents));
        }
    }

    private const string PageFields = "id,parent,date,modified,title,link";

    private const string MediaFields = "id,post,date,title,source_url,mime_type";

    /// <summary>A WordPress page as the REST API lists it.</summary>
    internal sealed record WpPage(int Id, int Parent, string Title, DateOnly? Date, DateOnly? Modified, string? Link = null);

    /// <summary>A WordPress file (attachment) as the REST API lists it.</summary>
    internal sealed record WpMedia(int Post, DiscoveredDocument Document, DateOnly? Date);

    /// <summary>The REST API root and the id of the page, from the page's own HTML; null if it is not a WordPress page.</summary>
    internal static (Uri Api, int Id)? PageOf(Uri pageUrl, string html)
    {
        var id = PageLinkRegex().Match(html) is { Success: true } link ? link.Groups[1].Value
            : PageIdRegex().Match(html) is { Success: true } body ? body.Groups[1].Value
            : null;
        if (id is null)
        {
            return null;
        }

        var announced = ApiRegex().Match(html);
        var api = announced.Success && Uri.TryCreate(pageUrl, WebUtility.HtmlDecode(announced.Groups[1].Value), out var a) && a.Host == pageUrl.Host
            ? a
            : new Uri(pageUrl, "/wp-json/");
        if (!api.AbsolutePath.EndsWith('/'))
        {
            api = new Uri(api.AbsoluteUri + "/"); // "?rest_route=" sites are not supported: their links would not end so
        }

        return (api, int.Parse(id, CultureInfo.InvariantCulture));
    }

    /// <summary>The publications of a section from its tree of pages: the pages at the bottom, and the files attached higher up.</summary>
    internal static SectionListing Build(Uri sectionUrl, int sectionId, IReadOnlyList<WpPage> tree, IReadOnlyList<WpMedia> direct, string? sectionTitle, Uri? api = null)
    {
        api ??= new Uri(sectionUrl, "/wp-json/");
        var byId = tree.ToDictionary(p => p.Id);
        var parents = tree.Select(p => p.Parent).ToHashSet();
        string Path(int id)
        {
            var titles = new List<string>();
            for (var current = id; byId.TryGetValue(current, out var page); current = page.Parent)
            {
                titles.Insert(0, page.Title);
            }

            // "Bilancio preventivo" › "Bilancio preventivo – Anni 2025-2027": the lower title already says it.
            var kept = titles.Where((t, i) => i == titles.Count - 1 || !Normalize(titles[i + 1]).Contains(Normalize(t), StringComparison.Ordinal));
            var path = string.Join(" · ", kept);
            return path.Length > 0 ? path : sectionTitle ?? string.Empty;
        }

        var items = new List<Publication>();
        foreach (var leaf in tree.Where(p => !parents.Contains(p.Id)))
        {
            items.Add(new Publication
            {
                Title = Path(leaf.Id),
                PublishedOn = leaf.Date,
                ModifiedOn = leaf.Modified,
                DocumentsKey = $"{api.AbsoluteUri}|{leaf.Id}",
            });
        }

        foreach (var group in direct.GroupBy(m => m.Post))
        {
            var title = Path(group.Key);
            if (title.Length == 0)
            {
                continue;
            }

            // Each file is its own publication: a section page often holds every year's file side by side.
            foreach (var media in group)
            {
                var item = new Publication { Title = title, Content = media.Document.Name, PublishedOn = media.Date };
                item.Documents.Add(media.Document);
                items.Add(item);
            }
        }

        return new SectionListing { Url = sectionUrl, Recognised = true, Items = items };
    }

    internal static IEnumerable<WpPage> ParsePages(string json)
    {
        using var document = Parse(json);
        if (document?.RootElement.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var page in document.RootElement.EnumerateArray())
        {
            if (page.TryGetProperty("id", out var id) && id.TryGetInt32(out var pageId))
            {
                yield return new WpPage(
                    pageId,
                    page.TryGetProperty("parent", out var parent) && parent.TryGetInt32(out var p) ? p : 0,
                    Rendered(page, "title"),
                    Date(page, "date"),
                    Date(page, "modified"),
                    page.TryGetProperty("link", out var link) ? link.GetString() : null);
            }
        }
    }

    internal static IEnumerable<WpMedia> ParseMedia(string json)
    {
        using var document = Parse(json);
        if (document?.RootElement.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var media in document.RootElement.EnumerateArray())
        {
            if (!media.TryGetProperty("source_url", out var source) || source.GetString() is not { Length: > 0 } url
                || !Uri.TryCreate(url, UriKind.Absolute, out var address))
            {
                continue;
            }

            var name = Rendered(media, "title");
            yield return new WpMedia(
                media.TryGetProperty("post", out var post) && post.TryGetInt32(out var p) ? p : 0,
                new DiscoveredDocument(address.AbsoluteUri, name.Length > 0 ? name : Uri.UnescapeDataString(address.Segments[^1]), TitleParser.Format(address.AbsolutePath)),
                Date(media, "date"));
        }
    }

    /// <summary>Links to files (an address with a file extension) in a page's text.</summary>
    internal static IEnumerable<DiscoveredDocument> FileLinks(string content, Uri baseUrl)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match a in AnchorRegex().Matches(content))
        {
            if (!Uri.TryCreate(baseUrl, WebUtility.HtmlDecode(a.Groups[1].Value), out var url) || url.Scheme is not ("http" or "https"))
            {
                continue;
            }

            var format = TitleParser.Format(url.AbsolutePath);
            if (format is null || format is "HTML" or "HTM" or "PHP" or "ASPX" || !seen.Add(url.AbsoluteUri))
            {
                continue;
            }

            var text = Text(a.Groups[2].Value);
            yield return new DiscoveredDocument(url.AbsoluteUri, text.Length > 0 ? text : Uri.UnescapeDataString(url.Segments[^1]), format);
        }
    }

    /// <summary>Links to other pages of the transparency section in a page's text (not files, not the page itself).</summary>
    internal static IEnumerable<Uri> PageLinks(string content, Uri pageUrl)
    {
        var top = pageUrl.Segments.Length > 1 ? pageUrl.Segments[1] : "/";
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { pageUrl.AbsolutePath };
        foreach (Match a in AnchorRegex().Matches(content))
        {
            if (Uri.TryCreate(pageUrl, WebUtility.HtmlDecode(a.Groups[1].Value), out var url)
                && url.Scheme is "http" or "https"
                && SameSite(url.Host, pageUrl.Host)
                && url.Segments.Length > 2 && string.Equals(url.Segments[1], top, StringComparison.OrdinalIgnoreCase)
                && TitleParser.Format(url.AbsolutePath) is null or "HTML" or "HTM" or "PHP"
                && seen.Add(url.AbsolutePath))
            {
                yield return url;
            }
        }
    }

    private static bool SameSite(string a, string b) =>
        string.Equals(a.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? a[4..] : a, b.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? b[4..] : b, StringComparison.OrdinalIgnoreCase);

    private static string Ids(IEnumerable<int> ids) => string.Join(',', ids.Select(i => i.ToString(CultureInfo.InvariantCulture)));

    /// <summary>
    /// Every result of a REST list (of the children of some pages, or of pages by name), 100 at a time; null when the API does not answer with a list.
    /// <c>Complete</c> is false when there were more results than the adapter reads.
    /// </summary>
    private static async Task<(List<string>? Json, bool Complete)> GetAllAsync(PoliteFetcher web, Uri api, string kind, string filter, string fields, CancellationToken cancellationToken)
    {
        var results = new List<string>();
        for (var page = 1; page <= MaxResultPages; page++)
        {
            var url = new Uri(api, $"wp/v2/{kind}?{filter}&per_page={PerPage}&page={page}&orderby=id&order=desc&_fields={fields}");
            var answer = await web.GetAsync(url, cancellationToken);
            if (!answer.Ok)
            {
                // WordPress answers 400 for a page past the last one.
                return answer.Status == 400 && page > 1 ? (results, true) : (null, false);
            }

            var count = Count(answer.Html!);
            if (count is null)
            {
                return (null, false);
            }

            results.Add(answer.Html!);
            if (count < PerPage)
            {
                return (results, true);
            }
        }

        return (results, false);
    }

    private static SectionListing Unreadable(Uri sectionUrl, int depth) => new()
    {
        Url = sectionUrl,
        Recognised = false,
        Note = depth <= 1 ? "the WordPress API (wp-json) did not answer with the pages of the section" : "the WordPress API (wp-json) stopped answering while reading the section",
    };

    private static int? Count(string json)
    {
        using var document = Parse(json);
        return document?.RootElement.ValueKind == JsonValueKind.Array ? document.RootElement.GetArrayLength() : null;
    }

    private static string ContentOf(string json)
    {
        using var document = Parse(json);
        return document?.RootElement.ValueKind == JsonValueKind.Object ? Rendered(document.RootElement, "content") : string.Empty;
    }

    private static JsonDocument? Parse(string json)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Rendered(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.Object when value.TryGetProperty("rendered", out var rendered) => property == "content" ? rendered.GetString() ?? string.Empty : Text(rendered.GetString() ?? string.Empty),
                JsonValueKind.String => Text(value.GetString()!),
                _ => string.Empty,
            }
            : string.Empty;

    private static DateOnly? Date(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.GetString() is { Length: >= 10 } text
            && DateOnly.TryParseExact(text[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;

    private static string? Title(string html)
    {
        var h1 = H1Regex().Match(html);
        return h1.Success && Text(h1.Groups[1].Value) is { Length: > 0 } title ? title : null;
    }

    private static string Normalize(string text) => text.ToLowerInvariant();

    private static string Text(string html) =>
        WhitespaceRegex().Replace(WebUtility.HtmlDecode(TagRegex().Replace(html, " ")), " ").Trim();

    [GeneratedRegex(@"<link\b[^>]*href=""[^""]*/wp/v2/pages/(\d+)""", RegexOptions.IgnoreCase)]
    private static partial Regex PageLinkRegex();

    [GeneratedRegex(@"<body\b[^>]*class=""[^""]*\bpage-id-(\d+)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PageIdRegex();

    [GeneratedRegex(@"<link\b[^>]*rel=""https://api\.w\.org/""[^>]*href=""([^""]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex ApiRegex();

    [GeneratedRegex(@"<a\b[^>]*href=""([^""]+)""[^>]*>(.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex AnchorRegex();

    [GeneratedRegex(@"<h1\b[^>]*>(.*?)</h1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex H1Regex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
