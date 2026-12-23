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
/// MyPortal of the Veneto Region, for the municipalities that keep "Amministrazione trasparente" on the site itself
/// (Treviso, Belluno, Bassano del Grappa…): <c>/amministrazionetrasparente/_12_bilanci/…</c>.
/// <list type="bullet">
/// <item>The pages are built by JavaScript: their addresses, and the code of the municipality, are in the site's script,
/// <c>/build.js</c>. The adapter makes the index out of the pages the script has.</item>
/// <item>The contents are in folders named like the pages ("12_Bilanci/01_Bilancio_preventivo_e_consuntivo"), the same on
/// every site, which the site's public API lists: <c>/myportal/&lt;code&gt;/api/content?parent=&lt;folder&gt;</c>. The sites
/// have no robots.txt; the version of Emilia-Romagna, whose robots.txt forbids <c>/myportal/</c>, is not read.</item>
/// <item>A record ("AT_myp_bilancio_consuntivo") has a title, a year and files; a file ("rve_allegato") may also stand
/// alone in a folder, whose name completes its title.</item>
/// <item>A grant ("AT_myp_atti_concessione") names a person: the adapter reads its year and nothing else.</item>
/// </list>
/// </summary>
public sealed partial class MyPortalAdapter : ITransparencyAdapter
{
    /// <summary>Contents asked for in one request, and read at most from a section, the most recently changed first.</summary>
    public const int PageSize = 200;

    public const int MaxContents = 600;

    /// <summary>Grants are only counted: more of them are read.</summary>
    public const int MaxGrants = 2000;

    private const string Tree = "/AmministrazioneTrasparente/";

    /// <summary>The sections the catalog looks for, with the folder of their contents. The page has the same path in lower case, each part after a "_".</summary>
    private static readonly (string Name, string Folder)[] Sections =
    [
        ("Piano triennale per la prevenzione della corruzione e della trasparenza", "01_Disposizioni_generali/01_Piano_triennale_per_la_prevenzione_della_corruzione_e_della_trasparenza"),
        ("Dotazione organica", "04_Personale/06_Dotazione_organica"),
        ("Tassi di assenza", "04_Personale/08_Tassi_di_assenza"),
        ("Piano della Performance", "06_Performance/02_Piano_della_Performance"),
        ("Atti di concessione", GrantsFolder),
        ("Bilancio preventivo e consuntivo", "12_Bilanci/01_Bilancio_preventivo_e_consuntivo"),
        ("Patrimonio immobiliare", "13_Beni_immobili_e_gestione_patrimonio/01_Patrimonio_immobiliare"),
        ("Dati sui pagamenti", "16_Pagamenti_dell_Amministrazione/01_Dati_sui_pagamenti"),
        ("Indicatore di tempestività dei pagamenti", "16_Pagamenti_dell_Amministrazione/02_Indicatore_di_tempestivita_dei_pagamenti"),
        ("Atti di programmazione delle opere pubbliche", "17_Opere_pubbliche/02_Atti_di_programmazione_delle_opere_pubbliche"),
        ("Pianificazione e governo del territorio", "18_Pianificazione_e_governo_del_territorio"),
        ("Informazioni ambientali", "19_Informazioni_ambientali"),
        ("Prevenzione della Corruzione", "21_Altri_contenuti/01_Prevenzione_della_Corruzione"),
    ];

    private const string GrantsFolder = "11_Sovvenzioni_contributi_sussidi_vantaggi_economici/02_Atti_di_concessione";

    private readonly ConcurrentDictionary<string, string> _codes = new(StringComparer.OrdinalIgnoreCase);

    public string PlatformId => "myportal-veneto";

    public Uri Root(Uri transparencyUrl) => transparencyUrl;

    public async Task<WebPage> IndexAsync(PoliteFetcher web, WebPage root, CancellationToken cancellationToken)
    {
        var script = await web.GetScriptAsync(new Uri(root.FinalUrl!, "/build.js"), cancellationToken);
        if (!script.Ok)
        {
            return root with { Ok = false, Html = null, Problem = $"the site's script (/build.js): {script.Problem}" };
        }

        if (CodeRegex().Match(script.Html!) is not { Success: true } code)
        {
            return root with { Ok = false, Html = null, Problem = "the site's script (/build.js) does not say which municipality it is of" };
        }

        _codes[root.FinalUrl!.Authority] = code.Groups[1].Value;
        return root with { Html = Index(script.Html!) };
    }

    /// <summary>A page with a link to each section the script has a page for.</summary>
    internal static string Index(string script)
    {
        var pages = PageRegex().Matches(script).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var html = new StringBuilder("<ul>");
        foreach (var (name, folder) in Sections)
        {
            if (pages.Contains(PagePath(folder)))
            {
                html.Append(CultureInfo.InvariantCulture, $"<li><a href=\"{PagePath(folder)}\">{name}</a></li>");
            }
        }

        return html.Append("</ul>").ToString();
    }

    /// <summary>"12_Bilanci/01_Bilancio…" → "/amministrazionetrasparente/_12_bilanci/_01_bilancio…"</summary>
    internal static string PagePath(string folder) =>
        "/amministrazionetrasparente" + string.Concat(folder.Split('/').Select(p => "/_" + p.ToLowerInvariant()));

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        var folder = Sections.FirstOrDefault(s => string.Equals(PagePath(s.Folder), sectionUrl.AbsolutePath.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)).Folder;
        if (folder is null || !_codes.TryGetValue(sectionUrl.Authority, out var code))
        {
            return new SectionListing { Url = sectionUrl, Recognised = false, Note = "not one of the pages whose contents the adapter knows how to ask for" };
        }

        var grants = folder == GrantsFolder;
        var max = grants ? MaxGrants : MaxContents;
        var contents = new List<JsonElement>();
        var total = 0;
        string? problem = null;
        for (var page = 1; contents.Count < max; page++)
        {
            var query = $"/myportal/{code}/api/content?parent={Uri.EscapeDataString(Tree + folder)}&includeSubFolders=true&onlyNotHidden=true"
                + $"{(grants ? "&type=AT_myp_atti_concessione" : string.Empty)}&sortBy=modifiedAt&desc=true&pageSize={PageSize}&pageIndex={page}";
            var answer = await web.GetScriptAsync(new Uri(sectionUrl, query), cancellationToken);
            if (!answer.Ok || Contents(answer.Html!) is not { } read)
            {
                problem = $"the site's list of contents: {answer.Problem ?? "not the expected answer"}";
                break;
            }

            total = read.Total;
            contents.AddRange(read.Contents);
            if (read.Contents.Count == 0 || contents.Count >= total)
            {
                break;
            }
        }

        if (contents.Count == 0 && problem is not null)
        {
            return new SectionListing { Url = sectionUrl, Recognised = false, Note = problem };
        }

        return new SectionListing
        {
            Url = sectionUrl,
            Recognised = true,
            Items = grants ? contents.Select(c => Grant(c, sectionUrl)).ToList() : Read(contents, folder, code, sectionUrl),
            Note = contents.Count < total ? $"only the {contents.Count} most recently changed of {total} contents read{(problem is null ? string.Empty : $" ({problem})")}" : null,
        };
    }

    public Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken) =>
        Task.CompletedTask; // the files come with the contents

    internal static List<Publication> Read(IReadOnlyList<JsonElement> contents, string folder, string code, Uri sectionUrl)
    {
        Uri File(string id) => new(sectionUrl, $"/myportal/{code}/api/content/download?id={id}");
        var files = contents.Where(c => Text(c, "type") == "rve_allegato" && Text(c, "id") is not null).DistinctBy(c => Text(c, "id")).ToDictionary(c => Text(c, "id")!, StringComparer.Ordinal);
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var items = new List<Publication>();
        foreach (var content in contents.Where(c => Text(c, "type") != "rve_allegato"))
        {
            var attributes = Attributes(content);
            var documents = new List<DiscoveredDocument>();
            void Take(string id, string name)
            {
                if (taken.Add(id) | documents.TrueForAll(d => !d.Url.EndsWith(id, StringComparison.Ordinal)))
                {
                    documents.Add(new DiscoveredDocument(File(id).AbsoluteUri, name, TitleParser.Format(name)));
                }
            }

            foreach (var id in Strings(attributes, "ass_allegati").Where(files.ContainsKey))
            {
                Take(id, Text(files[id], "name") ?? id);
            }

            foreach (var file in Objects(attributes, "mul_association_allegati"))
            {
                if (Text(file, "dyn_str_association_allegati_uuid") is { Length: > 0 } id && Text(file, "dyn_str_autobind_allegati_name") is { Length: > 0 } name)
                {
                    Take(id, name);
                }
            }

            var title = Title(Text(content, "name") ?? string.Empty, content, attributes, folder);
            if (documents.Count > 0)
            {
                items.Add(Item(title, content, documents));
                continue;
            }

            // A page of text: each file linked there is a publication.
            foreach (var link in attributes.ValueKind == JsonValueKind.Object ? attributes.EnumerateObject().SelectMany(p => p.Value.ValueKind == JsonValueKind.String ? HtmlLinks.Anchors(p.Value.GetString()!, sectionUrl) : []) : [])
            {
                var id = DownloadRegex().Match(link.Url.Query) is { Success: true } m ? m.Groups[1].Value : null;
                var name = id is not null && files.TryGetValue(id, out var file) ? Text(file, "name") : null;
                if (id is not null ? taken.Add(id) : TitleParser.Format(link.Url.AbsolutePath) is not null)
                {
                    items.Add(Item(Title(link.Text, content, attributes, folder), content, [new DiscoveredDocument((id is null ? link.Url : File(id)).AbsoluteUri, name ?? link.Text, TitleParser.Format(name ?? link.Url.AbsolutePath))]));
                }
            }
        }

        foreach (var (id, file) in files.Where(f => !taken.Contains(f.Key)))
        {
            var name = Text(file, "name") ?? string.Empty;
            var kind = file.TryGetProperty("file", out var about) ? Text(about, "mimeType") : null;
            if (name.Length > 0 && kind?.StartsWith("image/", StringComparison.Ordinal) != true)
            {
                items.Add(Item(Title(name, file, Attributes(file), folder), file, [new DiscoveredDocument(File(id).AbsoluteUri, name, TitleParser.Format(name) ?? HttpText.FileFormat(kind))]));
            }
        }

        return items;
    }

    private static Publication Item(string title, JsonElement content, IEnumerable<DiscoveredDocument> documents)
    {
        var item = new Publication { Title = title, PublishedOn = Date(content, "firstPublishedAt") ?? Date(content, "createdAt"), ModifiedOn = Date(content, "modifiedAt") };
        item.Documents.AddRange(documents);
        return item;
    }

    /// <summary>A grant, without anything that names its beneficiary: the year, in a list the site gives as a page and as JSON.</summary>
    private static Publication Grant(JsonElement content, Uri sectionUrl)
    {
        var year = Year(Attributes(content)) ?? Date(content, "firstPublishedAt")?.Year.ToString(CultureInfo.InvariantCulture);
        var title = year is null ? "Atti di concessione" : $"Atti di concessione {year}";
        return Item(title, content, new[] { "JSON", "HTML" }.Select(f => new DiscoveredDocument(sectionUrl.AbsoluteUri, $"{title} ({f})", f)));
    }

    /// <summary>The name, then what the folder and the year field add: "1^ trimestre · 2025", "spesa.xls · Rendiconto 2024".</summary>
    private static string Title(string name, JsonElement content, JsonElement attributes, string folder)
    {
        var title = SpaceRegex().Replace(WebUtility.HtmlDecode(name), " ").Trim();
        var parent = Text(content, "parent") ?? string.Empty;
        var below = parent.StartsWith(Tree + folder + "/", StringComparison.Ordinal) ? parent[(Tree.Length + folder.Length + 1)..].Split('/') : [];
        foreach (var part in below.Reverse().Select(p => NumberRegex().Replace(p, string.Empty).Replace('_', ' ').Trim()).Append(Year(attributes)))
        {
            if (part is { Length: > 0 } && !title.Contains(part, StringComparison.OrdinalIgnoreCase))
            {
                title = title.Length == 0 ? part : $"{title} · {part}";
            }
        }

        return title;
    }

    /// <summary>The contents in an answer of the API, or null for any other answer.</summary>
    internal static (int Total, List<JsonElement> Contents)? Contents(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement is { ValueKind: JsonValueKind.Object } root && root.TryGetProperty("page", out var page) && page.ValueKind == JsonValueKind.Object
                && page.TryGetProperty("entities", out var entities) && entities.ValueKind == JsonValueKind.Array
                ? (page.TryGetProperty("entitiesCount", out var count) && count.TryGetInt32(out var total) ? total : entities.GetArrayLength(),
                    entities.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).Select(e => e.Clone()).ToList())
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonElement Attributes(JsonElement content) => content.TryGetProperty("attributes", out var attributes) ? attributes : default;

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string? Year(JsonElement attributes) =>
        attributes.ValueKind == JsonValueKind.Object && attributes.TryGetProperty("dyn_int_anno", out var value) && YearRegex().Match(value.ToString()) is { Success: true } m ? m.Value : null;

    private static IEnumerable<string> Strings(JsonElement attributes, string name) =>
        Items(attributes, name).Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!);

    private static IEnumerable<JsonElement> Objects(JsonElement attributes, string name) => Items(attributes, name).Where(e => e.ValueKind == JsonValueKind.Object);

    private static IEnumerable<JsonElement> Items(JsonElement attributes, string name) =>
        attributes.ValueKind == JsonValueKind.Object && attributes.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray() : [];

    private static DateOnly? Date(JsonElement content, string name) =>
        Text(content, name) is { Length: >= 10 } iso && DateOnly.TryParseExact(iso[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    [GeneratedRegex(@"application:""myportal"",ipa:""([A-Za-z0-9_]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex CodeRegex();

    [GeneratedRegex(@"metaCanonical:""(/amministrazionetrasparente/[^""]+)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PageRegex();

    [GeneratedRegex(@"[?&]id=([0-9a-f]{24})\b", RegexOptions.CultureInvariant)]
    private static partial Regex DownloadRegex();

    [GeneratedRegex(@"^\d{1,2}_", RegexOptions.CultureInvariant)]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"\b(?:19|20)\d\d\b", RegexOptions.CultureInvariant)]
    private static partial Regex YearRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRegex();
}
