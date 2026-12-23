using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// Plone with the Volto front end (io-Comune: the provinces of Reggio Emilia, Modena and Bologna above all), when the
/// municipality keeps the section on its own site.
/// <list type="bullet">
/// <item>The pages are built by JavaScript, from Plone's public REST API at <c>/++api++/</c> followed by the path of the page:
/// the adapter asks the same, and only where robots.txt lets it.</item>
/// <item><c>@search</c> gives what is below a page: the first two levels are the index; below a section, files and forms
/// (<c>File</c>, <c>Modulo</c>) with title, type and dates, and the texts of the pages with the files they link.</item>
/// <item>Files in "Atti di concessione" may name people: only their year and format are read.</item>
/// </list>
/// </summary>
public sealed partial class PloneAdapter : ITransparencyAdapter
{
    /// <summary>Contents asked for in one request, and read at most from a section, the most recently changed first.</summary>
    public const int PageSize = 200;

    public const int MaxContents = 600;

    /// <summary>Pages of a section read with their text, the most recently changed first.</summary>
    public const int MaxTexts = 40;

    private const string Api = "/++api++";

    private const string Metadata = "&metadata_fields=mime_type&metadata_fields=effective&metadata_fields=created&metadata_fields=modified&metadata_fields=getRemoteUrl";

    /// <summary>The field of the file, for the types of content that are one.</summary>
    private static readonly Dictionary<string, string> FileField = new(StringComparer.Ordinal) { ["File"] = "file", ["Modulo"] = "file_principale" };

    public string PlatformId => "plone-volto";

    public Uri Root(Uri transparencyUrl) => transparencyUrl;

    /// <summary>The address of the API for a page of the site.</summary>
    public static Uri Data(Uri page, string request = "") => new(page, Api + page.AbsolutePath.TrimEnd('/') + request);

    public async Task<WebPage> IndexAsync(PoliteFetcher web, WebPage root, CancellationToken cancellationToken)
    {
        var answer = await web.GetScriptAsync(Data(root.FinalUrl!, "/@search?path.depth=2&b_size=300&metadata_fields=getRemoteUrl"), cancellationToken);
        return !answer.Ok || Contents(answer.Html!) is not { } contents
            ? root with { Ok = false, Html = null, Problem = $"the site's list of contents: {answer.Problem ?? "not the expected answer"}" }
            : root with { Html = Index(contents.Items) };
    }

    /// <summary>A page with a link to each page of the first two levels.</summary>
    internal static string Index(IEnumerable<JsonElement> contents)
    {
        var html = new StringBuilder("<ul>");
        foreach (var content in contents.Where(c => !FileField.ContainsKey(Text(c, "@type"))))
        {
            var url = Text(content, "getRemoteUrl") is { Length: > 0 } remote && Text(content, "@type") == "Link" ? remote : Text(content, "@id");
            html.Append(CultureInfo.InvariantCulture, $"<li><a href=\"{WebUtility.HtmlEncode(url)}\">{WebUtility.HtmlEncode(Text(content, "title"))}</a></li>");
        }

        return html.Append("</ul>").ToString();
    }

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        var contents = new List<JsonElement>();
        var total = 0;
        while (contents.Count < MaxContents)
        {
            var answer = await web.GetScriptAsync(Data(sectionUrl, $"/@search?sort_on=modified&sort_order=descending&b_size={PageSize}&b_start={contents.Count}{Metadata}"), cancellationToken);
            if (!answer.Ok || Contents(answer.Html!) is not { } read)
            {
                return new SectionListing { Url = sectionUrl, Recognised = false, Note = $"the site's list of contents: {answer.Problem ?? "not the expected answer"}" };
            }

            total = read.Total;
            contents.AddRange(read.Items);
            if (read.Items.Count == 0 || contents.Count >= total)
            {
                break;
            }
        }

        var notes = new List<string>();
        if (contents.Count < total)
        {
            notes.Add($"the {contents.Count} most recently changed of {total} contents");
        }

        if (GrantsRegex().IsMatch(sectionUrl.AbsolutePath))
        {
            return new SectionListing { Url = sectionUrl, Recognised = true, Items = Grants(contents, sectionUrl), Note = notes.FirstOrDefault() };
        }

        var items = Files(contents, sectionUrl);
        if (contents.Any(c => Text(c, "@type") == "Document"))
        {
            var texts = await web.GetScriptAsync(Data(sectionUrl, $"/@search?portal_type=Document&fullobjects=1&sort_on=modified&sort_order=descending&b_size={MaxTexts}"), cancellationToken);
            if (texts.Ok && Contents(texts.Html!) is { } pages)
            {
                items.AddRange(Linked(pages.Items, sectionUrl, items.SelectMany(i => i.Documents).Select(d => d.Url)));
            }
            else
            {
                notes.Add($"the texts of the pages could not be read: {texts.Problem ?? "not the expected answer"}");
            }
        }

        return new SectionListing { Url = sectionUrl, Recognised = true, Items = items, Note = notes.Count == 0 ? null : string.Join("; ", notes) };
    }

    public Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken) =>
        Task.CompletedTask; // the files come with the list

    /// <summary>The contents in an answer of <c>@search</c>, or null for any other answer.</summary>
    internal static (int Total, List<JsonElement> Items)? Contents(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty("items", out var list) && list.ValueKind == JsonValueKind.Array
                ? (root.TryGetProperty("items_total", out var total) && total.TryGetInt32(out var n) ? n : list.GetArrayLength(),
                    list.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object).Select(i => i.Clone()).ToList())
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The files of a section. One whose title has no year takes the title of the page it is in ("Rendiconto 2025").</summary>
    internal static List<Publication> Files(IReadOnlyList<JsonElement> contents, Uri sectionUrl)
    {
        var titles = contents.Where(c => !FileField.ContainsKey(Text(c, "@type"))).GroupBy(c => Text(c, "@id"), StringComparer.Ordinal).ToDictionary(g => g.Key, g => Text(g.First(), "title"), StringComparer.Ordinal);
        var items = new List<Publication>();
        foreach (var content in contents)
        {
            if (!FileField.TryGetValue(Text(content, "@type"), out var field) || !Uri.TryCreate(Text(content, "@id"), UriKind.Absolute, out var url))
            {
                continue;
            }

            var title = Text(content, "title");
            var item = new Publication
            {
                Title = title,
                Content = YearRegex().IsMatch(title) ? null : Container(url.AbsoluteUri, sectionUrl.AbsoluteUri.TrimEnd('/'), titles),
                PublishedOn = Date(content, "effective") ?? Date(content, "created"),
                ModifiedOn = Date(content, "modified"),
            };
            item.Documents.Add(new DiscoveredDocument($"{url.AbsoluteUri}/@@download/{field}", title, Format(content, url)));
            items.Add(item);
        }

        return items;
    }

    /// <summary>The titles of the pages between a file and its section, the nearest first, up to the one with a year.</summary>
    private static string? Container(string file, string section, Dictionary<string, string> titles)
    {
        var found = new List<string>();
        for (var parent = file[..file.LastIndexOf('/')]; parent.Length > section.Length; parent = parent[..parent.LastIndexOf('/')])
        {
            if (titles.TryGetValue(parent, out var title))
            {
                found.Add(title);
                if (YearRegex().IsMatch(title))
                {
                    break;
                }
            }
        }

        return found.Count == 0 ? null : string.Join(" ", found);
    }

    /// <summary>The files linked in the text of the pages, except those already listed.</summary>
    internal static List<Publication> Linked(IEnumerable<JsonElement> pages, Uri sectionUrl, IEnumerable<string> known)
    {
        var seen = known.Select(FileAddress).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var items = new List<Publication>();
        foreach (var page in pages.Where(p => p.TryGetProperty("blocks", out _)))
        {
            var pageTitle = Text(page, "title");
            foreach (var (url, text) in Links(page.GetProperty("blocks"), sectionUrl))
            {
                var format = TitleParser.Format(FileAddress(url.AbsoluteUri));
                if ((format is null && !url.AbsolutePath.Contains("/@@download/", StringComparison.Ordinal)) || !seen.Add(FileAddress(url.AbsoluteUri)))
                {
                    continue;
                }

                var title = text.Length > 0 ? text : Uri.UnescapeDataString(url.Segments[^1]);
                var item = new Publication
                {
                    Title = title,
                    Content = YearRegex().IsMatch(title) || page.TryGetProperty("@id", out var id) && id.ValueEquals(sectionUrl.AbsoluteUri.TrimEnd('/')) ? null : pageTitle,
                    ModifiedOn = Date(page, "modified"),
                };
                item.Documents.Add(new DiscoveredDocument(url.AbsoluteUri, title, format));
                items.Add(item);
            }
        }

        return items;
    }

    /// <summary>The address of a file without the part that asks for its download.</summary>
    private static string FileAddress(string url) => url.IndexOf("/@@", StringComparison.Ordinal) is > 0 and var cut ? url[..cut] : url;

    /// <summary>The links of a text of Volto, a tree of nodes: <c>{"type":"link","data":{"url":"…"},"children":[{"text":"…"}]}</c>.</summary>
    private static IEnumerable<(Uri Url, string Text)> Links(JsonElement node, Uri page)
    {
        if (node.ValueKind == JsonValueKind.Array)
        {
            return node.EnumerateArray().SelectMany(n => Links(n, page));
        }

        if (node.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        if (Text(node, "type") is "link" or "a")
        {
            var address = node.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object && Text(data, "url") is { Length: > 0 } u ? u : Text(node, "url");
            return address.Length > 0 && Uri.TryCreate(page, address, out var url) && url.Scheme is "http" or "https" ? [(url, SpaceRegex().Replace(Plain(node), " ").Trim())] : [];
        }

        return node.EnumerateObject().SelectMany(p => Links(p.Value, page));
    }

    private static string Plain(JsonElement node) => node.ValueKind switch
    {
        JsonValueKind.Object => node.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString()! : node.TryGetProperty("children", out var children) ? Plain(children) : string.Empty,
        JsonValueKind.Array => string.Concat(node.EnumerateArray().Select(Plain)),
        _ => string.Empty,
    };

    /// <summary>The files of the grants, without anything that may name a person: year and format, at the address of the section.</summary>
    internal static List<Publication> Grants(IEnumerable<JsonElement> contents, Uri sectionUrl)
    {
        var items = new List<Publication>();
        foreach (var content in contents.Where(c => FileField.ContainsKey(Text(c, "@type"))))
        {
            var date = Date(content, "effective") ?? Date(content, "created");
            var year = YearRegex().Match(Text(content, "title")) is { Success: true } y ? y.Value : date?.Year.ToString(CultureInfo.InvariantCulture);
            var title = $"Atti di concessione {year}".TrimEnd();
            var item = new Publication { Title = title, PublishedOn = date };
            item.Documents.Add(new DiscoveredDocument(sectionUrl.AbsoluteUri, title, Format(content, sectionUrl)));
            items.Add(item);
        }

        return items;
    }

    private static string? Format(JsonElement content, Uri url) => Text(content, "mime_type") switch
    {
        "application/pdf" => "PDF",
        "text/csv" => "CSV",
        "application/vnd.ms-excel" => "XLS",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" => "XLSX",
        "application/vnd.oasis.opendocument.spreadsheet" => "ODS",
        "application/msword" => "DOC",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document" => "DOCX",
        "application/pkcs7-mime" => "P7M",
        "application/zip" => "ZIP",
        "application/json" => "JSON",
        "application/xml" or "text/xml" => "XML",
        _ => TitleParser.Format(url.AbsolutePath),
    };

    /// <summary>A date of the content; Plone writes 1969 for "never".</summary>
    private static DateOnly? Date(JsonElement content, string name) =>
        DateTimeOffset.TryParse(Text(content, name), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year > 1990 ? DateOnly.FromDateTime(d.DateTime) : null;

    private static string Text(JsonElement content, string name) =>
        content.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? SpaceRegex().Replace(value.GetString()!, " ").Trim() : string.Empty;

    [GeneratedRegex(@"\b(?:19|20)\d\d\b", RegexOptions.CultureInvariant)]
    private static partial Regex YearRegex();

    [GeneratedRegex(@"/(?:sovvenzioni|atti-di-concessione)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GrantsRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRegex();
}
