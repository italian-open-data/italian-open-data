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
/// <item>Sections that are categories of a plugin or theme the API does not publish (WPGov's "Amministrazione
/// Trasparente") are read from their page: the posts it lists under a heading, and the files in its text.</item>
/// <item>A page with no attached files may link its files in its text: those links are read instead.</item>
/// </list>
/// </summary>
public sealed partial class WordPressPagesAdapter(string platformId = "wordpress-agid") : ITransparencyAdapter
{
    public string PlatformId => platformId;

    /// <summary>2: sections that are categories of posts, and lists of cards. 3: lists loaded with JavaScript (admin-ajax).
    /// 4: categories that the API does not publish, from the page. 5: lists that are only a menu of their categories, the page of the offices.</summary>
    public int ReaderVersion => 5;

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
            if (TermOf(sectionUrl, html) is { } term)
            {
                var byApi = await ReadTermAsync(web, sectionUrl, html, term, cancellationToken);
                return byApi.Recognised ? byApi : await ReadPostsAsync(web, sectionUrl, html, cancellationToken) ?? byApi;
            }

            if (IsCardArchive(html))
            {
                return await ReadCardsAsync(web, sectionUrl, html, cancellationToken);
            }

            if (OfficesRegex().IsMatch(html))
            {
                // The page that lists the offices, each with its own page, is the publication itself.
                var offices = new Publication { Title = "Articolazione degli uffici" };
                offices.Documents.Add(new DiscoveredDocument(sectionUrl.AbsoluteUri, offices.Title, "HTML"));
                return new SectionListing { Url = sectionUrl, Recognised = true, Items = [offices] };
            }

            return await ReadMenuOfListsAsync(web, sectionUrl, html, cancellationToken)
                ?? new SectionListing { Url = sectionUrl, Recognised = false, Note = "not a WordPress page, a category of posts or a list of cards" };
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
        // A card's publication: its files are linked in its own page.
        foreach (var item in items.Where(i => i.Documents.Count == 0 && i.DocumentsKey?.StartsWith(CardKey, StringComparison.Ordinal) == true))
        {
            var url = new Uri(item.DocumentsKey![CardKey.Length..]);
            var page = await web.GetAsync(url, cancellationToken);
            if (page.Ok)
            {
                item.Documents.AddRange(FileLinks(MainOf(page.Html!), page.FinalUrl ?? url));
            }
        }

        items = items.Where(i => i.DocumentsKey?.StartsWith(CardKey, StringComparison.Ordinal) != true).ToList();
        var byPage = items
            .Where(i => i.DocumentsKey is not null && i.Documents.Count == 0)
            .GroupBy(i => int.Parse(i.DocumentsKey!.Split('|')[1], CultureInfo.InvariantCulture))
            .ToDictionary(g => g.Key, g => g.ToList());
        if (byPage.Count == 0)
        {
            return;
        }

        var api = new Uri(items.First(i => i.DocumentsKey is not null).DocumentsKey!.Split('|')[0]);
        var kinds = items.Where(i => i.DocumentsKey is not null)
            .Select(i => i.DocumentsKey!.Split('|'))
            .GroupBy(k => int.Parse(k[1], CultureInfo.InvariantCulture))
            .ToDictionary(g => g.Key, g => g.First() is { Length: > 2 } k ? k[2] : "pages");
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
            var page = await web.GetAsync(new Uri(api, $"wp/v2/{kinds[id]}/{id}?_fields=content"), cancellationToken);
            if (!page.Ok)
            {
                continue;
            }

            var documents = FileLinks(ContentOf(page.Html!), listing.Url).ToList();
            owners.ForEach(o => o.Documents.AddRange(documents));
        }
    }

    // ---- Sections that are a category (taxonomy term) of posts ----

    /// <summary>Posts read at most in a category section.</summary>
    public const int MaxPosts = 400;

    /// <summary>
    /// The REST API root, the taxonomy and the term of a page that lists the posts of a category, as themes that keep
    /// "Amministrazione trasparente" as a custom post type do (<c>tax-ai4_amm_trasp_sezione term-200</c>,
    /// <c>tax-tipologie term-475</c>); null otherwise. The taxonomy is its REST name when the page announces it, else its slug.
    /// </summary>
    internal static (Uri Api, string Taxonomy, int Id)? TermOf(Uri pageUrl, string html)
    {
        var api = ApiOf(pageUrl, html);
        if (TermLinkRegex().Match(html) is { Success: true } link && link.Groups[1].Value is not ("pages" or "posts" or "media"))
        {
            return (api, link.Groups[1].Value, int.Parse(link.Groups[2].Value, CultureInfo.InvariantCulture));
        }

        var body = BodyClassRegex().Match(html);
        if (!body.Success)
        {
            return null;
        }

        var classes = body.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var taxonomy = classes.FirstOrDefault(c => c.StartsWith("tax-", StringComparison.Ordinal))?[4..];
        var term = classes.Select(c => TermClassRegex().Match(c)).FirstOrDefault(m => m.Success);
        return taxonomy is { Length: > 0 } && term is not null
            ? (api, taxonomy, int.Parse(term.Groups[1].Value, CultureInfo.InvariantCulture))
            : null;
    }

    private async Task<SectionListing> ReadTermAsync(PoliteFetcher web, Uri sectionUrl, string html, (Uri Api, string Taxonomy, int Id) term, CancellationToken cancellationToken)
    {
        // Theme that loads the list of a section with JavaScript, the category being outside the API.
        if (AsyncList.Of(sectionUrl, html) is not null)
        {
            return await ReadAsyncListAsync(web, sectionUrl, html, cancellationToken);
        }

        var (api, taxonomy, id) = term;
        var taxonomies = await web.GetAsync(new Uri(api, "wp/v2/taxonomies"), cancellationToken);
        var types = await web.GetAsync(new Uri(api, "wp/v2/types"), cancellationToken);
        if (!taxonomies.Ok || !types.Ok)
        {
            return new SectionListing { Url = sectionUrl, Recognised = false, Note = "the WordPress API (wp-json) did not answer with its categories" };
        }

        var found = Taxonomy(taxonomies.Html!, taxonomy);
        if (found is null)
        {
            return new SectionListing { Url = sectionUrl, Recognised = false, Note = $"the section is a category ({taxonomy}) that the WordPress API does not publish" };
        }

        var (taxonomyBase, postTypes) = found.Value;
        var bases = RestBases(types.Html!, postTypes);
        if (bases.Count == 0)
        {
            return new SectionListing { Url = sectionUrl, Recognised = false, Note = $"the posts of the category {taxonomy} are not in the WordPress API" };
        }

        // Subcategories one level down ("Bilancio preventivo", "Bilancio consuntivo") hold the posts of the section too.
        var (children, _) = await GetAllAsync(web, api, taxonomyBase, $"parent={id}", "id", cancellationToken);
        var terms = (children ?? []).SelectMany(ParseIds).Prepend(id).Distinct().Take(50).ToList();
        var items = new List<Publication>();
        var partial = false;
        foreach (var kind in bases)
        {
            var (json, complete) = await GetAllAsync(web, api, kind, $"{taxonomyBase}={Ids(terms)}", PageFields, cancellationToken);
            if (json is null)
            {
                return new SectionListing { Url = sectionUrl, Recognised = false, Note = $"the WordPress API (wp-json) did not answer with the posts of the category {taxonomy}" };
            }

            partial |= !complete;
            items.AddRange(json.SelectMany(ParsePages).DistinctBy(p => p.Id).Select(p => new Publication
            {
                Title = p.Title,
                PublishedOn = p.Date,
                ModifiedOn = p.Modified,
                DocumentsKey = $"{api.AbsoluteUri}|{p.Id}|{kind}",
            }));
        }

        return new SectionListing
        {
            Url = sectionUrl,
            Recognised = true,
            Items = items,
            Note = partial ? $"the section is larger than the adapter reads ({MaxResultPages * PerPage} posts): only part of it was read" : null,
        };
    }

    /// <summary>The REST name and the post types of a taxonomy, from <c>wp/v2/taxonomies</c>; null if it is not there.</summary>
    internal static (string RestBase, List<string> Types)? Taxonomy(string json, string name)
    {
        using var document = Parse(json);
        if (document?.RootElement.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var entry in document.RootElement.EnumerateObject())
        {
            var restBase = entry.Value.TryGetProperty("rest_base", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString()! : entry.Name;
            if (entry.Name == name || restBase == name)
            {
                var types = entry.Value.TryGetProperty("types", out var t) && t.ValueKind == JsonValueKind.Array
                    ? t.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList()
                    : [];
                return (restBase, types);
            }
        }

        return null;
    }

    /// <summary>The REST names of the given post types, from <c>wp/v2/types</c>.</summary>
    internal static List<string> RestBases(string json, IReadOnlyCollection<string> postTypes)
    {
        using var document = Parse(json);
        if (document?.RootElement.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        return document.RootElement.EnumerateObject()
            .Where(e => postTypes.Contains(e.Name) && e.Name != "attachment")
            .Select(e => e.Value.TryGetProperty("rest_base", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString()! : e.Name)
            .Where(b => b.Length > 0 && !b.Contains('/', StringComparison.Ordinal))
            .ToList();
    }

    private static IEnumerable<int> ParseIds(string json)
    {
        using var document = Parse(json);
        if (document?.RootElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return document.RootElement.EnumerateArray()
            .Select(e => e.TryGetProperty("id", out var id) && id.TryGetInt32(out var value) ? value : 0)
            .Where(v => v > 0)
            .ToList();
    }

    // ---- Sections whose list is loaded with JavaScript (theme "design-comuni-wordpress-theme", "trasparenza-risultati-paginati") ----

    /// <summary>Subsections read at most below a section whose own list is empty.</summary>
    public const int MaxSubsections = 12;

    /// <summary>Publications asked for per list, newest first (the most the page offers).</summary>
    public const int AsyncListSize = 30;

    /// <summary>
    /// The placeholder a section page fills with JavaScript: the list is asked from <c>admin-ajax.php</c>
    /// (<c>action=dci_load_template_part</c>, the section's taxonomy and term), as the page's own script does.
    /// </summary>
    internal sealed record AsyncList(Uri AjaxUrl, string TemplateKey, string PageId, string TermId, string Taxonomy)
    {
        public static AsyncList? Of(Uri pageUrl, string html)
        {
            var tag = AsyncListRegex().Match(html);
            if (!tag.Success)
            {
                return null;
            }

            string Attr(string name) => Regex.Match(tag.Value, $@"\b{name}=""([^""]*)""") is { Success: true } m ? WebUtility.HtmlDecode(m.Groups[1].Value) : string.Empty;
            var ajax = AjaxUrlRegex().Match(html) is { Success: true } a && Uri.TryCreate(pageUrl, a.Groups[1].Value.Replace("\\/", "/", StringComparison.Ordinal), out var u) && u.Host == pageUrl.Host
                ? u
                : new Uri(pageUrl, "/wp-admin/admin-ajax.php");
            return new AsyncList(ajax, Attr("data-template-key"), Attr("data-page-id"), Attr("data-term-id"), Attr("data-taxonomy"));
        }

        public IEnumerable<KeyValuePair<string, string>> Fields(Uri pageUrl) =>
        [
            new("action", "dci_load_template_part"),
            new("current_url", pageUrl.AbsoluteUri),
            new("page_id", PageId),
            new("query_string", $"max_posts={AsyncListSize}"),
            new("taxonomy", Taxonomy),
            new("template_key", TemplateKey),
            new("term_id", TermId),
        ];
    }

    private async Task<SectionListing> ReadAsyncListAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        var notes = new List<string>();
        var (items, ok) = await AsyncItemsAsync(web, sectionUrl, html, notes, cancellationToken);
        if (!ok)
        {
            return new SectionListing { Url = sectionUrl, Recognised = false, Note = string.Join("; ", notes) };
        }

        // A section above others lists nothing itself: its subsections do.
        var subsections = Subcategories(sectionUrl, html).ToList();
        if (items.Count == 0)
        {
            foreach (var (url, name) in subsections.Take(MaxSubsections))
            {
                var page = await web.GetAsync(url, cancellationToken);
                if (!page.Ok)
                {
                    notes.Add($"subsection {name}: {page.Problem}");
                    continue;
                }

                var (more, _) = await AsyncItemsAsync(web, page.FinalUrl ?? url, page.Html!, notes, cancellationToken);
                items.AddRange(more);
            }

            if (subsections.Count > MaxSubsections)
            {
                notes.Add($"only {MaxSubsections} of {subsections.Count} subsections read");
            }
        }

        return new SectionListing { Url = sectionUrl, Recognised = true, Items = items, Note = notes.Count > 0 ? string.Join("; ", notes) : null };
    }

    /// <summary>The publications of one section page whose list is loaded with JavaScript; false when the list did not come.</summary>
    private static async Task<(List<Publication> Items, bool Ok)> AsyncItemsAsync(PoliteFetcher web, Uri pageUrl, string html, List<string> notes, CancellationToken cancellationToken)
    {
        var list = AsyncList.Of(pageUrl, html);
        if (list is null)
        {
            notes.Add($"{pageUrl.AbsolutePath}: no list to load");
            return ([], false);
        }

        var answer = await web.PostFormAsync(list.AjaxUrl, list.Fields(pageUrl), cancellationToken);
        var content = answer.Ok ? AsyncHtml(answer.Html!) : null;
        if (content is null)
        {
            notes.Add($"{pageUrl.AbsolutePath}: the list did not load ({answer.Problem ?? "not the expected answer"})");
            return ([], false);
        }

        var items = AsyncCards(pageUrl, content).ToList();
        if (FoundRegex().Match(html) is { Success: true } found && int.Parse(found.Groups[1].Value, CultureInfo.InvariantCulture) > items.Count)
        {
            notes.Add($"{pageUrl.AbsolutePath}: the newest {items.Count} of {found.Groups[1].Value} publications read");
        }

        return (items, true);
    }

    /// <summary>The HTML of an admin-ajax answer (<c>{"success":true,"data":{"html":"…"}}</c>); null otherwise.</summary>
    internal static string? AsyncHtml(string json)
    {
        using var document = Parse(json);
        return document?.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("success", out var success) && success.ValueKind == JsonValueKind.True
            && document.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("html", out var html) && html.ValueKind == JsonValueKind.String
            ? html.GetString()
            : null;
    }

    /// <summary>The publications of a loaded list: date ("Pubblicato il" &lt;time&gt;), title, and the files linked in each card.</summary>
    internal static IEnumerable<Publication> AsyncCards(Uri pageUrl, string html)
    {
        foreach (var card in html.Split("cmp-card-latest-messages", StringSplitOptions.None).Skip(1))
        {
            var title = AsyncTitleRegex().Match(card);
            if (!title.Success || Text(title.Groups[1].Value) is not { Length: > 0 } name)
            {
                continue;
            }

            var date = TimeRegex().Match(card);
            var item = new Publication
            {
                Title = name,
                PublishedOn = date.Success && DateOnly.TryParseExact(date.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null,
            };
            var resources = card.IndexOf("dci-at-card-resources", StringComparison.Ordinal);
            if (resources >= 0)
            {
                item.Documents.AddRange(FileLinks(card[resources..], pageUrl));
            }

            yield return item;
        }
    }

    /// <summary>The subsections a section page lists (<c>class="dci-at-subcategory"</c>).</summary>
    internal static IEnumerable<(Uri Url, string Name)> Subcategories(Uri pageUrl, string html)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal) { pageUrl.AbsoluteUri };
        foreach (Match a in SubcategoryRegex().Matches(html))
        {
            if (Uri.TryCreate(pageUrl, WebUtility.HtmlDecode(a.Groups[1].Value), out var url) && url.Host == pageUrl.Host && seen.Add(url.AbsoluteUri))
            {
                yield return (url, Text(a.Groups[2].Value));
            }
        }
    }

    // ---- Sections that are a list of cards (Design Comuni themes whose sections are not in the API) ----

    /// <summary>Pages of cards read at most per section.</summary>
    public const int MaxCardPages = 10;

    private const string CardKey = "card|";

    /// <summary>
    /// A category read from its own page: null when the page lists neither posts nor files, so the reason why the API
    /// could not be used is kept.
    /// </summary>
    private async Task<SectionListing?> ReadPostsAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        var items = Posts(sectionUrl, html);
        foreach (var url in CardPages(sectionUrl, html).Take(MaxCardPages - 1))
        {
            if (await web.GetAsync(url, cancellationToken) is not { Ok: true } page)
            {
                break;
            }

            items.AddRange(Posts(url, page.Html!));
        }

        // A post named like its section ("…/trasparenza/bilanci/" → "…/amm_trasp/bilanci/") is the index of its publications.
        var name = sectionUrl.Segments[^1].Trim('/');
        var indexes = items.Where(i => i.DocumentsKey is { } key && new Uri(key[CardKey.Length..]).Segments[^1].Trim('/') == name).ToList();
        foreach (var index in indexes)
        {
            var below = await ReadTreeAsync(web, new Uri(index.DocumentsKey![CardKey.Length..]), cancellationToken);
            if (below.Count > 0)
            {
                items.Remove(index);
                items.AddRange(below);
            }
        }

        return items.Count == 0
            ? null
            : new SectionListing { Url = sectionUrl, Recognised = true, Items = items.DistinctBy(i => i.DocumentsKey ?? i.Documents[0].Url).ToList() };
    }

    /// <summary>Pages opened at most below a post that is an index.</summary>
    public const int MaxTreePages = 10;

    /// <summary>
    /// The publications below a post that is an index: its files, and the posts of the same kind it links. A post named
    /// only by its year ("Anno 2026") is an index too, and lends its year to what it holds; the latest are opened first.
    /// </summary>
    private static async Task<List<Publication>> ReadTreeAsync(PoliteFetcher web, Uri index, CancellationToken cancellationToken)
    {
        var items = new List<Publication>();
        var seen = new HashSet<string>(StringComparer.Ordinal) { index.AbsoluteUri };
        var queue = new Queue<(Uri Url, string? Year)>([(index, null)]);
        for (var read = 0; read < MaxTreePages && queue.TryDequeue(out var next); read++)
        {
            if (await web.GetAsync(next.Url, cancellationToken) is not { Ok: true } page)
            {
                continue;
            }

            string Dated(string title) => next.Year is null || Markup.Year(title) > 0 ? title : $"{title} · {next.Year}";
            var main = Markup.Clean(MainOf(page.Html!));
            foreach (var file in FileLinks(main, next.Url))
            {
                var item = new Publication { Title = Dated(file.Name) };
                item.Documents.Add(file);
                items.Add(item);
            }

            foreach (var link in Markup.LatestFirst(Markup.Links(main, next.Url).Where(l => l.Url.Host == index.Host && l.Text.Length > 0
                && l.Url.Segments.Length > 2 && l.Url.Segments[1] == index.Segments[1] && TitleParser.Format(l.Url.AbsolutePath) is null)))
            {
                if (!seen.Add(link.Url.AbsoluteUri))
                {
                    continue;
                }

                if (OnlyYearRegex().IsMatch(link.Text))
                {
                    queue.Enqueue((link.Url, link.Text));
                }
                else
                {
                    items.Add(new Publication { Title = Dated(link.Text), DocumentsKey = CardKey + link.Url.AbsoluteUri });
                }
            }
        }

        return items;
    }

    /// <summary>
    /// The posts a category's page lists (a link in a heading, a heading in a link, an item of the theme's list) and the files its text links.
    /// Links to the other categories, which live in the same folder as this one, are not posts.
    /// </summary>
    internal static List<Publication> Posts(Uri pageUrl, string html)
    {
        var main = Markup.Between(Markup.Clean(MainOf(html)), "</header>", "<footer") is { Length: > 0 } body ? body : MainOf(html);
        var folder = PageNumberRegex().Replace(pageUrl.AbsolutePath, "/").TrimEnd('/');
        folder = folder[..(folder.LastIndexOf('/') + 1)];
        var items = new List<Publication>();
        foreach (Match m in HeadingLinkRegex().Matches(main))
        {
            var title = Text(m.Groups["title"].Value);
            if (title.Length > 0 && !title.StartsWith("Riferimenti (", StringComparison.Ordinal) // the laws a section comes from
                && Uri.TryCreate(pageUrl, WebUtility.HtmlDecode(m.Groups["href"].Value), out var url) && url.Host == pageUrl.Host
                && url.AbsolutePath.Length > 1 && !url.AbsolutePath.StartsWith(folder, StringComparison.Ordinal) && !IsUpload(url))
            {
                items.Add(new Publication { Title = title, DocumentsKey = CardKey + url.AbsoluteUri });
            }
        }

        foreach (var file in FileLinks(main, pageUrl))
        {
            var item = new Publication { Title = file.Name };
            item.Documents.Add(file);
            items.Add(item);
        }

        return items;
    }

    private static bool IsUpload(Uri url) => url.AbsolutePath.Contains("/wp-content/uploads/", StringComparison.Ordinal);

    private static bool IsCardArchive(string html) =>
        BodyClassRegex().Match(html) is { Success: true } body && body.Groups[1].Value.Contains("archive", StringComparison.Ordinal)
        && html.Contains("card-title", StringComparison.Ordinal);

    /// <summary>Categories of a list read at most.</summary>
    public const int MaxLists = 12;

    /// <summary>
    /// A theme of the Marche keeps the sections as lists of cards by category (<c>/atti-generali-cms/?atti=Regolamenti&amp;a=disposizioni-generali</c>).
    /// Without a category the page only says to choose one from the menu; so does a category with nothing in it. Null for any other page.
    /// </summary>
    private async Task<SectionListing?> ReadMenuOfListsAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        var content = Markup.Between(Markup.Clean(html), "it-page-sections-container", "data-element=\"feedback\"");
        if (BodyClassRegex().Match(html) is not { Success: true } body || !CmsListRegex().IsMatch(body.Groups[1].Value) || content.Length == 0 || CmsContentRegex().IsMatch(content))
        {
            return null;
        }

        // The menu shows the lists beside this one: they are its own only when none is a section by itself.
        var menu = Markup.Links(Markup.Clean(html), sectionUrl)
            .Where(l => l.Url.Host == sectionUrl.Host && l.Url.AbsolutePath == sectionUrl.AbsolutePath && l.Url.Query != sectionUrl.Query && l.Url.Query.Contains('=', StringComparison.Ordinal))
            .DistinctBy(l => l.Url.AbsoluteUri).ToList();
        var whole = !sectionUrl.Query.Contains('&', StringComparison.Ordinal);
        var items = new List<Publication>();
        if (whole || menu.All(l => !SectionNames.IsOfTheLaw(SectionNames.Normalize(l.Text))))
        {
            foreach (var link in menu.Take(MaxLists))
            {
                if (await web.GetAsync(link.Url, cancellationToken) is { Ok: true } page && IsCardArchive(page.Html!))
                {
                    items.AddRange((await ReadCardsAsync(web, link.Url, page.Html!, cancellationToken)).Items);
                }
            }
        }

        return new SectionListing { Url = sectionUrl, Recognised = true, Items = items.DistinctBy(i => i.DocumentsKey).ToList() };
    }

    [GeneratedRegex(@"<body\b[^>]*\bpost-type-archive-org-uffici\b.*?href=""[^""]*/org-uffici/[^/?""#]+/", RegexOptions.Singleline)]
    private static partial Regex OfficesRegex();

    [GeneratedRegex(@"\bpost-type-archive-[\w-]+-cms\b")]
    private static partial Regex CmsListRegex();

    [GeneratedRegex(@"<(?:a|table)\b", RegexOptions.IgnoreCase)]
    private static partial Regex CmsContentRegex();

    private async Task<SectionListing> ReadCardsAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        var items = Cards(sectionUrl, html).ToList();
        var pages = CardPages(sectionUrl, html).ToList();
        foreach (var url in pages.Take(MaxCardPages - 1))
        {
            var page = await web.GetAsync(url, cancellationToken);
            if (!page.Ok)
            {
                break;
            }

            items.AddRange(Cards(page.FinalUrl ?? url, page.Html!).Where(c => items.All(i => i.DocumentsKey != c.DocumentsKey)));
        }

        return new SectionListing
        {
            Url = sectionUrl,
            Recognised = true,
            Items = items,
            Note = pages.Count >= MaxCardPages ? $"the section has more pages of cards than the adapter reads ({MaxCardPages}): only the most recent were read" : null,
        };
    }

    /// <summary>The publications of one page of cards: "15 GEN 2026" above a linked title; their files are on the linked page.</summary>
    internal static IEnumerable<Publication> Cards(Uri pageUrl, string html)
    {
        var main = MainOf(html);
        var bodies = main.Split("card-body", StringSplitOptions.None).Skip(1);
        foreach (var body in bodies)
        {
            var title = CardTitleRegex().Match(body);
            if (!title.Success || !Uri.TryCreate(pageUrl, WebUtility.HtmlDecode(title.Groups[1].Value), out var url) || url.Scheme is not ("http" or "https"))
            {
                continue;
            }

            var name = Text(title.Groups[2].Value);
            if (name.Length == 0)
            {
                continue;
            }

            var date = CardDateRegex().Match(body);
            yield return new Publication
            {
                Title = name,
                PublishedOn = date.Success ? ItalianDate(Text(date.Groups[1].Value)) : null,
                DocumentsKey = CardKey + url.AbsoluteUri,
            };
        }
    }

    /// <summary>The other pages of a list of cards (<c>…/page/2/?…</c>), in order.</summary>
    internal static IEnumerable<Uri> CardPages(Uri pageUrl, string html)
    {
        var numbers = new SortedDictionary<int, Uri>();
        foreach (Match a in AnchorRegex().Matches(MainOf(html)))
        {
            var href = WebUtility.HtmlDecode(a.Groups[1].Value);
            var page = PageNumberRegex().Match(href);
            if (page.Success && Uri.TryCreate(pageUrl, href.Split('#')[0], out var url) && url.Host == pageUrl.Host)
            {
                var number = int.Parse(page.Groups[1].Value, CultureInfo.InvariantCulture);
                numbers.TryAdd(number, url);
            }
        }

        if (numbers.Count == 0)
        {
            return [];
        }

        // Pagers show a few numbers and the last one ("1 2 3 … 9"): fill the gaps from the address of one of them.
        var (lastNumber, template) = numbers.Last();
        return Enumerable.Range(2, Math.Max(0, lastNumber - 1))
            .Select(n => numbers.TryGetValue(n, out var known) ? known : new Uri(PageNumberRegex().Replace(template.AbsoluteUri, $"/page/{n}/", 1)));
    }

    /// <summary>"15 GEN 2026", "3 set 2025" → the date; null if it is not one.</summary>
    internal static DateOnly? ItalianDate(string text)
    {
        var m = ItalianDateRegex().Match(text);
        if (!m.Success)
        {
            return null;
        }

        var month = Array.IndexOf(Months, m.Groups[2].Value[..3].ToLowerInvariant()) + 1;
        var day = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        var year = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        return month > 0 && day <= DateTime.DaysInMonth(year, month) ? new DateOnly(year, month, day) : null;
    }

    private static readonly string[] Months = ["gen", "feb", "mar", "apr", "mag", "giu", "lug", "ago", "set", "ott", "nov", "dic"];

    /// <summary>The page's main content (between &lt;main&gt; and &lt;/main&gt;), or the whole page when it has none.</summary>
    private static string MainOf(string html)
    {
        var start = html.IndexOf("<main", StringComparison.OrdinalIgnoreCase);
        var end = start < 0 ? -1 : html.IndexOf("</main>", start, StringComparison.OrdinalIgnoreCase);
        return start >= 0 && end > start ? html[start..end] : html;
    }

    private static Uri ApiOf(Uri pageUrl, string html)
    {
        var announced = ApiRegex().Match(html);
        var api = announced.Success && Uri.TryCreate(pageUrl, WebUtility.HtmlDecode(announced.Groups[1].Value), out var a) && a.Host == pageUrl.Host
            ? a
            : new Uri(pageUrl, "/wp-json/");
        return api.AbsolutePath.EndsWith('/') ? api : new Uri(api.AbsoluteUri + "/");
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

        // "?rest_route=" sites are not supported: their links would not end with a slash.
        return (ApiOf(pageUrl, html), int.Parse(id, CultureInfo.InvariantCulture));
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

    [GeneratedRegex(@"<link\b[^>]*href=""[^""]*/wp/v2/([a-z0-9_-]+)/(\d+)""", RegexOptions.IgnoreCase)]
    private static partial Regex TermLinkRegex();

    [GeneratedRegex(@"<body\b[^>]*class=""([^""]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex BodyClassRegex();

    [GeneratedRegex(@"^term-(\d+)$")]
    private static partial Regex TermClassRegex();

    [GeneratedRegex(@"<a\b[^>]*href=""([^""]+)""[^>]*>\s*<h\d\b[^>]*class=""[^""]*\bcard-title\b[^""]*""[^>]*>(.*?)</h\d>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex CardTitleRegex();

    [GeneratedRegex(@"class=""[^""]*\bcategory-top\b[^""]*""[^>]*>(.*?)</div>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex CardDateRegex();

    [GeneratedRegex(@"<div\b[^>]*\bdata-template-key=""trasparenza-risultati-paginati""[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex AsyncListRegex();

    [GeneratedRegex(@"dciAsyncTemplateParts\s*=\s*\{""ajaxurl"":""([^""]+)""")]
    private static partial Regex AjaxUrlRegex();

    [GeneratedRegex(@"\b(\d+)\s+elementi\s+trovati", RegexOptions.IgnoreCase)]
    private static partial Regex FoundRegex();

    [GeneratedRegex(@"class=""card-title[^""]*""[^>]*>\s*<a\b[^>]*>(.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex AsyncTitleRegex();

    [GeneratedRegex(@"<time\b[^>]*datetime=""(\d{4}-\d{2}-\d{2})")]
    private static partial Regex TimeRegex();

    [GeneratedRegex(@"<a\b(?=[^>]*\bclass=""[^""]*\bdci-at-subcategory\b)[^>]*href=""([^""]+)""[^>]*>(.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex SubcategoryRegex();

    [GeneratedRegex(@"<h[2-6]\b[^>]*>(?:(?!</h[2-6]>).)*?<a\b[^>]*href=""(?<href>[^""#]+)""[^>]*>(?<title>.*?)</a>|<a\b[^>]*href=""(?<href>[^""#]+)""[^>]*>\s*<h[2-6]\b[^>]*>(?<title>.*?)</h[2-6]>|<a\b[^>]*href=[""']?(?<href>[^""'#\s>]+)[""']?[^>]*class=""list-item[^>]*>(?:(?!</a>).)*?<span class=""text"">(?<title>.*?)</span>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex HeadingLinkRegex();

    [GeneratedRegex(@"^(?:(?:anno|esercizio|annualit\S+)\s+)?20\d{2}(?:\s*[-/–]\s*(?:20)?\d{2})?$", RegexOptions.IgnoreCase)]
    private static partial Regex OnlyYearRegex();

    [GeneratedRegex(@"/page/(\d+)/")]
    private static partial Regex PageNumberRegex();

    [GeneratedRegex(@"\b(\d{1,2})\s+(gen|feb|mar|apr|mag|giu|lug|ago|set|ott|nov|dic)[a-z]*\.?\s+((?:19|20)\d{2})\b", RegexOptions.IgnoreCase)]
    private static partial Regex ItalianDateRegex();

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
