using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ItalianOpenData.Loading;
using ItalianOpenData.National;
using ItalianOpenData.Scoring;
using ItalianOpenData.Site;
using ItalianOpenData.Transit;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

public class WasteCalendarTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 24);

    private static readonly NationalPlaces Places = new(
        [
            ("026006", "Breda di Piave", "Veneto"), ("026035", "Castelfranco Veneto", "Veneto"), ("026055", "Pieve di Soligo", "Veneto"), ("026096", "Pieve del Grappa", "Veneto"), ("026058", "Ponte", "Veneto"),
            ("026059", "Ponte di Piave", "Veneto"), ("026094", "Zero Branco", "Veneto"), ("029040", "Rosolina", "Veneto"), ("001001", "Barone Canavese", "Piemonte"), ("001002", "Rosolina Mare", "Piemonte"), ("017001", "Breda", "Lombardia"),
        ],
        new FormerCodes { Codes = new Dictionary<string, string>(), Names = [("Crespano", "Veneto", "026096")] },
        MunicipalityMap.Parse(Encoding.UTF8.GetBytes("""{"type":"FeatureCollection","features":[]}""")));

    private static CalendarRules Rules(string link, params string[] provinces) => new(new Regex(link), provinces, new Dictionary<string, string> { ["Godego"] = "Castelfranco Veneto", ["C.se"] = "Canavese" });

    private static (List<NationalCount> Counts, IReadOnlyCollection<string> Elsewhere) Read(CalendarRules rules, string html, DateOnly? edition = null, DateOnly? today = null) =>
        WasteCalendars.Read(rules, Encoding.UTF8.GetBytes(html), edition, today ?? Today, Places);

    [Theory]
    [InlineData("Zero Branco", "026094")]
    [InlineData("ZERO", "026094")] // the first words, when only one begins with them
    [InlineData("Pieve", null)] // two do
    [InlineData("Breda", "026006")] // the other is in another province
    [InlineData("Ponte", "026058")] // its own name comes first
    [InlineData("Ponte di Piave centro", "026059")] // the zone comes after; the longest name wins
    [InlineData("Rosolina Mare", "029040")]
    [InlineData("Crespano", "026096")] // merged
    [InlineData("Barone Canavese", null)] // not a province of this company
    [InlineData("", null)]
    public void A_name_is_looked_for_in_the_provinces_of_the_company(string name, string? istat) => Assert.Equal(istat, Places.InProvinces(name, ["026", "029"]));

    [Fact]
    public void A_page_gives_each_municipality_its_calendar_and_the_year()
    {
        const string Html = """
            <a class="x" href="/files/4_Breda_2026.pdf">Scarica</a> <a href='/files/9_Breda_2027.pdf'>Anteprima</a> <a href="/files/4_Breda_2026.pdf"><img alt=""></a>
            <!-- <a href="/files/5_Zero_2026.pdf">Scarica</a> -->
            <a href="/files/6_Castelfranco_CS_2026.pdf">Centro</a><a href="/files/7_Castelfranco_FCS_2026.pdf">Fuori</a>
            <a href="/files/8_Rosolina_2025.pdf">Vecchio</a><a href="/files/10_Altrove_2026.pdf">Altrove</a><a href="/files/modulo_2026.pdf">Modulo</a>
            """;
        var (counts, elsewhere) = Read(Rules(@"^/files/(?<code>\d+_(?<name>[^/_]+(?:_F?CS)?)_(?<year>\d{4})\.pdf)", "026", "029"), Html);

        Assert.Equal(["Altrove", "Castelfranco CS", "Castelfranco FCS"], elsewhere.Order(StringComparer.Ordinal)); // "Castelfranco CS" is neither a name with a zone nor the first words of one
        Assert.Equal(
            [
                new NationalCount("026006", "calendar", 1, new DateOnly(2026, 12, 31), "4_Breda_2026.pdf"), // the one good today, not the one of next year
                new NationalCount("029040", "calendar", 1, new DateOnly(2025, 12, 31), "8_Rosolina_2025.pdf"),
            ],
            counts);

        // Two calendars of a town: none of them is the one of who asks, so nothing leads to one.
        (counts, _) = Read(Rules(@"^/files/(?<code>\d+_(?<name>[^/_]+)(?:_F?CS)?_(?<year>\d{4})\.pdf)", "026"), Html);
        Assert.Contains(new NationalCount("026035", "calendar", 2, new DateOnly(2026, 12, 31)), counts);
    }

    [Fact]
    public void The_choices_of_a_list_are_read_as_links()
    {
        const string Html = """<select><option value="">Seleziona<option value="/comuni/breda/">Breda di Piave</option><option selected value="/comuni/zero/">Zero Branco</select><a href="/comuni/barone-c-se/">Barone C.se</a><a href="/comuni/x y/">Godego</a>""";
        var (counts, elsewhere) = Read(Rules("^/comuni/(?<code>[^/]+)/ (?<name>.+)$", "026", "001"), Html, new DateOnly(2027, 12, 31));
        Assert.Empty(elsewhere);
        Assert.Equal([("001001", "barone-c-se"), ("026006", "breda"), ("026035", "x%20y"), ("026094", "zero")], counts.Select(c => (c.IstatCode, c.Code!)));
        Assert.All(counts, c => Assert.Equal(new DateOnly(2027, 12, 31), c.Edition)); // the year of the page, when the links have none
        Assert.All(Read(Rules("^/comuni/(?<code>[^/]+)/ (?<name>.+)$", "026", "001"), Html).Counts, c => Assert.Null(c.Edition));
    }

    [Fact]
    public void The_year_good_today_comes_first()
    {
        Assert.Equal(2026, WasteCalendars.Best([2027, 2025, 2026], 2026));
        Assert.Equal(2027, WasteCalendars.Best([2027, 2025, 2024], 2026));
        Assert.Equal(2025, WasteCalendars.Best([2024, 2025], 2026));
        Assert.Null(WasteCalendars.Best([], 2026));
        var calendar = new NationalCount("026006", "calendar", 1, new DateOnly(2026, 12, 31));
        Assert.False(WasteCalendars.IsOver(calendar, new DateOnly(2027, 1, 31)));
        Assert.True(WasteCalendars.IsOver(calendar, new DateOnly(2027, 2, 1)));
        Assert.False(WasteCalendars.IsOver(calendar with { Edition = null }, new DateOnly(2030, 1, 1)));
    }

    private const string Map = """
        <?xml version="1.0"?><urlset><url><loc>https://company.example/veneto/breda-di-piave/</loc></url><url><loc> https://company.example/veneto/zero-branco/ </loc></url>
        <url><loc>https://company.example/veneto/ponte/ponte-alta/</loc></url><url><loc>https://company.example/veneto/ponte/ponte-bassa/</loc></url></urlset>
        """;

    private const string Others = """
        <urlset><url><loc>https://company.example/breda-di-piave/</loc></url><url><loc>https://company.example/ponte-alta/</loc></url><url><loc>https://company.example/rosolina/</loc></url>
        <url><loc>https://company.example/avvisi/zero-branco/ingombranti/</loc></url><url><loc>https://company.example/avvisi/zero-branco/festivo/</loc></url></urlset>
        """;

    [Fact]
    public void The_map_of_a_site_says_who_has_a_page_and_what_it_speaks_of()
    {
        var rules = Rules("example/(?<code>veneto/(?:[a-z-]+/)?(?<name>[a-z-]+))/ ", "026", "029") with
        {
            Sections = [new("recycling_centre", "#centre", new("example/(?<name>[a-z-]+)/ ")), new("waste_notices", "#notices", new("example/avvisi/(?<name>[a-z-]+)/[^/]+/ ")) { Also = ["zero-branco", "rosolina"] }],
        };
        var (counts, elsewhere) = Read(rules, Map + Others);

        Assert.Empty(elsewhere);
        Assert.Equal(
            [
                new NationalCount("026006", "calendar", 1, null, "veneto/breda-di-piave"),
                new NationalCount("026006", "recycling_centre", 1, null, "#centre"),
                new NationalCount("026058", "calendar", 2), // a page for each zone: neither is the one of the centre
                new NationalCount("026094", "calendar", 1, null, "veneto/zero-branco"),
                new NationalCount("026094", "waste_notices", 1, null, "#notices"), // once, however many they are
            ],
            counts); // and nothing for who has a centre but no page

        (counts, _) = Read(rules with { Without = ["zero-branco"] }, Map + Others);
        Assert.Equal(["waste_notices", "waste_page"], counts.Where(c => c.IstatCode == "026094").Select(c => c.Kind));
    }

    // ---- The catalog ----

    private const string Entry = """
        version: "0.1"
        sources: []
        calendars:
          - id: calendar-company
            address: https://company.example/calendars-{version}/
            version_page: https://company.example/
            version_pattern: '/calendars-(\d{4})/'
            link_pattern: '/files/(?<code>[^/]+\.pdf) (?<name>.+)$'
            municipality_page: https://company.example/files/{code}
            provinces: ['026']
            names:
              Godego: Castello di Godego
            publisher: Company
            landing_page: https://company.example/
        """;

    private static (NationalCatalog? Catalog, Diagnostics Problems) Parse(string yaml)
    {
        var diagnostics = new Diagnostics();
        var catalog = RepositoryLoader.LoadCatalog(RepoPaths.FindRoot(AppContext.BaseDirectory)!, new Diagnostics())!;
        return (NationalCatalog.Parse(YamlMap.Parse(new StringReader(yaml), "national-sources.yaml", diagnostics)!, catalog), diagnostics);
    }

    [Fact]
    public void The_catalog_says_how_to_read_each_page()
    {
        var source = Assert.Single(Parse(Entry).Catalog!.Sources);
        Assert.Equal(("calendar-company", "B03", NationalReader.Calendars, "Calendario della raccolta dei rifiuti"), (source.Id, source.Dataset, source.Reader, source.TitleIt));
        Assert.Equal("026", Assert.Single(source.Calendars!.Provinces));
        Assert.Equal("Castello di Godego", source.Calendars.Names["Godego"]);
    }

    [Theory]
    [InlineData("(?<name>", "(?<town>", "a group named 'name'")]
    [InlineData("(?<code>", "(?:", "go together")]
    [InlineData("['026']", "['TV']", "three digits")]
    [InlineData("(?<name>.+)$", "(?<name>.+", "invalid regular expression")]
    public void A_wrong_entry_is_refused(string from, string to, string problem)
    {
        var (catalog, problems) = Parse(Entry.Replace(from, to, StringComparison.Ordinal));
        Assert.Null(catalog);
        Assert.Contains(problems.Items, i => i.Message.Contains(problem, StringComparison.Ordinal));
    }

    private const string Parts = """
            more_pages: [https://company.example/more.xml]
            sections:
              - { kind: recycling_centre, anchor: '#centre', link_pattern: 'example/(?<name>[a-z-]+)/ ' }
              - { kind: waste_notices, anchor: '#notices', link_pattern: 'example/avvisi/(?<name>[a-z-]+)/' }
        """;

    private static readonly string WithParts = """
        version: "0.1"
        sources: []
        calendars:
          - id: calendar-company
            address: https://company.example/map.xml
            link_pattern: 'example/(?<code>veneto/(?:[a-z-]+/)?(?<name>[a-z-]+))/ '
            municipality_page: https://company.example/{code}/#calendar
            provinces: ['026']
            publisher: Company
            landing_page: https://company.example/

        """ + Parts;

    [Fact]
    public void The_catalog_names_the_parts_of_a_page()
    {
        var (catalog, problems) = Parse(WithParts);
        Assert.Empty(problems.Items.Select(i => i.Message));
        var rules = Assert.Single(catalog!.Sources).Calendars!;
        Assert.Equal("https://company.example/more.xml", Assert.Single(rules.MorePages).AbsoluteUri);
        Assert.Equal([("recycling_centre", "#centre"), ("waste_notices", "#notices")], rules.Sections.Select(s => (s.Kind, s.Anchor)));
    }

    [Theory]
    [InlineData("kind: waste_notices", "kind: news", "is not one of")]
    [InlineData("'#notices'", "'notices'", "does not begin with #")]
    [InlineData("avvisi/(?<name>", "avvisi/(?<town>", "a group named 'name'")]
    [InlineData("[https://company.example/more.xml]", "[more.xml]", "is not a web address")]
    public void A_wrong_part_is_refused(string from, string to, string problem)
    {
        var (catalog, problems) = Parse(WithParts.Replace(from, to, StringComparison.Ordinal));
        Assert.Null(catalog);
        Assert.Contains(problems.Items, i => i.Message.Contains(problem, StringComparison.Ordinal));
    }

    // ---- The reading ----

    [Fact]
    public async Task Pages_that_go_together_are_read_together_or_not_at_all()
    {
        var pages = new Dictionary<string, string> { ["https://company.example/robots.txt"] = "User-agent: *\nAllow: /\n", ["https://company.example/map.xml"] = Map, ["https://company.example/more.xml"] = Others };
        var source = Parse(WithParts).Catalog!.Sources[0];
        using var client = new HttpClient(new Handler(pages));
        async Task<NationalSourceState> Run(NationalFile known) => Assert.Single(await new NationalIndexer(new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero }), () => Task.FromResult<NationalPlaces?>(Places), () => Now, TextWriter.Null).RunAsync([source], known, () => false, CancellationToken.None));

        var state = await Run(new NationalFile());
        Assert.Equal("https://company.example/", state.LandingPage);
        Assert.Equal((null, 3, 0, 5), (state.Problem, state.ItemCount, state.ItemsElsewhere, state.Municipalities.Count));

        pages.Remove("https://company.example/more.xml");
        state = await Run(new NationalFile { Sources = [state] });
        Assert.NotNull(state.Problem);
        Assert.Equal(5, state.Municipalities.Count); // what we knew stays
    }

    [Fact]
    public async Task The_page_of_this_year_is_read_every_time_it_is_due()
    {
        var pages = new Dictionary<string, string>
        {
            ["https://company.example/robots.txt"] = "User-agent: *\nAllow: /\n",
            ["https://company.example/"] = """<a href="/calendars-2027/">2027</a> <a href="/calendars-2026/">2026</a>""",
            ["https://company.example/calendars-2026/"] = """<a href="/files/a.pdf">Breda di Piave</a><a href="/files/b.pdf">Zero Branco</a><a href="/files/c.pdf">Lontano</a>""",
            ["https://company.example/calendars-2027/"] = """<a href="/files/d.pdf">Breda di Piave</a><a href="/files/e.pdf">Zero Branco</a>""",
        };
        var source = Parse(Entry).Catalog!.Sources[0];
        using var client = new HttpClient(new Handler(pages));
        var (now, log) = (Now, new StringWriter());
        async Task<NationalSourceState> Run(NationalFile known) => Assert.Single(await new NationalIndexer(new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero }), () => Task.FromResult<NationalPlaces?>(Places), () => now, log).RunAsync([source], known, () => false, CancellationToken.None));

        var state = await Run(new NationalFile());
        Assert.Equal(("https://company.example/calendars-2026/", "https://company.example/calendars-2026/", 3, 1), (state.Address, state.LandingPage, state.ItemCount, state.ItemsElsewhere));
        Assert.Equal(["a.pdf", "b.pdf"], state.Municipalities.Select(m => m.Code));
        Assert.Contains("'Lontano'", log.ToString(), StringComparison.Ordinal);

        pages["https://company.example/calendars-2026/"] = """<a href="/files/a2.pdf">Breda di Piave</a><a href="/files/b.pdf">Zero Branco</a>""";
        state = await Run(new NationalFile { Sources = [state] });
        Assert.Equal(["a2.pdf", "b.pdf"], state.Municipalities.Select(m => m.Code));

        now = Now.AddDays(10);
        state = await Run(new NationalFile { Sources = [state] });
        Assert.Equal(["d.pdf", "e.pdf"], state.Municipalities.Select(m => m.Code));

        // A page that lost its links: what we knew stays.
        pages["https://company.example/calendars-2027/"] = "<p>Pagina in aggiornamento</p>";
        state = await Run(new NationalFile { Sources = [state] });
        Assert.Equal(("unreadable", 2), (state.Reason, state.Municipalities.Count));
    }

    // ---- The site ----

    private static SitePages.Inputs Inputs(DateOnly today, params NationalCount[] counts)
    {
        var m = new MunicipalityScore { IstatCode = "026006", Name = "Breda di Piave", Province = "Treviso", Region = "Veneto", SizeClass = "small", Datasets = [new() { Id = "B03", Category = "B", Title = "Waste calendar", Priority = "medium", Frequency = "annual", Holder = "municipality", Status = "to_verify" }] };
        var list = new NationalSourceState
        {
            Id = "calendar-company", Dataset = "B03", Title = "Waste collection calendar", TitleIt = "Calendario della raccolta dei rifiuti", Address = "https://company.example/calendars-2026/", Publisher = "Company",
            LandingPage = "https://company.example/calendars-2026/", MunicipalityPage = "https://company.example/files/{code}", AttemptedAt = Now, ReadAt = Now, Municipalities = [.. counts],
        };
        return new SitePages.Inputs(
            new ScoresFile { MethodVersion = "0.2", CatalogVersion = "0.3", GeneratedAt = Now, ReferenceDate = today, Municipalities = [m] },
            Repository: null, new Checks.StateFile(), Survey: null, Discoveries: null, Platforms: null, RepositoryUrl: null, National: new NationalFile { Sources = [list] });
    }

    private static (DatasetState State, DirectLink? Link, string Card) Show(DateOnly today, params NationalCount[] counts)
    {
        var input = Inputs(today, counts);
        var reading = input.Readings["026006"];
        var card = new StringBuilder();
        NationalLists.Card(card, input, reading);
        return (reading.States[0], NationalLists.Link(reading, "B03"), card.ToString());
    }

    [Fact]
    public void The_page_of_a_municipality_leads_to_its_calendar()
    {
        var calendar = new NationalCount("026006", "calendar", 1, new DateOnly(2026, 12, 31), "a.pdf");
        var (state, link, card) = Show(Today, calendar);
        Assert.Equal((DatasetState.Available, "https://company.example/files/a.pdf", "2026"), (state, link!.Url, link.Period));
        Assert.Contains("https://company.example/files/a.pdf", card, StringComparison.Ordinal);
        Assert.DoesNotContain("CSV", card, StringComparison.Ordinal);

        Assert.Equal(DatasetState.Expired, Show(new DateOnly(2027, 3, 1), calendar).State);

        // Several zones: the page with all of them. No year: no period.
        (state, link, card) = Show(Today, calendar with { Code = null, Count = 3, Edition = null });
        Assert.Equal((DatasetState.Available, "https://company.example/calendars-2026/", null), (state, link!.Url, link.Period));
        Assert.DoesNotContain("{code}", card, StringComparison.Ordinal);
    }

    [Fact]
    public void The_recycling_centre_and_the_notices_are_links_beside_the_calendar()
    {
        NationalCount[] counts = [new("026006", "calendar", 1, null, "a"), new("026006", "recycling_centre", 1, null, "#centre"), new("026006", "waste_notices", 1, null, "#notices")];
        var (state, link, card) = Show(Today, counts);
        Assert.Equal((DatasetState.Available, "https://company.example/files/a"), (state, link!.Url));
        Assert.Contains("https://company.example/files/a#centre", card, StringComparison.Ordinal);
        Assert.Contains("https://company.example/files/a#notices", card, StringComparison.Ordinal);

        var input = Inputs(Today, counts);
        var source = NationalLists.AsSource(NationalLists.Of(input.Readings["026006"], "B03").Single(), input.Readings["026006"].Score, Today);
        Assert.Equal(["page", "place", "notices", "list"], source.Links.Select(l => l.Kind));
        Assert.Equal("recycling_centre", source.Links[1].Place!.Value.Kind);
    }

    [Fact]
    public void A_page_with_no_calendar_is_a_link_and_not_the_calendar()
    {
        NationalCount[] counts = [new("026006", "recycling_centre", 1, null, "#centre"), new("026006", "waste_page", 1, null, "a#calendar")];
        var (state, link, card) = Show(Today, counts);
        Assert.Equal((DatasetState.NotSearched, null), (state, link));
        Assert.Contains("https://company.example/files/a\"", card, StringComparison.Ordinal);

        var input = Inputs(Today, counts);
        Assert.Empty(Sources.Of(input, input.Readings["026006"], 0, null, null)); // the data cannot be looked up
        Assert.Contains("https://company.example/files/a#centre", card, StringComparison.Ordinal);
    }

    [Fact]
    public void Not_being_with_a_company_we_know_says_nothing()
    {
        var (state, link, card) = Show(Today, new NationalCount("026094", "calendar", 1, null, "b.pdf"));
        Assert.Equal((DatasetState.NotSearched, null), (state, link));
        Assert.DoesNotContain("Company", card, StringComparison.Ordinal);
    }

    private sealed class Handler(Dictionary<string, string> pages) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(
            pages.TryGetValue(request.RequestUri!.AbsoluteUri, out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, request.RequestUri.AbsolutePath == "/robots.txt" ? "text/plain" : "text/html"), RequestMessage = request }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request });
    }
}
