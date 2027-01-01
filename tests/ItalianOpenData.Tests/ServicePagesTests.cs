using System.Net;
using System.Text;
using ItalianOpenData.Services;
using ItalianOpenData.Site;
using ItalianOpenData.Survey;
using ItalianOpenData.Web;

namespace ItalianOpenData.Tests;

/// <summary>The pages of places and events of the municipalities' sites: found from the home page, counted, never copied.</summary>
public class ServicePagesTests
{
    private const string Site = "https://www.comune.esempio.bt.it/";
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 25);

    private static string? Link(string html, string dataset) => ServicePageFinder.Link(HtmlLinks.Anchors(html, new Uri(Site)), new Uri(Site), dataset)?.AbsoluteUri;

    private static (string Outcome, int? Items, bool IsTotal) Read(string html, string path, string dataset)
    {
        var (outcome, items, total) = ServicePageFinder.Read(html, new Uri(Site + path), dataset);
        return (outcome.ToString(), items, total);
    }

    [Theory]
    [InlineData("""<a href="/it/point-of-interests">Luoghi</a>""", "B04", "it/point-of-interests")]
    [InlineData("""<a href="/it/events">Eventi</a>""", "B07", "it/events")]
    [InlineData("""<a href="/vivere-il-comune/">Eventi</a><a href="/vivere-il-comune/eventi#main">Tutti gli eventi</a>""", "B07", "vivere-il-comune/eventi")] // the address says it better than the text
    [InlineData("""<a href="/vivere-il-comune/">Luoghi</a>""", "B04", "vivere-il-comune/")]
    [InlineData("""<a href="pagina133699_luoghi.html">I luoghi della città</a>""", "B04", "pagina133699_luoghi.html")]
    [InlineData("""<a href="/Luoghi">Vai a tutti i luoghi</a>""", "B04", "Luoghi")]
    public void The_home_page_says_where_they_are(string html, string dataset, string expected) => Assert.Equal(Site + expected, Link(html, dataset));

    [Theory]
    [InlineData("""<a href="/argomenti/eventi">Eventi</a>""", "B07")] // the news about events
    [InlineData("""<a href="https://www.visitesempio.it/eventi">Eventi</a>""", "B07")] // somebody else's site
    [InlineData("""<a href="/novita/evento/7/sagra">Sagra: eventi e luoghi</a>""", "B07")]
    [InlineData("""<a href="/">Luoghi</a>""", "B04")]
    public void Not_every_link_with_the_word_is_the_page(string html, string dataset) => Assert.Null(Link(html, dataset));

    [Theory]
    [InlineData("<p><strong>27</strong> luoghi trovati in ordine alfabetico</p>", "Luoghi", "B04", "Found", 27, true)]
    [InlineData("<p><strong>0</strong> eventi trovati</p>", "Eventi", "B07", "Empty", 0, true)]
    [InlineData("<p>In questo momento non sono previsti eventi.</p>", "it/events", "B07", "Empty", 0, true)]
    [InlineData("""<p>Nessun evento in programma</p><a href="/eventi/storico">Storico</a><a href="/eventi/la-sagra">x</a>""", "eventi", "B07", "Empty", 0, true)]
    [InlineData("""<a href="/it/luoghi/331284">a</a><a href="/it/luoghi/331309">b</a><a href="/it/luoghi/331309#mappa">b</a><a href="/it/news/3">c</a>""", "it/point-of-interests", "B04", "Found", 2, false)]
    [InlineData("""<a href="/luogo/1438/municipio">a</a><a href="/tipi_luogo/palazzo">Palazzo</a><a href="/tipi-di-luogo/villa">Villa</a>""", "vivere-il-comune", "B04", "Found", 1, false)]
    [InlineData("""<a href="Luoghi?idCategoria=4">x</a><a href="Luoghi?ID=766">a</a><a href="Luoghi?ID=335">b</a>""", "Luoghi", "B04", "Found", 2, false)]
    [InlineData("""<a href="area_letturaLuogo/1438/pagsistema.html">a</a>""", "pagina133699_luoghi.html", "B04", "Found", 1, false)]
    [InlineData("""<a href="/Vivere-il-Comune/Luoghi/(view)/Centri per la cultura">x</a>""", "Vivere-il-Comune/Luoghi", "B04", "Found", null, false)] // OpenCity: the kinds, and the list by JavaScript
    [InlineData("""<a href="/it-it/vivere-il-comune/sport">Sport</a>""", "it-it/vivere-il-comune/vivere-luoghi", "B04", "Found", null, false)] // ComWeb: a page for each kind
    [InlineData("""<a href="/it-it/novita/sport">Sport</a>""", "it-it/vivere-il-comune/vivere-luoghi", "B04", "Unclear", null, false)]
    [InlineData("""<a href="/eventi/page/2">2</a><a href="/categorie-eventi/9">x</a><a href="/eventi/{{ link }}">y</a>""", "eventi", "B07", "Unclear", null, false)]
    [InlineData("<p>Nessun risultato per i parametri immessi!</p>", "Luoghi", "B04", "Empty", 0, true)]
    public void What_a_page_lists_is_counted(string html, string path, string dataset, string outcome, int? items, bool isTotal) => Assert.Equal((outcome, items, isTotal), Read(html, path, dataset));

    private sealed class FakeWeb(Dictionary<string, string> pages) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!;
            if (url.AbsolutePath != "/robots.txt")
            {
                Asked.Add(url.AbsolutePath);
            }

            var response = pages.TryGetValue(url.AbsolutePath, out var html)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(html, Encoding.UTF8, url.AbsolutePath == "/robots.txt" ? "text/plain" : "text/html") }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("not found") };
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }

    private static readonly SurveyEntry Surveyed = new() { IstatCode = "110099", Name = "Esempio", Result = "known_platform", Website = Site, WebsiteHttpStatus = 200, SurveyedAt = Now };

    private static async Task<(IReadOnlyList<ServicePage> Pages, List<string> Asked)> Visit(Dictionary<string, string> pages, ServiceFile? known = null, DateTimeOffset? now = null)
    {
        var fake = new FakeWeb(pages);
        using var client = new HttpClient(fake);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var due = ServicePageReader.Due([Surveyed], known ?? new ServiceFile(), TimeSpan.FromDays(30), now ?? Now);
        return (await new ServicePageReader(web, () => now ?? Now, TextWriter.Null).RunAsync(due.Select(v => v with { Datasets = v.Datasets.Where(d => d != "B03").ToList() }).ToList(), null, CancellationToken.None), fake.Asked);
    }

    private static readonly Dictionary<string, string> Pages = new()
    {
        ["/"] = """<a href="/luoghi">Luoghi</a><a href="/eventi">Eventi</a>""",
        ["/luoghi"] = """<a href="/luoghi/municipio">Municipio</a>""",
        ["/eventi"] = "<p>Non ci sono eventi</p>",
    };

    [Fact]
    public async Task The_home_page_is_opened_only_to_find_them()
    {
        var (first, asked) = await Visit(Pages);
        Assert.Equal(["/", "/luoghi", "/eventi"], asked);
        Assert.Equal(["B04 found 1", "B07 empty 0"], first.Select(p => $"{p.Dataset} {p.Outcome} {p.Items}"));

        var file = ServicePageReader.Merge(new ServiceFile(), first);
        Assert.Empty((await Visit(Pages, file, Now.AddDays(20))).Pages);
        Assert.Equal(["/luoghi", "/eventi"], (await Visit(Pages, file, Now.AddDays(40))).Asked);
    }

    [Fact]
    public async Task From_a_page_with_a_few_of_each_it_goes_on_to_the_whole_list()
    {
        var pages = new Dictionary<string, string>
        {
            ["/"] = """<a href="/vivere">Luoghi</a><a href="/vivere">Eventi</a>""",
            ["/vivere"] = """<a href="/vivere/luoghi/torre">Torre</a><a href="/vivere/luoghi">Vedi altri</a><a href="/vivere/eventi/sagra">Sagra</a>""",
            ["/vivere/luoghi"] = """<a href="/vivere/luoghi/torre">Torre</a><a href="/vivere/luoghi/museo">Museo</a>""",
        };
        var (read, asked) = await Visit(pages);
        Assert.Equal(["/", "/vivere", "/vivere/luoghi"], asked);
        Assert.Equal([$"B04 {Site}vivere/luoghi 2", $"B07 {Site}vivere 1"], read.Select(p => $"{p.Dataset} {p.Url} {p.Items}"));
    }

    [Fact]
    public async Task A_failure_keeps_what_was_known_and_the_page_is_looked_for_again()
    {
        var file = ServicePageReader.Merge(new ServiceFile(), (await Visit(Pages)).Pages);
        var moved = new Dictionary<string, string> { ["/"] = """<a href="/vivere/luoghi">Luoghi</a><a href="/eventi">Eventi</a>""", ["/vivere/luoghi"] = "<p>12 luoghi trovati</p>", ["/eventi"] = Pages["/eventi"] };
        file = ServicePageReader.Merge(file, (await Visit(moved, file, Now.AddDays(40))).Pages);
        var places = file.Pages.Single(p => p.Dataset == "B04");
        Assert.Equal(("not_found", 1, "found", 1, Now), (places.Reason, places.Failures, places.Outcome, places.Items, places.ReadAt!.Value));

        var (again, asked) = await Visit(moved, file, Now.AddDays(42)); // only the one that failed
        Assert.Equal(["/", "/vivere/luoghi"], asked);
        Assert.Equal((null, 0, 12, true), (Assert.Single(again).Reason, again[0].Failures, again[0].Items, again[0].IsTotal));
    }

    [Fact]
    public async Task Robots_txt_is_respected_and_a_site_without_the_links_is_an_answer()
    {
        var closed = new Dictionary<string, string>(Pages) { ["/robots.txt"] = "User-agent: *\nDisallow: /luoghi" };
        var (pages, asked) = await Visit(closed);
        Assert.DoesNotContain("/luoghi", asked);
        Assert.Equal((null, "robots_txt"), (pages[0].Outcome, pages[0].Reason));

        Assert.All((await Visit(new() { ["/"] = "<p>Benvenuti</p>" })).Pages, p => Assert.Equal(("no_link", null), (p.Outcome, p.Reason)));
    }

    [Theory]
    [InlineData("Cimitero comunale", "cemetery")]
    [InlineData("cimitero-di-caronno", "cemetery")]
    [InlineData("Chiesa del Cimitero", null)]
    [InlineData("Ex cimitero napoleonico", null)]
    [InlineData("Biblioteche", "library")]
    [InlineData("Parcheggio Biblioteca", null)]
    [InlineData("Palazzo di Città", "town_hall")]
    [InlineData("Sede municipale", "town_hall")]
    [InlineData("Palazzo Santa Croce", null)]
    [InlineData("Municipio vecchio", null)]
    [InlineData("Isola ecologica", "recycling_centre")]
    [InlineData("Centro di raccolta della popolazione", null)] // civil protection
    [InlineData("Campo da calcio", "sports")]
    [InlineData("Ecomuseo della pietra", "museum")]
    [InlineData("Cinema Teatro Odeon", "theatre")]
    [InlineData("Parco giochi", "park")]
    [InlineData("Parco archeologico", null)]
    [InlineData("Sede Biblioteca comunale \"Angelo Alfieri\"", "library")]
    [InlineData("Sede Cimitero comunale", "cemetery")]
    [InlineData("Sede Ufficio Cimitero", null)]
    [InlineData("Sede Parco dei Monti", null)] // its offices
    public void A_place_is_known_by_how_its_name_begins(string name, string? kind) => Assert.Equal(kind, PlaceSheets.KindOf(name));

    private static string Places(string html, int? total = null, string? map = null, string path = "luoghi")
    {
        var page = new Uri(Site + path);
        return string.Join(" | ", PlaceSheets.Find(html, page, total, map is null ? null : PlaceSheets.InMap(map, page)).Select(s => $"{s.Kind} {s.Items} {s.Url[Site.Length..]}"));
    }

    [Theory]
    [InlineData("""<a href="/it/luoghi/7">Cimitero (2)</a><a href="/it/luoghi/7">Leggi di più</a><a href="/it/luoghi/8">Palazzo (1)</a>""", null, "cemetery 2 it/luoghi/7")] // the page of a kind says how many
    [InlineData("""<a href="/luoghi/3/cimitero"><img></a><a href="/luoghi/3/cimitero">Leggi di più</a><a href="/luoghi/4/torre">Torre</a>""", 2, "cemetery 1 luoghi/3/cimitero")]
    [InlineData("""<a href="/luoghi/3/cimitero">Cimitero</a>""", 9, "cemetery  luoghi/3/cimitero")] // it shows one place of nine: there can be another cemetery
    [InlineData("""<a href="Luoghi?ID=1">Cimitero nord</a><a href="Luoghi?ID=2">Cimitero sud</a>""", 2, "cemetery 2 luoghi")] // several: the list
    [InlineData("""<a href="/luoghi/a">Torre</a><a href="/tipi_luogo/biblioteca/">Biblioteca</a>""", null, "library  tipi_luogo/biblioteca/")]
    [InlineData("""<a href="/luoghi/b">Biblioteca</a><a href="/tipi_luogo/biblioteca/">Biblioteca</a>""", 1, "library 1 luoghi/b")] // one click less
    [InlineData("""<a href="https://www.altrove.it/luoghi/cimitero">Cimitero</a><a href="/novita/cimitero-chiuso">Cimitero chiuso</a>""", null, "")]
    public void The_sheets_people_look_for_are_linked(string html, int? total, string expected) => Assert.Equal(expected, Places(html, total));

    [Fact]
    public void The_map_of_the_site_has_them_all()
    {
        const string Map = "<urlset><url><loc>https://www.comune.esempio.bt.it/luoghi/</loc></url><url><loc><![CDATA[https://www.comune.esempio.bt.it/luoghi/cimitero-comunale/]]></loc></url><url><loc>https://www.comune.esempio.bt.it/luoghi/biblioteca-civica/</loc></url><url><loc>https://www.comune.esempio.bt.it/luoghi/biblioteca-ragazzi/</loc></url><url><loc>https://altrove.it/luoghi/museo/</loc></url></urlset>";
        Assert.Equal("cemetery 1 luoghi/cimitero-comunale/ | library 2 tipi_luogo/biblioteca/", Places("""<a href="/luoghi/biblioteca-civica/">Biblioteca civica</a><a href="/tipi_luogo/biblioteca/">Biblioteca</a>""", map: Map));
    }

    [Fact]
    public async Task Only_a_WordPress_site_is_asked_for_its_map()
    {
        var pages = new Dictionary<string, string>(Pages)
        {
            ["/luoghi"] = """<script src="/wp-content/x.js"></script><a href="/luoghi/municipio">Municipio</a>""",
            ["/luogo-sitemap.xml"] = $"<urlset><url><loc>{Site}luoghi/municipio</loc></url><url><loc>{Site}luoghi/cimitero</loc></url></urlset>",
        };
        var (read, asked) = await Visit(pages);
        Assert.Equal(["/", "/luoghi", "/wp-sitemap-posts-luogo-1.xml", "/luogo-sitemap.xml", "/eventi"], asked);
        Assert.Equal([new PlaceSheet("cemetery", Site + "luoghi/cimitero", 1), new PlaceSheet("town_hall", Site + "luoghi/municipio", 1)], read[0].Places);

        // A failure keeps the sheets with the rest.
        var file = ServicePageReader.Merge(new ServiceFile(), read);
        var (failed, _) = await Visit(new() { ["/"] = Pages["/"] }, file, Now.AddDays(40));
        Assert.Equal(("not_found", 2), (failed[0].Reason, failed[0].Places.Count));
    }

    [Fact]
    public void A_draft_in_the_map_is_not_a_sheet() =>
        Assert.Equal("", Places("<a href=\"/luoghi/2552-autosave-v1\">x</a>", map: $"<urlset><url><loc>{Site}luoghi/2552-autosave-v1/</loc></url></urlset>"));

    private static async Task<(string Places, List<string> Asked)> Platform(string path, string html, Dictionary<string, string> pages)
    {
        var web = new FakeWeb(pages);
        using var client = new HttpClient(web);
        var page = new Uri(Site + path);
        var found = await PlaceIndexes.FindAsync(new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero }), html, page, CancellationToken.None);
        return (found is null ? "none" : string.Join(" | ", found.Select(s => $"{s.Kind} {s.Items} {s.Url[Site.Length..]}")), web.Asked);
    }

    [Fact]
    public async Task OpenCity_gives_its_places_in_one_answer()
    {
        const string Page = """<link href="/extension/openpa_bootstrapitalia/x.css"><a href="/Vivere-il-comune/Luoghi/(view)/Biblioteche">Biblioteche</a>""";
        const string Search = "/api/opendata/v2/content/search/classes%20%5Bplace%5D%20select-fields%20%5Bmetadata.name%2Cdata.type%2Cextradata%5D%20limit%20100";
        static string Row(string name, string type, string alias) => $$"""["{{name}}",["{{type}}"],{"urlAlias":"/Vivere-il-comune/Luoghi/{{alias}}"}]""";
        string[] rows =
        [
            Row("Piazza Sant'Anna", "Museo", "Piazza"), // the type alone is often wrong
            Row("Palazzo Barbieri - Municipio", "Sede municipale", "Palazzo-Barbieri"),
            Row("Sede Cimitero comunale", "Cimitero", "Cimitero"),
            Row("Biblioteca Uno", "Biblioteca", "Uno"),
            Row("Biblioteca Due", "Biblioteca", "Due"),
            """[{"ger-DE":"Stadtmuseum","ita-IT":"Museo civico"},["Museo"],{"ita-IT":{"urlAlias":"/Vivere-il-comune/Luoghi/Museo"}}]""",
            """["Teatro senza pagina",null,null]""",
        ];
        const string Expected = "cemetery 1 Vivere-il-comune/Luoghi/Cimitero | library 2 Vivere-il-comune/Luoghi | town_hall 1 Vivere-il-comune/Luoghi/Palazzo-Barbieri | museum 1 Vivere-il-comune/Luoghi/Museo";
        var (places, asked) = await Platform("Vivere-il-comune/Luoghi", Page, new() { [Search] = $"[{string.Join(',', rows)}]" });
        Assert.Equal(Expected, places);
        Assert.Equal(Search, Assert.Single(asked));

        // A hundred rows: there may be more. Where the next do not come, the count is not known.
        var full = $"[{string.Join(',', rows.Concat(Enumerable.Range(rows.Length, 100 - rows.Length).Select(i => Row($"Chiesa {i}", "Chiesa", $"c{i}"))))}]";
        (places, asked) = await Platform("Vivere-il-comune/Luoghi", Page, new() { [Search] = full, [Search + "%20offset%20100"] = $"[{Row("Teatro", "Teatro", "Teatro")}]" });
        Assert.Equal(Expected + " | theatre 1 Vivere-il-comune/Luoghi/Teatro", places);
        Assert.Equal(2, asked.Count);
        Assert.StartsWith("cemetery  Vivere", (await Platform("Vivere-il-comune/Luoghi", Page, new() { [Search] = full })).Places);

        // Refused, or something else than places: what the page shows is used, as for the others.
        Assert.Equal("none", (await Platform("Vivere-il-comune/Luoghi", Page, [])).Places);
        Assert.Equal("none", (await Platform("Vivere-il-comune/Luoghi", Page, new() { [Search] = """{"error":"x"}""" })).Places);
        (places, asked) = await Platform("Vivere-il-comune/Luoghi", Page, new() { ["/robots.txt"] = "User-agent: *\nDisallow: /api/", [Search] = "[]" });
        Assert.Equal(("none", 0), (places, asked.Count));
    }

    [Fact]
    public async Task ComWeb_keeps_them_in_the_pages_of_culture_sport_and_sights()
    {
        const string Here = "it-it/vivere-il-comune/";
        const string Page = """
            <meta name="generator" content="ComWeb - www.epublic.it"><a href="/it-it/vivere-il-comune/scheda">Il Municipio</a>
            <a href="/it-it/vivere-il-comune/cultura">Cultura</a><a href="/it-it/vivere-il-comune/sport">Sport</a><a href="/it-it/vivere-il-comune/cosa-vedere">Cosa vedere</a><a href="/it-it/vivere-il-comune/cultura">Vedi</a>
            """;
        var pages = new Dictionary<string, string>
        {
            ["/" + Here + "cultura"] = """<p>2 luoghi trovati</p><a href="/it-it/vivere-il-comune/cultura/biblioteca-1-1-a">Biblioteca civica</a><a href="/it-it/vivere-il-comune/cultura/biblioteca-1-1-a">Leggi tutto</a><a href="/it-it/vivere-il-comune/cultura/museo-2-1-b">Museo del costume</a>""",
            ["/" + Here + "sport"] = """<a href="/it-it/vivere-il-comune/sport/campo-3-1-c">Campo da calcio</a><a href="/it-it/vivere-il-comune/sport/palestra-4-1-d">Palestra</a><a href="/it-it/vivere-il-comune/eventi/oggi">Parco in festa</a>""",
            ["/" + Here + "cosa-vedere"] = """<a href="/it-it/vivere-il-comune/cosa-vedere/museo-9-1-e">Museo del Costume</a><a href="/it-it/vivere-il-comune/cosa-vedere/palazzo-8-1-f">Palazzo comunale</a>""",
        };
        var (places, asked) = await Platform(Here + "vivere-luoghi", Page, pages);
        Assert.Equal($"library 1 {Here}cultura/biblioteca-1-1-a | town_hall 1 {Here}scheda | sports 2 {Here}sport | museum 1 {Here}cultura/museo-2-1-b", places);
        Assert.Equal(3, asked.Count);

        pages.Remove("/" + Here + "sport");
        Assert.Equal($"library  {Here}cultura/biblioteca-1-1-a | town_hall  {Here}scheda | museum  {Here}cultura/museo-2-1-b", (await Platform(Here + "vivere-luoghi", Page, pages)).Places);
        Assert.Equal("none", (await Platform("luoghi", "<a href=\"/luoghi/museo\">Museo</a>", pages)).Places);
    }

    [Theory]
    [InlineData("Vivere-il-Comune/Luoghi", true)]
    [InlineData("it-it/vivere-il-comune/vivere-luoghi", true)]
    [InlineData("vivere-il-comune/luoghi/", false)] // WordPress: read by the version before
    [InlineData("it/point-of-interests", false)]
    public void Only_the_two_platforms_are_read_once_more(string path, bool due)
    {
        ServicePage Known(string dataset) => new() { IstatCode = "110099", Dataset = dataset, Outcome = "found", Url = dataset == "B04" ? Site + path : Site + "x", ReadAt = Now, AttemptedAt = Now, ReaderVersion = dataset == "B04" ? 2 : 1 };
        var file = new ServiceFile { Pages = [Known("B03"), Known("B04"), Known("B07")] };
        Assert.Equal(due ? 1 : 0, ServicePageReader.Due([Surveyed], file, TimeSpan.FromDays(30), Now).Count);
    }

    [Fact]
    public async Task The_places_found_before_their_sheets_are_read_again_once_and_after_who_was_waiting()
    {
        var file = ServicePageReader.Merge(new ServiceFile(), (await Visit(Pages)).Pages.Select(p => p with { ReaderVersion = 1, Places = [] }).ToList());
        var (again, asked) = await Visit(Pages, file, Now.AddDays(2));
        Assert.Equal(["/luoghi"], asked); // not the events
        file = ServicePageReader.Merge(file, again);
        Assert.Equal("town_hall", Assert.Single(file.Pages.Single(p => p.Dataset == "B04").Places).Kind);
        Assert.Empty((await Visit(Pages, file, Now.AddDays(4))).Asked);

        // Not where there was no page: there is nothing to add.
        ServicePage Old(string istat, string outcome, int daysAgo) => new() { IstatCode = istat, Dataset = "B04", Outcome = outcome, Url = Site + "luoghi", ReadAt = Now.AddDays(-daysAgo), AttemptedAt = Now.AddDays(-daysAgo), ReaderVersion = 1 };
        ServicePage Other(string istat, string dataset) => new() { IstatCode = istat, Dataset = dataset, Outcome = "found", Url = Site + "x", ReadAt = Now, AttemptedAt = Now, ReaderVersion = 1 };
        string[] towns = ["110001", "110002", "110003"];
        var known = new ServiceFile { Pages = [Old("110001", "found", 1), Old("110002", "found", 60), Old("110003", "empty", 1), .. towns.SelectMany(t => new[] { Other(t, "B03"), Other(t, "B07") })] };
        Assert.Equal(["110002", "110001"], ServicePageReader.Due(towns.Select(t => new SurveyEntry { IstatCode = t, Name = t, Result = "known_platform", Website = Site, WebsiteHttpStatus = 200, SurveyedAt = Now }), known, TimeSpan.FromDays(30), Now).Select(v => v.IstatCode));
    }

    [Fact]
    public void A_site_that_does_not_open_waits_for_the_survey()
    {
        var closed = new SurveyEntry { IstatCode = "110098", Name = "Chiuso", Result = "website_unreachable", Website = Site, SurveyedAt = Now };
        var sold = new SurveyEntry { IstatCode = "110097", Name = "Venduto", Result = "no_transparency_link", Website = Site, WebsiteHttpStatus = 200, Problem = "website: it never names the municipality", SurveyedAt = Now };
        Assert.Equal(["110099"], ServicePageReader.Due([closed, sold, Surveyed], new ServiceFile(), null, Now).Select(v => v.IstatCode));
    }

    [Fact]
    public void An_empty_calendar_is_no_fault_and_an_empty_page_of_places_is()
    {
        static ServicePage Page(string dataset, string? outcome, int? items = null, bool total = false) => new() { IstatCode = "110099", Dataset = dataset, Outcome = outcome, Items = items, IsTotal = total, Url = Site + "x", AttemptedAt = Now };
        Assert.Equal(DatasetState.MayBeNone, ServiceLists.StateOf(Page("B07", "empty", 0), Today));
        Assert.Equal(DatasetState.Missing, ServiceLists.StateOf(Page("B04", "empty", 0), Today));
        Assert.Equal(DatasetState.Available, ServiceLists.StateOf(Page("B04", "found", 3), Today));
        Assert.Equal(DatasetState.SectionNotFound, ServiceLists.StateOf(Page("B04", "no_link"), Today));
        Assert.Equal(DatasetState.NotRecognised, ServiceLists.StateOf(Page("B04", "unclear"), Today));
        Assert.Equal(DatasetState.SectionUnreadable, ServiceLists.StateOf(Page("B04", null), Today));
        Assert.Null(ServiceLists.StateOf(null, Today));
        Assert.Null(ServiceLists.Says(Page("B04", "found")));
        Assert.EndsWith("12", ServiceLists.Says(Page("B04", "found", 12)));
        Assert.Equal("12", ServiceLists.Says(Page("B04", "found", 12, total: true)));
    }
}
