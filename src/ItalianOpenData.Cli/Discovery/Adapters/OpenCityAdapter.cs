using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// OpenCity Italia (OpenContent, on eZ Publish), whose "Amministrazione trasparente" is part of the municipality's site
/// (<c>/Amministrazione-Trasparente</c>).
/// <list type="bullet">
/// <item>The transparency page links every section and subsection by name. A section's own page draws its contents with
/// JavaScript from the site's open data API, <c>/api/opendata/v2/content/search/&lt;query&gt;</c>, which robots.txt
/// explicitly allows (<c>Allow: /api/opendata/v2/</c>, under a <c>Disallow: /api/</c>): the adapter asks it too.</item>
/// <item>One query gives the tree of sections (<c>classes [pagina_trasparenza]</c>) with the address and the node of
/// each; another everything below a section (<c>subtree [node]</c>): documents, files, folders, notes, links.</item>
/// <item>A page may also list documents kept elsewhere on the site, chosen by type ("document_type = Bilancio preventivo"):
/// the query is in the page's "fields", and the adapter asks for the same documents. Only lists of documents are read:
/// the other pages of the kind list people (offices, appointments).</item>
/// <item>Contents have many classes ("document", "file", "albo_elenco", "bilancio_di_previsione"…), but every file is an
/// object with "filename" and "url": the adapter takes those, whatever the class. Some addresses name the internal host
/// of the installation, which may not answer: the same path on the municipality's site does.</item>
/// <item>A grant ("sovvenzione_contributo") is a record that names a person. The adapter reads the date of the act and
/// nothing else, and titles it with the year alone. Contents about people ("public_person") are skipped.</item>
/// </list>
/// </summary>
public sealed partial class OpenCityAdapter : ITransparencyAdapter
{
    /// <summary>Contents asked for in one request: each can weigh tens of KB, and a page is read up to 3 MB.</summary>
    public const int PageSize = 40;

    /// <summary>Contents read at most per section, the most recently published first.</summary>
    public const int MaxContents = 200;

    /// <summary>Lists of documents by type read at most per section, and documents read at most from each.</summary>
    public const int MaxListings = 6;

    private const int MaxListed = 80;

    /// <summary>Other sections of the site followed at most, when a section links them instead of publishing.</summary>
    public const int MaxLinkedSections = 2;

    private const int TreePageSize = 100;

    private const int MaxTreePages = 5;

    /// <summary>Pages and folders: they hold contents and name them, and are no publication themselves.</summary>
    private static readonly HashSet<string> Containers = new(StringComparer.Ordinal) { "pagina_trasparenza", "nota_trasparenza", "folder", "trasparenza" };

    private static readonly HashSet<string> Skipped = new(StringComparer.Ordinal) { "public_person", "employee", "time_indexed_role", "organization", "image", "topic" };

    private readonly ConcurrentDictionary<string, SectionTree> _trees = new(StringComparer.OrdinalIgnoreCase);

    public string PlatformId => "opencity";

    public Uri Root(Uri transparencyUrl) => transparencyUrl;

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        if (!_trees.TryGetValue(sectionUrl.Authority, out var tree))
        {
            _trees[sectionUrl.Authority] = tree = await ReadTreeAsync(web, sectionUrl, cancellationToken);
        }

        if (!tree.Nodes.TryGetValue(PathKey(sectionUrl.AbsolutePath), out var node))
        {
            return new SectionListing { Url = sectionUrl, Recognised = false, Note = tree.Problem ?? "the site's open data API does not list this page among the transparency sections" };
        }

        var (hits, total, problem) = await SearchAllAsync(web, sectionUrl, $"subtree [{node}]", MaxContents, cancellationToken);
        if (hits.Count == 0 && problem is not null)
        {
            return new SectionListing { Url = sectionUrl, Recognised = false, Note = problem };
        }

        var read = Read(hits, node, sectionUrl);
        var notes = new List<string>();
        if (problem is not null || hits.Count < total)
        {
            notes.Add($"only the {hits.Count} most recent of {total} contents read{(problem is null ? string.Empty : $" ({problem})")}");
        }

        var seen = hits.Select(Id).OfType<int>().ToHashSet();
        foreach (var (query, name) in Listings(hits, node).Take(MaxListings))
        {
            var (listed, count, error) = await SearchAllAsync(web, sectionUrl, query, MaxListed, cancellationToken);
            if (error is not null || listed.Count < count)
            {
                notes.Add($"only {listed.Count} of the {count} documents the section lists by type read{(error is null ? string.Empty : $" ({error})")}");
            }

            var more = Read(listed.Where(h => Id(h) is { } id && seen.Add(id)).ToList(), node, sectionUrl, name);
            read.Items.AddRange(more.Items);
        }

        // A link to a content of the site ("internal_location") gives its id alone: one more query reads them all.
        var sections = read.Paths.Select(p => (Node: tree.Nodes.GetValueOrDefault(PathKey(p.Path)), p.Title)).Where(s => s.Node > 0).ToList();
        if (read.Internal.Count > 0)
        {
            var ids = read.Internal.Select(l => l.Id).Distinct().Take(PageSize).ToList();
            var (targets, _, _) = await SearchAsync(web, sectionUrl, $"id in [{string.Join(',', ids)}] limit {PageSize}", cancellationToken);
            var byId = targets.Where(t => Id(t) is not null).DistinctBy(t => Id(t)).ToDictionary(t => Id(t)!.Value);
            foreach (var (id, title, publishedOn) in read.Internal)
            {
                if (!byId.TryGetValue(id, out var target) || Skipped.Contains(ClassOf(target)))
                {
                    continue;
                }

                if (ClassOf(target) == "pagina_trasparenza" && Node(target) is { } page)
                {
                    sections.Add((page, title));
                }
                else if (!Containers.Contains(ClassOf(target)))
                {
                    var item = new Publication { Title = title, PublishedOn = publishedOn, ModifiedOn = Date(Metadata(target, "modified")) };
                    item.Documents.AddRange(Files(target, sectionUrl));
                    read.Items.Add(item);
                }
            }
        }

        foreach (var (linked, name) in sections.Where(s => s.Node != node).DistinctBy(s => s.Node).Take(MaxLinkedSections))
        {
            var (more, _, _) = await SearchAllAsync(web, sectionUrl, $"subtree [{linked}]", MaxListed, cancellationToken);
            read.Items.AddRange(Read(more.Where(h => Id(h) is { } id && seen.Add(id)).ToList(), linked, sectionUrl, name).Items);
        }

        if (read.Items.Count == 0 && read.Hosts.Count > 0)
        {
            notes.Add($"the section only links elsewhere: {string.Join(", ", read.Hosts.Distinct(StringComparer.OrdinalIgnoreCase).Take(3))}");
        }

        return new SectionListing { Url = sectionUrl, Recognised = true, Items = read.Items, Note = notes.Count > 0 ? string.Join("; ", notes) : null };
    }

    public Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken) =>
        Task.CompletedTask; // the files come with the contents

    /// <summary>The publications among a section's contents, and the links that need another request or lead elsewhere.</summary>
    /// <param name="listedBy">For documents kept elsewhere on the site: the page that lists them.</param>
    internal static SectionContents Read(IReadOnlyList<JsonElement> hits, int sectionNode, Uri sectionUrl, string? listedBy = null)
    {
        var contents = new SectionContents([], [], [], []);

        // "1^ trimestre" in the folder "2025", "Relazione" in the page "Bilancio consuntivo": the containers say the rest.
        var containers = new Dictionary<int, string>();
        foreach (var hit in hits)
        {
            if (Containers.Contains(ClassOf(hit)) && Node(hit) is { } node && node != sectionNode)
            {
                containers[node] = Name(hit);
            }
        }

        foreach (var hit in hits)
        {
            var kind = ClassOf(hit);
            var data = Data(hit);
            if (Skipped.Contains(kind) || data.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            if (kind == "sovvenzione_contributo")
            {
                contents.Items.Add(Grant(hit, data, sectionUrl));
                continue;
            }

            var context = Ancestors(hit, sectionNode).Select(n => containers.GetValueOrDefault(n)).Append(listedBy).OfType<string>().ToList();
            if (Containers.Contains(kind))
            {
                // Files linked in the text of a page or a note, one publication each.
                var self = Node(hit) is { } own && containers.TryGetValue(own, out var name) ? [name, .. context] : context;
                foreach (var document in TextLinks(data, sectionUrl))
                {
                    var item = new Publication { Title = Title(document.Name, self) };
                    item.Documents.Add(document);
                    contents.Items.Add(item);
                }

                continue;
            }

            var title = Title(kind switch
            {
                "bilancio_di_previsione" => Title(Name(hit), ["Bilancio di previsione"]),
                "rendiconto" => Title(Name(hit), ["Rendiconto"]),
                _ => Name(hit),
            }, context);
            if (title.Length == 0)
            {
                continue;
            }

            var publishedOn = Date(Text(data, "publication_start_time")) ?? Date(Text(data, "data_iniziopubblicazione")) ?? Date(Metadata(hit, "published"));
            var files = Files(hit, sectionUrl).ToList();
            if (kind == "link" && files.Count == 0)
            {
                if (InternalTarget(data) is { } id)
                {
                    contents.Internal.Add((id, title, publishedOn));
                    continue;
                }

                if (Text(data, "location") is not { Length: > 0 } address || !Uri.TryCreate(sectionUrl, address, out var location) || location.Scheme is not ("http" or "https"))
                {
                    continue; // a name that leads nowhere
                }

                if (IsSiteFile(location) || TitleParser.Format(location.AbsolutePath) is not null)
                {
                    files.Add(new DiscoveredDocument(OnSite(location, sectionUrl).AbsoluteUri, title, TitleParser.Format(location.AbsolutePath)));
                }
                else
                {
                    // A page: perhaps another section of the site, which also answers as <nome>.opencityitalia.it.
                    if (location.Host == sectionUrl.Host || location.Host.EndsWith(".opencityitalia.it", StringComparison.OrdinalIgnoreCase))
                    {
                        contents.Paths.Add((location.AbsolutePath, title));
                    }
                    else
                    {
                        contents.Hosts.Add(location.Host);
                    }

                    continue;
                }
            }

            var publication = new Publication { Title = title, PublishedOn = publishedOn, ModifiedOn = Date(Metadata(hit, "modified")) };
            publication.Documents.AddRange(files);
            contents.Items.Add(publication);
        }

        return contents;
    }

    /// <summary>
    /// The lists of documents by type that a section and its pages show, as queries for the API:
    /// "parent:2|filters:document_type = '"Bilancio preventivo"'|order_by:…|document|name,abstract". The name is the
    /// page's, null for the section itself.
    /// </summary>
    internal static IEnumerable<(string Query, string? Name)> Listings(IReadOnlyList<JsonElement> hits, int sectionNode)
    {
        foreach (var page in hits.Where(h => ClassOf(h) == "pagina_trasparenza"))
        {
            foreach (var list in (Text(Data(page), "fields") ?? string.Empty).Split('&'))
            {
                var parts = list.Split('|', StringSplitOptions.TrimEntries);
                var filter = parts.FirstOrDefault(p => p.StartsWith("filters:document_type", StringComparison.Ordinal));
                if (filter is not null && parts.Contains("document", StringComparer.Ordinal))
                {
                    var parent = parts.FirstOrDefault(p => p.StartsWith("parent:", StringComparison.Ordinal))?["parent:".Length..];
                    yield return (
                        $"{filter["filters:".Length..]} classes [document] subtree [{(int.TryParse(parent, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 2)}]",
                        Node(page) == sectionNode ? null : Name(page));
                }
            }
        }
    }

    /// <summary>
    /// A grant, without anything that names its beneficiary: the date of the act ("n. 12 del 28.11.2023") or, failing
    /// that, of the publication. The record is a page of the site and an answer of its open data API.
    /// </summary>
    private static Publication Grant(JsonElement hit, JsonElement data, Uri sectionUrl)
    {
        var date = DateRegex().Matches(Text(data, "estremi_del_provvedimento") ?? string.Empty)
            .Select(m => DateOnly.TryParseExact(m.Value.Replace('.', '/'), "d/M/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateOnly?)null)
            .FirstOrDefault(d => d is not null) ?? Date(Metadata(hit, "published"));
        var title = date is { } on ? $"Atti di concessione {on.Year}" : "Atti di concessione";
        var item = new Publication { Title = title, PublishedOn = Date(Metadata(hit, "published")), ModifiedOn = Date(Metadata(hit, "modified")) };
        item.Documents.Add(new DiscoveredDocument(sectionUrl.AbsoluteUri, $"{title} (JSON)", "JSON"));
        item.Documents.Add(new DiscoveredDocument(sectionUrl.AbsoluteUri, $"{title} (HTML)", "HTML"));
        return item;
    }

    private static async Task<SectionTree> ReadTreeAsync(PoliteFetcher web, Uri site, CancellationToken cancellationToken)
    {
        var nodes = new Dictionary<string, int>(StringComparer.Ordinal);
        var read = 0;
        for (var i = 0; i < MaxTreePages; i++)
        {
            var (hits, total, problem) = await SearchAsync(web, site, $"classes [pagina_trasparenza] limit {TreePageSize} offset {read}", cancellationToken);
            if (problem is not null)
            {
                return new SectionTree(nodes, problem);
            }

            foreach (var hit in hits)
            {
                if (Node(hit) is { } node)
                {
                    foreach (var alias in Aliases(hit))
                    {
                        nodes.TryAdd(PathKey(alias), node);
                    }
                }
            }

            read += hits.Count;
            if (hits.Count == 0 || read >= total)
            {
                break;
            }
        }

        return new SectionTree(nodes, null);
    }

    /// <summary>The contents of a query, the most recently published first, page by page up to a limit.</summary>
    private static async Task<(List<JsonElement> Hits, int Total, string? Problem)> SearchAllAsync(PoliteFetcher web, Uri site, string query, int max, CancellationToken cancellationToken)
    {
        var hits = new List<JsonElement>();
        var total = 0;
        do
        {
            var (page, count, problem) = await SearchAsync(web, site, $"{query} sort [published=>desc] limit {PageSize} offset {hits.Count}", cancellationToken);
            if (problem is not null)
            {
                return (hits, total, problem);
            }

            total = count;
            if (page.Count == 0)
            {
                break;
            }

            hits.AddRange(page);
        }
        while (hits.Count < Math.Min(total, max));

        return (hits, total, null);
    }

    private static async Task<(IReadOnlyList<JsonElement> Hits, int Total, string? Problem)> SearchAsync(PoliteFetcher web, Uri site, string query, CancellationToken cancellationToken)
    {
        // The query is part of the path, where the server refuses a slash ("Piano/Progetto") even escaped: the site's second
        // address for the same search, allowed by robots.txt too (Allow: /opendata/api/), takes it as a parameter.
        var address = query.Contains('/', StringComparison.Ordinal) ? "/opendata/api/content/search?q=" : "/api/opendata/v2/content/search/";
        var page = await web.GetAsync(new Uri(site, address + Uri.EscapeDataString(query)), cancellationToken);
        if (!page.Ok)
        {
            return ([], 0, $"the site's open data API did not answer: {page.Problem}");
        }

        return Hits(page.Html!) is { } answer ? (answer.Hits, answer.Total, null) : ([], 0, "the site's open data API answered something else than contents");
    }

    /// <summary>The contents of an answer of the API and how many there are in all; null when it is not one.</summary>
    internal static (IReadOnlyList<JsonElement> Hits, int Total)? Hits(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("searchHits", out var hits) && hits.ValueKind == JsonValueKind.Array
                && root.TryGetProperty("totalCount", out var total) && total.TryGetInt32(out var count)
                ? (hits.EnumerateArray().Select(h => h.Clone()).ToList(), count)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Every file of a content: the "filename" and "url" objects at any depth, and the files its texts link.</summary>
    private static IEnumerable<DiscoveredDocument> Files(JsonElement hit, Uri sectionUrl) =>
        ClassOf(hit) == "dataset" ? Dataset(hit, sectionUrl) : FileObjects(Data(hit))
            .Select(f => (Url: Uri.TryCreate(sectionUrl, f.Url, out var url) ? OnSite(url, sectionUrl) : null, f.Name))
            .Where(f => f.Url is not null)
            .Select(f => new DiscoveredDocument(f.Url!.AbsoluteUri, f.Name, TitleParser.Format(f.Url.AbsolutePath)))
            .Concat(TextLinks(Data(hit), sectionUrl))
            .DistinctBy(d => d.Url, StringComparer.Ordinal);

    /// <summary>A dataset kept in the site itself: its page shows the table and exports it in the formats it declares.</summary>
    private static IEnumerable<DiscoveredDocument> Dataset(JsonElement hit, Uri sectionUrl)
    {
        if (Aliases(hit).FirstOrDefault() is not { } alias)
        {
            return [];
        }

        var url = new Uri(sectionUrl, alias).AbsoluteUri;
        var formats = Data(hit).TryGetProperty("format", out var declared) && declared.ValueKind == JsonValueKind.Array
            ? declared.EnumerateArray().Where(f => f.ValueKind == JsonValueKind.String).Select(f => f.GetString()!.Trim().ToUpperInvariant()).Where(f => f.Length > 0).Distinct().ToList()
            : [];
        return (formats.Count > 0 ? formats : ["HTML"]).Select(f => new DiscoveredDocument(url, $"{Name(hit)} ({f})", f));
    }

    private static IEnumerable<(string Name, string Url)> FileObjects(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (Text(element, "url") is { Length: > 0 } url && Text(element, "filename") is { } name)
                {
                    yield return (name.Trim(), url);
                    yield break;
                }

                foreach (var property in element.EnumerateObject().Where(p => p.Name is not ("image" or "images")))
                {
                    foreach (var file in FileObjects(property.Value))
                    {
                        yield return file;
                    }
                }

                break;

            case JsonValueKind.Array:
                foreach (var file in element.EnumerateArray().SelectMany(FileObjects))
                {
                    yield return file;
                }

                break;
        }
    }

    /// <summary>The files linked in a content's own texts, which the API gives as HTML.</summary>
    private static IEnumerable<DiscoveredDocument> TextLinks(JsonElement data, Uri sectionUrl)
    {
        foreach (var property in data.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String))
        {
            foreach (Match a in AnchorRegex().Matches(property.Value.GetString()!))
            {
                if (Uri.TryCreate(sectionUrl, WebUtility.HtmlDecode(a.Groups[1].Value).Trim(), out var url) && url.Scheme is "http" or "https"
                    && (IsSiteFile(url) || IsSharedSheet(url) || TitleParser.Format(url.AbsolutePath) is not null))
                {
                    var name = Plain(a.Groups[2].Value);
                    yield return new DiscoveredDocument(OnSite(url, sectionUrl).AbsoluteUri, name.Length > 0 ? name : Uri.UnescapeDataString(url.Segments[^1]), TitleParser.Format(url.AbsolutePath));
                }
            }
        }
    }

    /// <summary>A table published as a Google sheet (Udine: "Tassi di assenza").</summary>
    private static bool IsSharedSheet(Uri url) =>
        url.Host == "docs.google.com" && url.AbsolutePath.StartsWith("/spreadsheets/", StringComparison.Ordinal);

    private static bool IsSiteFile(Uri url) =>
        url.AbsolutePath.StartsWith("/content/download/", StringComparison.Ordinal) || url.AbsolutePath.StartsWith("/ocmultibinary/", StringComparison.Ordinal);

    /// <summary>
    /// A file's address on the municipality's site: the API may give the installation's internal host
    /// (<c>&lt;nome&gt;.pnrr.comunweb.it</c>), which can answer 404 where the site has the file.
    /// </summary>
    internal static Uri OnSite(Uri url, Uri site) => IsSiteFile(url) ? new Uri(site, url.PathAndQuery) : url;

    private static string Title(string name, IEnumerable<string> context)
    {
        var title = name.Trim();
        foreach (var part in context.Where(p => p.Length > 0))
        {
            if (!title.Contains(part, StringComparison.OrdinalIgnoreCase))
            {
                title = title.Length == 0 ? part : $"{title} · {part}";
            }
        }

        return title;
    }

    /// <summary>The nodes between the section and a content, the closest first: "/1/2/938/942/950/" in 938 → 942.</summary>
    private static IEnumerable<int> Ancestors(JsonElement hit, int sectionNode)
    {
        if (!Metadata(hit).TryGetProperty("assignedNodes", out var nodes) || nodes.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        foreach (var node in nodes.EnumerateArray())
        {
            var path = (Text(node, "path_string") ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0).ToList();
            var section = path.IndexOf(sectionNode);
            if (section >= 0 && section < path.Count - 1)
            {
                return path.Skip(section + 1).SkipLast(1).Reverse();
            }
        }

        return [];
    }

    private static int? InternalTarget(JsonElement data) =>
        data.TryGetProperty("internal_location", out var targets) && targets.ValueKind == JsonValueKind.Array
            ? targets.EnumerateArray().Select(t => t.ValueKind == JsonValueKind.Object ? Integer(t, "id") : null).FirstOrDefault(i => i is not null)
            : null;

    private static IEnumerable<string> Aliases(JsonElement hit) =>
        hit.TryGetProperty("extradata", out var extra) && extra.ValueKind == JsonValueKind.Object
            ? extra.EnumerateObject().Select(l => l.Value.ValueKind == JsonValueKind.Object ? Text(l.Value, "urlAlias") : null).OfType<string>()
            : [];

    private static string PathKey(string path) => Uri.UnescapeDataString(path).Trim('/').ToLowerInvariant();

    private static JsonElement Metadata(JsonElement hit) => hit.TryGetProperty("metadata", out var metadata) && metadata.ValueKind == JsonValueKind.Object ? metadata : Empty;

    private static string? Metadata(JsonElement hit, string name) => Text(Metadata(hit), name);

    private static string ClassOf(JsonElement hit) => Metadata(hit, "classIdentifier") ?? string.Empty;

    private static int? Id(JsonElement hit) => Integer(Metadata(hit), "id");

    private static int? Node(JsonElement hit) => Integer(Metadata(hit), "mainNodeId");

    private static string Name(JsonElement hit) =>
        Metadata(hit).TryGetProperty("name", out var names) ? Plain(Italian(names) is { ValueKind: JsonValueKind.String } name ? name.GetString()! : string.Empty) : string.Empty;

    private static JsonElement Data(JsonElement hit) =>
        hit.TryGetProperty("data", out var data) && Italian(data) is { ValueKind: JsonValueKind.Object } italian ? italian : Empty;

    /// <summary>The Italian version of a translated value, or the first one there is (Ladin, German).</summary>
    private static JsonElement Italian(JsonElement translations) =>
        translations.ValueKind != JsonValueKind.Object ? Empty
        : translations.TryGetProperty("ita-IT", out var italian) ? italian
        : translations.EnumerateObject().Select(p => p.Value).FirstOrDefault(Empty);

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>Some ids come as numbers, some as text.</summary>
    private static int? Integer(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number
            : value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed
            : null;
    }

    /// <summary>The day of an ISO date and time, as the site writes it ("2024-10-17T00:00:00+02:00").</summary>
    private static DateOnly? Date(string? iso) =>
        iso is { Length: >= 10 } && DateOnly.TryParseExact(iso[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static string Plain(string html) =>
        WhitespaceRegex().Replace(WebUtility.HtmlDecode(TagRegex().Replace(html, " ")), " ").Trim();

    private static readonly JsonElement Empty = JsonDocument.Parse("{}").RootElement.Clone();

    /// <summary>The transparency sections of a site, node by path; or why they could not be read.</summary>
    private sealed record SectionTree(Dictionary<string, int> Nodes, string? Problem);

    /// <param name="Items">The publications.</param>
    /// <param name="Internal">Links to contents of the same site, by id.</param>
    /// <param name="Paths">Links to pages of the same site, perhaps other sections, by path.</param>
    /// <param name="Hosts">Other sites a link leads to, when it is not a file.</param>
    internal sealed record SectionContents(List<Publication> Items, List<(int Id, string Title, DateOnly? PublishedOn)> Internal, List<(string Path, string Title)> Paths, List<string> Hosts);

    [GeneratedRegex(@"<a\b[^>]*href=""([^""]+)""[^>]*>(.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex AnchorRegex();

    [GeneratedRegex(@"\b\d{1,2}[./]\d{1,2}[./](?:19|20)\d{2}\b")]
    private static partial Regex DateRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
