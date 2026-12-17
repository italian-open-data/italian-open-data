using System.Net;
using System.Text;
using ItalianOpenData.Discovery;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Yaml;
using ItalianOpenData.Model;
using ItalianOpenData.Survey;
using ItalianOpenData.Web;

namespace ItalianOpenData.Tests;

public class WordPressPagesAdapterTests
{
    private const string Site = "https://www.comune.esempio.ba.it/";
    private const string At = Site + "amministrazione-trasparente/";
    private const string Api = Site + "wp-json/";

    private static string Page(int id, string title, string main = "", bool template = false) => $"""
        <html><head>
        <link rel="https://api.w.org/" href="{Api}" />
        <link rel="alternate" title="JSON" type="application/json" href="{Api}wp/v2/pages/{id}" />
        </head>
        <body class="wp-singular page-template {(template ? "page-template-amministrazione-trasparente " : string.Empty)}page page-id-{id} wp-theme-design-comuni-wordpress-theme-main">
        <main><h1>{title}</h1>{main}</main></body></html>
        """;

    private static string Pages(string parents) =>
        $"{Api}wp/v2/pages?parent={parents}&per_page=100&page=1&orderby=id&order=desc&_fields=id,parent,date,modified,title,link";

    private static string Media(string parents) =>
        $"{Api}wp/v2/media?parent={parents}&per_page=100&page=1&orderby=id&order=desc&_fields=id,post,date,title,source_url,mime_type";

    // A section as Turi publishes it: forecast and accounts, one page per year below each.
    private static Dictionary<string, string> Portal() => new(StringComparer.Ordinal)
    {
        [At] = Page(417, "Amministrazione Trasparente", $"""<a href="{At}bilanci/">Bilanci</a> <a href="{At}personale/">Personale</a>""", template: true),
        [At + "bilanci/"] = Page(454, "Bilanci", $"""<a href="{At}bilanci/bilancio-preventivo-e-consuntivo/">Bilancio preventivo e consuntivo</a>"""),
        [At + "bilanci/bilancio-preventivo-e-consuntivo/"] = Page(2702, "Bilancio preventivo e consuntivo"),
        [Pages("2702")] = """
            [{"id":2712,"parent":2702,"date":"2024-07-16T13:00:00","modified":"2026-07-28T11:52:41","title":{"rendered":"Bilancio Consuntivo"}},
             {"id":2709,"parent":2702,"date":"2024-07-16T13:00:00","modified":"2025-05-14T08:16:56","title":{"rendered":"Bilancio preventivo"}}]
            """,
        [Pages("2712,2709")] = """
            [{"id":8861,"parent":2709,"date":"2025-02-03T10:00:00","modified":"2026-07-28T11:44:36","title":{"rendered":"Bilancio preventivo &#8211; Anni 2025-2027"}},
             {"id":8700,"parent":2712,"date":"2025-06-10T10:00:00","modified":"2025-06-10T10:00:00","title":{"rendered":"Rendiconto 2024"}},
             {"id":2970,"parent":2709,"date":"2024-07-16T13:10:00","modified":"2026-07-28T11:43:58","title":{"rendered":"Bilancio preventivo &#8211; Anni 2024-2026"}}]
            """,
        [Pages("8861,8700,2970")] = "[]",
        // Files attached to the pages that have pages below them: one, on the section itself.
        [Media("2702,2709,2712")] = """
            [{"id":3100,"post":2702,"date":"2024-07-16T13:00:00","title":{"rendered":"Rendiconto semplificato per il cittadino 2023"},"mime_type":"application/pdf","source_url":"https://www.comune.esempio.ba.it/wp-content/uploads/2024/07/rendiconto-cittadino-2023.pdf"}]
            """,
        [Media("2970")] = "[]",
        [Media("8861")] = """
            [{"id":9834,"post":8861,"date":"2026-07-28T11:44:23","title":{"rendered":"Uscite_formato_tabellare_2025"},"mime_type":"text/csv","source_url":"https://www.comune.esempio.ba.it/wp-content/uploads/2026/07/Uscite_formato_tabellare_2025.csv"},
             {"id":9200,"post":8861,"date":"2025-02-03T10:00:00","title":{"rendered":"documento &#8211; dgc 11 del 31.01.2025"},"mime_type":"application/pdf","source_url":"https://www.comune.esempio.ba.it/wp-content/uploads/2025/02/dgc-11.pdf"}]
            """,
        // A section with no pages below: its text links the year pages kept beside it, and a file.
        [At + "personale/"] = Page(590, "Personale", $"""<a href="{At}personale/tassi-di-assenza/">Tassi di assenza</a>"""),
        [At + "personale/tassi-di-assenza/"] = Page(600, "Tassi di assenza"),
        [Pages("600")] = "[]",
        [Media("600")] = "[]",
        [Api + "wp/v2/pages/600?_fields=content"] = """
            {"content":{"rendered":"<ul><li><a href=\"https://comune.esempio.ba.it/amministrazione-trasparente/personale/tassi-di-assenza-anno-2026/\">Anno 2026</a></li><li><a href=\"/wp-content/uploads/2020/01/tassi-assenza-2019.pdf\">Tassi 2019</a></li><li><a href=\"https://www.normattiva.it/legge\">D.Lgs. 33/2013</a></li></ul>"}}
            """,
        [Api + "wp/v2/pages?slug=tassi-di-assenza-anno-2026&per_page=100&page=1&orderby=id&order=desc&_fields=id,parent,date,modified,title,link"] = $$"""
            [{"id":610,"parent":590,"date":"2026-02-09T09:00:00","modified":"2026-12-01T09:00:00","title":{"rendered":"Tassi di assenza &#8211; Anno 2026"},"link":"{{At}}personale/tassi-di-assenza-anno-2026/"}]
            """,
        [Media("610")] = """
            [{"id":9900,"post":610,"date":"2026-12-01T09:00:00","title":{"rendered":"Tassi assenza luglio-settembre 2026"},"mime_type":"application/pdf","source_url":"https://www.comune.esempio.ba.it/wp-content/uploads/2026/12/tassi-q3-2026.pdf"}]
            """,
        // The 2024-2026 page has no attached file: it links one in its text.
        [Api + "wp/v2/pages/2970?_fields=content"] = """
            {"content":{"rendered":"<p><a href=\"https://www.comune.esempio.ba.it/wp-content/uploads/2024/02/bilancio-2024-2026.pdf\">Bilancio di previsione 2024-2026</a> <a href=\"https://www.comune.esempio.ba.it/altra-pagina/\">Altra pagina</a></p>"}}
            """,
    };

    private sealed class FakeSite(Dictionary<string, string> pages) : HttpMessageHandler
    {
        public List<string> Requested { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Requested.Add(url);
            var response = pages.TryGetValue(url, out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, body.TrimStart().StartsWith('<') ? "text/html" : "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("not found") };
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }

    private static TransparencySections Sections()
    {
        var map = YamlMap.Parse(new StringReader("""
            version: "1"
            datasets:
              - dataset: A01
                sections: ["Bilanci > Bilancio preventivo e consuntivo"]
                include: 'previsio|preventiv'
                exclude: 'rendicont|consuntiv'
              - dataset: A07
                sections: ["Personale > Tassi di assenza"]
            """), TransparencySections.FileName, new Diagnostics());
        return TransparencySections.Parse(map!, Fixtures.Catalog())!;
    }

    private static async Task<(MunicipalityDiscovery Result, FakeSite Server)> Discover(Dictionary<string, string>? pages = null)
    {
        var server = new FakeSite(pages ?? Portal());
        using var client = new HttpClient(server);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var discoverer = new Discoverer(web, [new WordPressPagesAdapter()], Sections(), Fixtures.Catalog(), new DiscoveryOptions(),
            () => new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero), TextWriter.Null);
        var entry = new SurveyEntry
        {
            IstatCode = "072099",
            Name = "Esempio",
            Result = "known_platform",
            TransparencyPlatform = "wordpress-agid",
            TransparencyUrl = At,
        };
        return (Assert.Single(await discoverer.RunAsync([entry], CancellationToken.None)), server);
    }

    [Fact]
    public async Task Walks_the_tree_of_pages_through_the_api_and_lists_the_files_of_the_latest_years()
    {
        var (result, server) = await Discover();

        Assert.Null(result.Problem);
        var a01 = result.Datasets.Single(d => d.Dataset == "A01");
        Assert.Equal("found", a01.Outcome);
        Assert.Equal(["2025", "2024"], a01.Editions.Select(e => e.Period));
        var latest = Assert.Single(a01.Editions[0].Items);
        Assert.Equal("Bilancio preventivo – Anni 2025-2027", latest.Title);
        Assert.Equal(new DateOnly(2025, 2, 3), latest.PublishedOn);
        Assert.Equal(["CSV", "PDF"], latest.Documents.Select(d => d.Format));
        Assert.Equal("Uscite_formato_tabellare_2025", latest.Documents[0].Name);

        // Files linked in the page's text when none is attached.
        var linked = Assert.Single(Assert.Single(a01.Editions[1].Items).Documents);
        Assert.Equal("https://www.comune.esempio.ba.it/wp-content/uploads/2024/02/bilancio-2024-2026.pdf", linked.Url);

        // One request per level, one for the files of the pages kept: the year pages themselves are never opened.
        Assert.DoesNotContain(server.Requested, u => u.Contains("anni-2025-2027", StringComparison.Ordinal));
        Assert.Single(server.Requested, u => u.Contains("/wp/v2/media", StringComparison.Ordinal) && u.Contains("8861", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Without_the_api_the_section_is_unreadable_not_empty()
    {
        var pages = Portal();
        pages.Remove(Pages("2702"));
        var (result, _) = await Discover(pages);
        Assert.Equal("section_unreadable", result.Datasets.Single(d => d.Dataset == "A01").Outcome);
    }

    [Fact]
    public void Finds_the_page_id_and_the_api_root_in_the_page()
    {
        var page = WordPressPagesAdapter.PageOf(new Uri(At), Page(417, "AT"));
        Assert.Equal((new Uri(Api), 417), page);

        // Only the body class: the API is at its usual address.
        var bare = WordPressPagesAdapter.PageOf(new Uri("https://comune.altro.ba.it/at/"), """<body class="page page-id-1402">""");
        Assert.Equal((new Uri("https://comune.altro.ba.it/wp-json/"), 1402), bare);

        Assert.Null(WordPressPagesAdapter.PageOf(new Uri(At), "<html><body class=\"home\">Home</body></html>"));
    }

    [Fact]
    public void A_title_that_repeats_the_one_above_it_is_not_repeated()
    {
        var tree = new List<WordPressPagesAdapter.WpPage>
        {
            new(2709, 2702, "Bilancio preventivo", null, null),
            new(8861, 2709, "Bilancio preventivo – Anni 2025-2027", null, null),
            new(2712, 2702, "Bilancio Consuntivo", null, null),
            new(8700, 2712, "Rendiconto 2024", null, null),
        };
        var listing = WordPressPagesAdapter.Build(new Uri(At), 2702, tree, [], "Bilancio preventivo e consuntivo");

        Assert.Equal(["Bilancio preventivo – Anni 2025-2027", "Bilancio Consuntivo · Rendiconto 2024"], listing.Items.Select(i => i.Title));
        Assert.Equal("2025", TitleParser.Period(listing.Items[0].Title, PeriodKind.Year)?.ToString());
    }

    [Fact]
    public async Task A_section_without_pages_below_reads_the_pages_and_files_its_text_links()
    {
        var (result, server) = await Discover();

        var a07 = result.Datasets.Single(d => d.Dataset == "A07");
        Assert.Equal("found", a07.Outcome);
        var latest = a07.Editions[0];
        Assert.Equal("2026", latest.Period);
        Assert.True(latest.WholeYear);
        Assert.Equal("Tassi di assenza – Anno 2026", Assert.Single(latest.Items).Title);
        Assert.Contains(a07.Editions, e => e.Items.Any(i => i.Documents.Any(d => d.Url.EndsWith("tassi-assenza-2019.pdf", StringComparison.Ordinal))));
        Assert.DoesNotContain(server.Requested, u => u.EndsWith("tassi-di-assenza-anno-2026/", StringComparison.Ordinal));
    }

    [Fact]
    public void A_section_without_pages_or_files_has_no_publications()
    {
        Assert.Empty(WordPressPagesAdapter.Build(new Uri(At), 500, [], [], "Informazioni ambientali").Items);
    }

    [Fact]
    public void Follows_only_links_to_pages_of_the_same_transparency_section()
    {
        var links = WordPressPagesAdapter.PageLinks(
            """<a href="https://comune.esempio.ba.it/amministrazione-trasparente/x/anno-2026/">2026</a> <a href="/amministrazione-trasparente/x/">Self</a> <a href="/notizie/">News</a> <a href="/amministrazione-trasparente/x/a.pdf">File</a> <a href="https://altro.it/amministrazione-trasparente/y/">Other site</a>""",
            new Uri(At + "x/")).ToList();
        Assert.Equal(["https://comune.esempio.ba.it/amministrazione-trasparente/x/anno-2026/"], links.Select(l => l.AbsoluteUri));
    }

    [Fact]
    public void Reads_only_links_to_files_from_a_page_text()
    {
        var links = WordPressPagesAdapter.FileLinks(
            """<a href="/wp-content/uploads/a.pdf">A</a> <a href="/wp-content/uploads/a.pdf">A again</a> <a href="/pagina/">Pagina</a> <a href="mailto:x@y.it">Mail</a> <a href="https://altro.it/b.xlsx"></a>""",
            new Uri(At)).ToList();
        Assert.Equal(["https://www.comune.esempio.ba.it/wp-content/uploads/a.pdf", "https://altro.it/b.xlsx"], links.Select(l => l.Url));
        Assert.Equal("b.xlsx", links[1].Name);
    }
}
