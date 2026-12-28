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

    [Fact]
    public void A_category_section_is_found_from_its_rest_link_or_body_classes()
    {
        var url = new Uri("https://www.comune.esempio.to.it/amministrazione-trasparente/bilanci/bilancio-preventivo-e-consuntivo/");
        const string announced = """
            <link rel="https://api.w.org/" href="https://www.comune.esempio.to.it/wp-json/" />
            <link rel="alternate" title="JSON" type="application/json" href="https://www.comune.esempio.to.it/wp-json/wp/v2/ai4_amm_trasp_sezione/200" />
            <body class="archive tax-ai4_amm_trasp_sezione term-bilancio-preventivo-e-consuntivo term-200">
            """;
        Assert.Equal((new Uri("https://www.comune.esempio.to.it/wp-json/"), "ai4_amm_trasp_sezione", 200), WordPressPagesAdapter.TermOf(url, announced));

        const string classesOnly = """<body class="archive tax-tipi_cat_amm_trasp term-bilanci term-2262 wp-theme-design-comuni-wordpress-theme">""";
        Assert.Equal((new Uri("https://www.comune.esempio.to.it/wp-json/"), "tipi_cat_amm_trasp", 2262), WordPressPagesAdapter.TermOf(url, classesOnly));

        Assert.Null(WordPressPagesAdapter.TermOf(url, """<body class="archive post-type-archive post-type-archive-bilanci-cms">"""));
    }

    [Fact]
    public void A_category_is_read_through_the_post_types_the_api_publishes()
    {
        const string taxonomies = """{"category":{"rest_base":"categories","types":["post"]},"tipologie":{"name":"Tipologie","rest_base":"tipologie","types":["amm-trasparente"]}}""";
        const string types = """{"post":{"rest_base":"posts"},"amm-trasparente":{"rest_base":"amm-trasparente"},"attachment":{"rest_base":"media"}}""";

        var found = WordPressPagesAdapter.Taxonomy(taxonomies, "tipologie");

        Assert.NotNull(found);
        Assert.Equal("tipologie", found.Value.RestBase);
        Assert.Equal(["amm-trasparente"], WordPressPagesAdapter.RestBases(types, found.Value.Types));
        Assert.Null(WordPressPagesAdapter.Taxonomy(taxonomies, "tipi_cat_amm_trasp")); // not in the API: unreadable, with that reason
    }

    // Excerpt of a section of a Design Comuni theme whose sections are custom post types not in the API (Appignano, December 2026).
    private const string Cards = """
        <body class="archive post-type-archive post-type-archive-bilanci-cms wp-theme-design-comuni-wordpress-theme-main">
        <header><a href="/wp-content/uploads/statuto.pdf">Statuto</a></header>
        <main>
        <div class="row g-4" id="load-more">
        <div class="col-md-8 col-xl-6"><div class="card-wrapper"><div class="card no-after rounded"><div class="card-body card-img-none rounded-top">
          <div class="category-top"> 15 GEN 2026 </div>
          <a class="text-decoration-none" href="https://www.comune.esempio.mc.it/amministrazione-trasparente/bilanci-cms/bilancio-2026-2028/?a=bilanci"> <h6 class="card-title">Bilancio 2026-2028</h6> </a>
          <p class="card-text text-secondary"> </p>
        </div></div></div></div>
        <div class="col-md-8 col-xl-6"><div class="card-wrapper"><div class="card no-after rounded"><div class="card-body card-img-none rounded-top">
          <div class="category-top"> 22 APR 2026 </div>
          <a class="text-decoration-none" href="https://www.comune.esempio.mc.it/amministrazione-trasparente/bilanci-cms/rendiconto-2025-formato-aperto/?a=bilanci"> <h6 class="card-title">Rendiconto 2025 &#8211; Formato Aperto</h6> </a>
        </div></div></div></div>
        </div>
        <nav class="pagination-wrapper"><ul class="pagination">
          <li><a href="https://www.comune.esempio.mc.it/amministrazione-trasparente/bilanci-cms/page/2/?bil=bilanci&#038;a=bilanci#">2</a></li>
          <li><a href="https://www.comune.esempio.mc.it/amministrazione-trasparente/bilanci-cms/page/4/?bil=bilanci&#038;a=bilanci#">4</a></li>
          <li><a href="https://www.comune.esempio.mc.it/amministrazione-trasparente/bilanci-cms/page/2/?bil=bilanci&#038;a=bilanci#">»</a></li>
        </ul></nav>
        </main>
        """;

    [Fact]
    public void Reads_a_list_of_cards_with_their_dates()
    {
        var url = new Uri("https://www.comune.esempio.mc.it/amministrazione-trasparente/bilanci-cms/?bil=bilanci&a=bilanci");

        var items = WordPressPagesAdapter.Cards(url, Cards).ToList();

        Assert.Equal(2, items.Count);
        Assert.Equal("Bilancio 2026-2028", items[0].Title);
        Assert.Equal(new DateOnly(2026, 1, 15), items[0].PublishedOn);
        Assert.Equal("Rendiconto 2025 – Formato Aperto", items[1].Title);
        Assert.Equal(new DateOnly(2026, 4, 22), items[1].PublishedOn);
        Assert.All(items, i => Assert.Empty(i.Documents)); // on the card's own page, loaded only when needed
    }

    [Fact]
    public void Follows_every_page_of_cards_even_the_ones_the_pager_skips()
    {
        var url = new Uri("https://www.comune.esempio.mc.it/amministrazione-trasparente/bilanci-cms/?bil=bilanci&a=bilanci");

        var pages = WordPressPagesAdapter.CardPages(url, Cards).Select(u => u.AbsoluteUri).ToList();

        Assert.Equal(
        [
            "https://www.comune.esempio.mc.it/amministrazione-trasparente/bilanci-cms/page/2/?bil=bilanci&a=bilanci",
            "https://www.comune.esempio.mc.it/amministrazione-trasparente/bilanci-cms/page/3/?bil=bilanci&a=bilanci",
            "https://www.comune.esempio.mc.it/amministrazione-trasparente/bilanci-cms/page/4/?bil=bilanci&a=bilanci",
        ], pages);
    }

    [Theory]
    [InlineData("15 GEN 2026", 2026, 1, 15)]
    [InlineData("3 settembre 2025", 2025, 9, 3)]
    [InlineData("31 dic. 2024", 2024, 12, 31)]
    public void Reads_italian_dates(string text, int year, int month, int day) =>
        Assert.Equal(new DateOnly(year, month, day), WordPressPagesAdapter.ItalianDate(text));

    [Theory]
    [InlineData("Bandi")]
    [InlineData("31 FOO 2024")]
    [InlineData("31 FEB 2024")]
    public void Ignores_what_is_not_an_italian_date(string text) =>
        Assert.Null(WordPressPagesAdapter.ItalianDate(text));

    // Messina's theme (Alì, December 2026): the section's list is loaded with JavaScript from admin-ajax.php.
    private static string AsyncPage(int term, string subcategories = "", int found = 0) => $$"""
        <body class="archive tax-tipi_cat_amm_trasp term-bilanci term-{{term}} wp-theme-design-comuni-wordpress-theme">
        <script>var dciAsyncTemplateParts = {"ajaxurl":"\/wp-admin\/admin-ajax.php","maxConcurrent":"2"};</script>
        {{subcategories}}
        <p>{{found}} elementi trovati in ordine di pubblicazione</p>
        <div id="dci-async-trasparenza-risultati-paginati-2719" class="dci-async-template" data-template-key="trasparenza-risultati-paginati" data-page-id="0" data-term-id="{{term}}" data-taxonomy="tipi_cat_amm_trasp" role="status"></div>
        <a class="dci-amm-sidebar__term-link" href="https://www.comune.esempio.me.it/tipi_cat_amm_trasp/altro/">Altro</a>
        """;

    private const string AsyncCardsHtml = """
        <div class="row g-4" id="load-more">
        <div class="cmp-card-latest-messages card-wrapper"><div class="card"><div class="card-body p-0 my-2">
          <div class="data dci-at-card-dates"><span class="dci-at-card-dates__text">Pubblicato il <time datetime="2026-05-08">8 Maggio 2026</time></span></div>
          <h3 class="card-title green-title-big t-primary mb-8"><a class="text-decoration-none" href="https://www.comune.esempio.me.it/elemento_trasparenza/conto-consuntivo-anno-2025/" data-element="service-link"> Conto consuntivo Anno 2025 </a></h3>
          <div class="dci-at-card-resources"><ul><li><a href="https://www.comune.esempio.me.it/wp-content/uploads/2026/09/Conto-consuntivo-Anno-2025.pdf" title="Conto consuntivo Anno 2025"><span>PDF</span><span> Conto consuntivo Anno 2025 </span></a></li></ul></div>
          <div class="dci-at-card-actions"><a href="https://www.comune.esempio.me.it/elemento_trasparenza/conto-consuntivo-anno-2025/">Apri dettaglio</a></div>
        </div></div></div>
        <div class="cmp-card-latest-messages card-wrapper"><div class="card"><div class="card-body p-0 my-2">
          <time datetime="2025-05-10">10 Maggio 2025</time>
          <h3 class="card-title"><a href="https://www.comune.esempio.me.it/elemento_trasparenza/conto-consuntivo-anno-2024/">Conto Consuntivo Anno 2024</a></h3>
          <div class="dci-at-card-resources"><ul>
            <li><a href="https://www.comune.esempio.me.it/wp-content/uploads/2025/05/Conto-Consuntivo-Anno-2024.pdf">PDF Conto Consuntivo Anno 2024</a></li>
            <li><a href="https://www.comune.esempio.me.it/wp-content/uploads/2025/05/Allegati-2024.xlsx">XLSX Allegati</a></li>
          </ul></div>
        </div></div></div>
        </div>
        """;

    [Fact]
    public void Reads_a_list_loaded_with_javascript()
    {
        var url = new Uri("https://www.comune.esempio.me.it/tipi_cat_amm_trasp/bilanci-bilancio-consuntivo/");
        var list = WordPressPagesAdapter.AsyncList.Of(url, AsyncPage(2263));

        Assert.NotNull(list);
        Assert.Equal("https://www.comune.esempio.me.it/wp-admin/admin-ajax.php", list.AjaxUrl.AbsoluteUri);
        var fields = list.Fields(url).ToDictionary(f => f.Key, f => f.Value);
        Assert.Equal("dci_load_template_part", fields["action"]);
        Assert.Equal("2263", fields["term_id"]);
        Assert.Equal("tipi_cat_amm_trasp", fields["taxonomy"]);
        Assert.Equal("trasparenza-risultati-paginati", fields["template_key"]);

        var json = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object> { ["success"] = true, ["data"] = new Dictionary<string, string> { ["html"] = AsyncCardsHtml } });
        var items = WordPressPagesAdapter.AsyncCards(url, WordPressPagesAdapter.AsyncHtml(json)!).ToList();

        Assert.Equal(2, items.Count);
        Assert.Equal("Conto consuntivo Anno 2025", items[0].Title);
        Assert.Equal(new DateOnly(2026, 5, 8), items[0].PublishedOn);
        Assert.Equal("PDF", Assert.Single(items[0].Documents).Format);
        Assert.Equal(["PDF", "XLSX"], items[1].Documents.Select(d => d.Format));
        Assert.Null(WordPressPagesAdapter.AsyncHtml("""{"success":false,"data":"error"}"""));
    }

    [Fact]
    public async Task A_section_listing_nothing_itself_is_read_through_its_subsections()
    {
        const string host = "https://www.comune.esempio.me.it";
        var parent = new Uri($"{host}/tipi_cat_amm_trasp/bilanci-bilancio-preventivo-e-consuntivo/");
        var parentPage = AsyncPage(2262, $"""
            <a class="dci-at-subcategory" href="{host}/tipi_cat_amm_trasp/bilanci-bilancio-consuntivo/"><span>Bilancio consuntivo</span> Rendiconto della gestione</a>
            <a class="dci-at-subcategory" href="{host}/tipi_cat_amm_trasp/bilanci-bilancio-preventivo/"><span>Bilancio preventivo</span></a>
            """);
        var handler = new AjaxPortal(
            new() { [$"{host}/tipi_cat_amm_trasp/bilanci-bilancio-consuntivo/"] = AsyncPage(2263, found: 2), [$"{host}/tipi_cat_amm_trasp/bilanci-bilancio-preventivo/"] = AsyncPage(2264) },
            new() { ["2262"] = "<div id=\"load-more\"></div>", ["2263"] = AsyncCardsHtml, ["2264"] = "<div id=\"load-more\"></div>" });
        using var client = new HttpClient(handler);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });

        var listing = await new WordPressPagesAdapter().ReadSectionAsync(web, parent, parentPage, CancellationToken.None);

        Assert.True(listing.Recognised);
        Assert.Equal(["Conto consuntivo Anno 2025", "Conto Consuntivo Anno 2024"], listing.Items.Select(i => i.Title));
        Assert.Equal(["2262", "2263", "2264"], handler.Terms);
        Assert.Null(listing.Note);
    }

    /// <summary>Pages by address for GET; for POST to admin-ajax.php, the list of the term asked for.</summary>
    private sealed class AjaxPortal(Dictionary<string, string> pages, Dictionary<string, string> lists) : HttpMessageHandler
    {
        public List<string> Terms { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string? body = null;
            if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/wp-admin/admin-ajax.php")
            {
                var form = (await request.Content!.ReadAsStringAsync(cancellationToken)).Split('&')
                    .Select(p => p.Split('=')).ToDictionary(p => WebUtility.UrlDecode(p[0]), p => WebUtility.UrlDecode(p[1]));
                Terms.Add(form["term_id"]);
                body = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object> { ["success"] = true, ["data"] = new Dictionary<string, string> { ["html"] = lists[form["term_id"]] } });
            }
            else if (request.Method == HttpMethod.Get)
            {
                pages.TryGetValue(request.RequestUri!.AbsoluteUri, out body);
            }

            var response = body is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("not found") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "text/html") };
            response.RequestMessage = request;
            return response;
        }
    }

    [Fact]
    public async Task A_list_that_asks_to_choose_a_category_is_read_through_its_menu()
    {
        const string Host = "https://www.comune.esempio.mc.it", Acts = "/amministrazione-trasparente/atti-generali-cms/", Papers = "/amministrazione-trasparente/documenti-cms/";
        static string Page(string menu, string content) =>
            $"""<html><body class="archive post-type-archive post-type-archive-atti-generali-cms"><nav>{menu}</nav><div class="it-page-sections-container">{content}</div><div data-element="feedback"></div></body></html>""";
        const string Choose = "Per visualizzare i contenuti, selezionare dal <b>menu</b> la voce di interesse.";
        var server = new FakeSite(new(StringComparer.Ordinal)
        {
            [Host + Acts + "?atti=Statuto&a=disposizioni-generali"] = Page("", $"""<div class="card-body"><div class="category-top"> 14 OTT 2026 </div><a href="{Host}{Acts}statuto/"> <h6 class="card-title">Statuto comunale</h6> </a></div>"""),
        });
        using var client = new HttpClient(server);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        Task<SectionListing> Read(string url, string html) => new WordPressPagesAdapter().ReadSectionAsync(web, new Uri(Host + url), html, CancellationToken.None);

        var acts = await Read(Acts + "?a=disposizioni-generali", Page($"""<a href="{Acts}?atti=Statuto&amp;a=disposizioni-generali">Statuto</a>""", Choose));
        var empty = await Read(Papers + "?cat-documenti=premi&a=performance", Page($"""<a href="{Papers}?cat-documenti=piano&amp;a=performance">Piano della Performance</a>""", Choose));
        var other = await Read(Papers + "?cat-documenti=premi&a=performance", Page("", "<table></table>"));

        Assert.Equal(("Statuto comunale", new DateOnly(2026, 10, 14)), (Assert.Single(acts.Items).Title, acts.Items[0].PublishedOn));
        Assert.True(empty.Recognised); // the menu beside it leads to another section, not to this one's
        Assert.Empty(empty.Items);
        Assert.False(other.Recognised);
    }

    [Fact]
    public async Task The_page_that_lists_the_offices_is_the_publication()
    {
        static string Page(string links) => $"""<html><body class="archive post-type-archive post-type-archive-org-uffici"><a href="/org-uffici/?a=organizzazione">Uffici</a>{links}</body></html>""";
        using var client = new HttpClient(new FakeSite([]));
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var url = new Uri("https://www.comune.esempio.mc.it/amministrazione-trasparente/org-uffici/?a=organizzazione");

        var full = await new WordPressPagesAdapter().ReadSectionAsync(web, url, Page("""<a href="https://www.comune.esempio.mc.it/amministrazione-trasparente/org-uffici/anagrafe/?a=organizzazione">Anagrafe</a>"""), CancellationToken.None);
        var none = await new WordPressPagesAdapter().ReadSectionAsync(web, url, Page(""), CancellationToken.None);

        Assert.Equal((url.AbsoluteUri, "HTML"), (Assert.Single(Assert.Single(full.Items).Documents).Url, full.Items[0].Documents[0].Format));
        Assert.False(none.Recognised);
    }
}
