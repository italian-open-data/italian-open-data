using System.Net;
using System.Text;
using ItalianOpenData.Survey;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

/// <summary>The survey of one municipality against fake sites.</summary>
public class SurveyorTests
{
    private const string Site = "https://www.comune.esempio.bt.it/";

    private sealed class FakeWeb(Dictionary<string, string> pages) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = pages.TryGetValue(request.RequestUri!.AbsoluteUri, out var html)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(html, Encoding.UTF8, request.RequestUri.AbsolutePath == "/robots.txt" ? "text/plain" : "text/html") }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("not found") };
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }

    private static PlatformCatalog Catalog()
    {
        var map = YamlMap.Parse(new StringReader("""
            version: "1"
            platforms:
              - id: apkappa-hypersic
                name: APKAPPA Hypersic
                kind: transparency
                adapter: available
                match_html: ['/portale/trasparenza/trasparenzaamministrativa']
                match_link: ['/portale/trasparenza/trasparenzaamministrativa.aspx']
              - id: comweb
                name: ComWeb
                kind: transparency
                adapter: available
                match_html: ['/it-it/amministrazione-trasparente/bilanci/bilancio-preventivo']
              - id: isweb
                name: ISWEB
                kind: transparency
                adapter: available
                match_html: ['IsWeb, il cms', '/page/130/bilancio-preventivo-e-consuntivo']
                vendor_host: ['^(www\.)?isweb\.it$']
              - id: plone-volto
                name: Plone with Volto
                kind: transparency
                adapter: available
                match_volto: true
              - id: drupal-entity
                name: Drupal behind an Angular site
                kind: transparency
                adapter: available
                match_drupal_entity: true
            """), PlatformCatalog.FileName, new Diagnostics());
        return PlatformCatalog.Parse(map!)!;
    }

    private static async Task<SurveyEntry> Survey(Dictionary<string, string> pages, string? known = null)
    {
        using var client = new HttpClient(new FakeWeb(pages));
        var surveyor = new Surveyor(client, Catalog(), new SurveyOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero, DnsOverHttps = null, Provinces = new Dictionary<string, string> { ["110099"] = "BT" }, KnownTransparency = known is null ? [] : new Dictionary<string, Uri> { ["110099"] = new(known) } },
            () => new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero), TextWriter.Null);
        return Assert.Single(await surveyor.RunAsync([new IpaMunicipality("110099", "Esempio", "c_x", Site)], CancellationToken.None));
    }

    private sealed class AlwaysBusy : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(request.RequestUri!.AbsolutePath == "/robots.txt" ? HttpStatusCode.NotFound : HttpStatusCode.TooManyRequests) { RequestMessage = request });
    }

    [Fact]
    public async Task The_sites_of_a_provider_that_keeps_asking_to_slow_down_are_left_for_the_next_run()
    {
        using var client = new HttpClient(new AlwaysBusy());
        var providers = new Providers(new ProviderOptions { Pauses = [TimeSpan.Zero] });
        var surveyor = new Surveyor(client, Catalog(), new SurveyOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero, DnsOverHttps = null, MaxParallel = 1 },
            () => new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero), TextWriter.Null, providers);

        var entries = await surveyor.RunAsync(
            [new IpaMunicipality("110001", "Primo", "c_a", "https://primo.fornitore.it/"), new IpaMunicipality("110002", "Secondo", "c_b", "https://secondo.fornitore.it/")], CancellationToken.None);

        // Only the one that was asked has a failure to remember.
        Assert.Equal(["110001"], entries.Select(e => e.IstatCode));
    }

    /// <summary>Every connection fails.</summary>
    private sealed class Down : HttpMessageHandler
    {
        public int Requests;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Requests);
            throw new HttpRequestException(HttpRequestError.ConnectionError, "reset");
        }
    }

    [Fact]
    public async Task Of_the_many_sites_of_a_server_that_is_down_only_a_few_are_tried()
    {
        var server = new Down();
        using var client = new HttpClient(server);
        var providers = new Providers(new ProviderOptions { Resolve = _ => Task.FromResult<string?>("192.0.2.7") });
        var municipalities = Enumerable.Range(10, 30).Select(i => new IpaMunicipality($"1100{i}", "Primo", "c_a", $"https://www.sito{i}.it/")).ToList();
        var surveyor = new Surveyor(client, Catalog(), new SurveyOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero, DnsOverHttps = null },
            () => new DateTimeOffset(2026, 12, 24, 0, 0, 0, TimeSpan.Zero), TextWriter.Null, providers);

        var entries = await surveyor.RunAsync(municipalities, CancellationToken.None);

        // Three at a time until ten requests failed; the others have no failure to remember, and come first next time.
        Assert.InRange(entries.Count, 3, 8);
        Assert.InRange(server.Requests, 10, 16);
        Assert.All(municipalities.Where(m => entries.All(e => e.IstatCode != m.IstatCode)), m => Assert.True(surveyor.IsLeftAlone(m)));
    }

    /// <summary>Home pages that link one portal, whose vendor takes its time; it notes in which order the home pages were asked for.</summary>
    private sealed class SlowPortal : HttpMessageHandler
    {
        public List<string> Homes { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var (host, path) = (request.RequestUri!.Host, request.RequestUri.AbsolutePath);
            if (path == "/robots.txt")
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request };
            }

            if (host.EndsWith("lento.it", StringComparison.Ordinal))
            {
                await Task.Delay(100, cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html><body>portale</body></html>"), RequestMessage = request };
            }

            lock (Homes)
            {
                Homes.Add(host);
            }

            var portal = host.StartsWith("www.cliente", StringComparison.Ordinal) ? "https://portale.lento.it/trasparenza" : $"https://{host}/trasparenza";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"<html><body><a href=\"{portal}\">Amministrazione trasparente</a></body></html>"), RequestMessage = request };
        }
    }

    [Fact]
    public async Task The_municipalities_of_a_slow_portal_do_not_take_every_place()
    {
        var server = new SlowPortal();
        using var client = new HttpClient(server);
        var slow = Enumerable.Range(0, 8).Select(i => new IpaMunicipality($"11000{i}", "Cliente", "c_a", $"https://www.cliente{i}.it/")).ToList();
        var surveyor = new Surveyor(client, Catalog(), new SurveyOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero, DnsOverHttps = null, MaxParallel = 4, LastTransparency = slow.ToDictionary(m => m.IstatCode, _ => new Uri("https://portale.lento.it/trasparenza")) },
            () => new DateTimeOffset(2026, 12, 24, 0, 0, 0, TimeSpan.Zero), TextWriter.Null);

        var entries = await surveyor.RunAsync([.. slow, new IpaMunicipality("110020", "Altro", "c_b", "https://www.altro.it/")], CancellationToken.None);

        Assert.Equal(9, entries.Count);
        Assert.Contains("www.altro.it", server.Homes.Take(3)); // last in the list, and in the first group: two of the portal at a time
    }

    private const string Portal = "https://sol.example.net/portale/trasparenza/trasparenzaamministrativa.aspx";

    private const string MyPortal = """<html><head><title>myPortal | Comune</title></head><body><script src="/build.js"></script></body></html>""";

    [Fact]
    public async Task The_link_of_a_myportal_site_is_read_from_its_script()
    {
        var entry = await Survey(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Site] = MyPortal,
            [Site + "build.js"] = $$"""
                x={items:[{dataElement:"other-link",url:"https://old.example.net/trasparenza",label:"Amministrazione trasparente"},
                {dataElement:"other-link",url:"{{Portal}}",label:"Amministrazione Trasparente dal 01.12.2026"},{url:"/albo",label:"Albo pretorio"}]}
                """.Replace("\n", string.Empty, StringComparison.Ordinal),
            [Portal] = "<html><body>portale</body></html>",
        });

        Assert.Equal(("known_platform", "apkappa-hypersic", Portal), (entry.Result, entry.TransparencyPlatform, entry.TransparencyUrl));
    }

    [Theory]
    [InlineData("""{"@id":"https:\u002F\u002Fwww.comune.esempio.bt.it\u002Fx","@type":"Document","title":"Altro"},{"@id":"https:\u002F\u002Fwww.comune.esempio.bt.it\u002Fat","@type":"Link","remoteUrl":"PORTAL","title":"Amministrazione Trasparente"}""")]
    [InlineData("""{"text":{"data":"\u003Cli\u003E\u003Ca href=\"PORTAL\"\u003EAmministrazione trasparente (dal 9\u002F3\u002F26)\u003C\u002Fa\u003E\u003Ca href=\"https:\u002F\u002Fold.example.org\u002Ftrasparenza\"\u003EAmministrazione trasparente (fino al 8\u002F3\u002F26)\u003C\u002Fa\u003E"}}""")]
    public async Task The_link_of_a_volto_site_is_read_from_the_data_in_the_page(string data)
    {
        var entry = await Survey(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Site] = $"<html><body><a href=\"/novita\">Novità</a><script>window.__data={data.Replace("PORTAL", Portal.Replace("/", "\\u002F", StringComparison.Ordinal), StringComparison.Ordinal)};</script></body></html>",
            [Portal] = "<html><body>portale</body></html>",
        });

        Assert.Equal(("known_platform", Portal), (entry.Result, entry.TransparencyUrl));
    }

    [Theory]
    [InlineData("https://login.comune.esempio.bt.it/backend/", "known_platform")]
    [InlineData("https://elsewhere.example.org/backend/", "no_transparency_link")] // not the municipality's: not asked
    public async Task The_link_of_an_actainfo_site_is_read_from_its_public_data(string backend, string expected)
    {
        var entry = await Survey(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Site] = """<html><body><div id="root"></div><script src="/env.js"></script></body></html>""",
            [Site + "env.js"] = $$"""window.env = { AUTH_BACKEND_BASE_URL:   "{{backend}}" }""",
            [backend + "api/organization/"] = $$"""[{"id":1,"amm_trasp_link":"{{Portal}}"}]""",
            [Portal] = "<html><body>portale</body></html>",
        });

        Assert.Equal(expected, entry.Result);
    }

    [Theory]
    [InlineData("""<script src="/x/myportal/cookie/cookieconsent-myportal-init.js"></script>""", "/myportal/", "robots_blocked")]
    [InlineData("<kprt-root></kprt-root><script src=\"main.js\"></script>", "/kapi", "robots_blocked")]
    [InlineData("<kprt-root></kprt-root><script src=\"main.js\"></script>", "/other", "no_transparency_link")]
    [InlineData("<base href=\"/sito/\"><script src=\"./assets/env.js\"></script><app-root></app-root>", "/kapi", "robots_blocked")]
    public async Task A_site_whose_content_is_forbidden_is_closed_and_not_without_a_link(string body, string forbidden, string expected)
    {
        var entry = await Survey(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Site] = $"<html><body>{body}</body></html>",
            [Site + "robots.txt"] = $"User-agent: *\nDisallow: {forbidden}\n",
        });

        Assert.Equal(expected, entry.Result);
    }

    [Fact]
    public async Task A_page_with_the_archive_of_an_old_portal_is_not_on_that_portal()
    {
        var entry = await Survey(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Site] = "<html><body><a href='/at'>Amministrazione trasparente</a></body></html>",
            [Site + "at"] = $"<html><body><a href='{Portal}'>Amministrazione trasparente fino al 31/12/2020</a><a href='https://new.example.org/at'>Amministrazione trasparente dal 01/01/2021</a></body></html>",
            ["https://new.example.org/at"] = "<html><body>un altro portale</body></html>",
        });

        Assert.Equal(("unknown_platform", (string?)null), (entry.Result, entry.TransparencyPlatform));
    }

    [Theory]
    [InlineData("""{"@type":"Link","@id":"https://www.comune.esempio.it/at/x","getRemoteUrl":"https://sol.example.net/portale/trasparenza/trasparenzaamministrativa.aspx","title":"Amministrazione trasparente"}""", "apkappa-hypersic", Portal)]
    [InlineData("""{"@id":"/at/1","title":"Organizzazione"},{"@id":"/at/2","title":"Personale"},{"@id":"/at/3","title":"Performance"},{"@id":"/at/4","title":"Bilanci"},{"@id":"/at/5","title":"Opere pubbliche"}""", "plone-volto", Site + "at")]
    [InlineData("""{"@id":"/at/1","title":"Bilanci"}""", null, Site + "at")]
    public async Task A_page_made_with_volto_is_known_by_what_the_site_says_it_contains(string contents, string? platform, string address)
    {
        var entry = await Survey(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Site] = "<html><body><a href='/at'>Amministrazione trasparente</a></body></html>",
            [Site + "at"] = "<html><body><div id='main'></div><script>window.__data={};</script></body></html>",
            [Site + "++api++/at/@search?path.depth=2&b_size=300&metadata_fields=getRemoteUrl"] = "{\"items\":[" + contents + "],\"items_total\":1}",
        });

        Assert.Equal((platform, address), (entry.TransparencyPlatform, entry.TransparencyUrl));
    }

    [Fact]
    public async Task A_home_page_without_the_link_gives_way_to_the_address_reserved_to_the_municipality()
    {
        // The domain expired and somebody else bought it.
        var entry = await Survey(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Site] = "<html><body>Casino online</body></html>",
            ["https://comune.esempio.bt.it/"] = $"<html><body><a href='{Portal}'>Amministrazione trasparente</a></body></html>",
            [Portal] = "<html></html>",
        });

        Assert.Equal(("known_platform", "https://comune.esempio.bt.it/", Site), (entry.Result, entry.Website, entry.WebsiteListed));
    }

    [Theory]
    [InlineData("website: the address does not exist (DNS)", true)]
    [InlineData("website: TLS/certificate error (The remote certificate is invalid according to the validation procedure: RemoteCertificateNameMismatch)", true)]
    [InlineData("no usable website address in IndicePA", true)]
    [InlineData("website: TLS/certificate error (Unable to read data from the transport connection: Connection reset by peer.)", false)]
    [InlineData("website: HTTP 403", false)]
    [InlineData("website: anti-bot challenge page instead of content", false)]
    [InlineData("website: no answer within 25 s", false)]
    public void Another_address_is_tried_for_a_wrong_one_and_never_for_a_site_that_refuses_us(string problem, bool wrong) =>
        Assert.Equal(wrong, OfficialAddress.IsWrong(new SurveyEntry { IstatCode = "110099", Name = "Esempio", IpaCode = "c_x", Result = "website_unreachable", Problem = problem }));

    [Fact]
    public void The_reserved_address_has_the_name_and_the_province()
    {
        Assert.Equal(
            ["https://comunemondovi.it/", "https://www.comune.sanmichelemondovi.cn.it/", "https://comune.sanmichelemondovi.cn.it/", "https://www.comune.san-michele-mondovi.cn.it/", "https://comune.san-michele-mondovi.cn.it/", "http://www.comunemondovi.it/"],
            OfficialAddress.Others(new Uri("https://www.comunemondovi.it/hh/index.php"), reachable: false, "San Michele Mondovì", "CN").Select(u => u.AbsoluteUri));
        Assert.Equal(["https://comune.esempio.bt.it/"], OfficialAddress.Others(new Uri(Site), reachable: true, "Esempio", "BT").Select(u => u.AbsoluteUri));
    }

    private const string Hypersic = "https://portale.example.it/portale/trasparenza/trasparenzaamministrativa.aspx";

    private const string SomeLinks = """<a href="/a">Aree</a><a href="/b">Servizi</a><a href="/c">Novità</a><a href="/d">Eventi</a><a href="/e">Contatti</a>""";

    [Theory]
    [InlineData("""<a href="/amministrazione-trasparente/">Amministrazione trasparente</a><a href="{0}">Amministrazione trasparente del Comune</a>""")] // a page that is not there
    [InlineData("""<a href="/vuota">Amministrazione trasparente</a><a href="{0}">Amministrazione trasparente del Comune</a>""")] // a page that says nothing
    [InlineData("""<a href="/news/bussola-della-trasparenza">La Bussola</a><a href="/amministrazione-trasparente-esterna">Amministrazione trasparente (portale)</a>""")]
    public async Task When_the_first_link_leads_nowhere_the_others_of_the_home_page_are_followed(string links)
    {
        var entry = await Survey(new()
        {
            [Site] = "<title>Comune di Esempio</title>" + links.Replace("{0}", Hypersic, StringComparison.Ordinal),
            [Site + "vuota"] = "<p>Pagina in allestimento</p>",
            [Site + "news/bussola-della-trasparenza"] = "<p>Che cos'è</p>",
            [Site + "amministrazione-trasparente-esterna"] = $"""<a href="{Hypersic}">Vai</a>""",
            [Hypersic] = "<p>portale</p>",
        });
        Assert.Equal(("known_platform", "apkappa-hypersic", Hypersic, null), (entry.Result, entry.TransparencyPlatform, entry.TransparencyUrl, entry.Problem));
    }

    [Fact]
    public async Task An_archive_is_not_followed_when_the_first_link_leads_nowhere()
    {
        var entry = await Survey(new() { [Site] = $"""<title>Comune di Esempio</title><a href="/at">Amministrazione trasparente</a><a href="{Hypersic}">Amministrazione trasparente fino al 2022</a>""" });
        Assert.Equal(("unknown_platform", Site + "at"), (entry.Result, entry.TransparencyUrl));
    }

    [Fact]
    public async Task A_portal_that_forbids_programs_behind_the_municipalitys_page_is_closed_and_not_unknown()
    {
        const string portal = "https://albopretorio.example.it/esempio/AmministrazioneTrasparente/AmministrazioneTrasparente";
        var entry = await Survey(new()
        {
            [Site] = """<title>Comune di Esempio</title><a href="/at">Amministrazione trasparente</a>""",
            [Site + "at"] = $"""<a href="{portal}">Continua</a>""",
            ["https://albopretorio.example.it/robots.txt"] = "User-agent: *\nDisallow: /",
        });
        Assert.Equal(("robots_blocked", portal), (entry.Result, entry.TransparencyUrl));
    }

    [Theory]
    [InlineData("Grappoli di Sole", "no_transparency_link", null)]
    [InlineData("Grappoli di Sole, su municipiodiesempio.it", "no_transparency_link", null)]
    [InlineData("Benvenuti a ESEMPIO", "unknown_platform", Site + "trasparenza-affiliazioni")]
    public async Task A_site_that_never_names_the_municipality_is_not_its_own(string title, string result, string? url)
    {
        var entry = await Survey(new() { [Site] = $"<title>{title}</title>{SomeLinks}<a href=\"/trasparenza-affiliazioni\">Trasparenza</a>", [Site + "trasparenza-affiliazioni"] = "<p>Compensi</p>" });
        if (result == "no_transparency_link")
        {
            // The address reserved to the municipality is tried next: here nobody answers.
            Assert.Equal(OfficialAddress.PassedOn, entry.Problem);
        }

        Assert.Equal((result, url), (entry.Result, entry.TransparencyUrl));
    }

    [Theory]
    [InlineData("https://x.it/amministrazione-trasparente/altri-contenuti/pnrr", "https://x.it/amministrazione-trasparente")]
    [InlineData("https://x.it/amministrazione-trasparente/", null)]
    [InlineData("https://x.it/it/page/pnrr", null)]
    public void The_section_is_above_a_page_deep_inside_it(string page, string? section) =>
        Assert.Equal(section, HtmlLinks.SectionAbove(new Uri(page))?.AbsoluteUri);

    [Fact]
    public async Task A_page_that_only_points_to_the_portal_gives_way_to_the_portal()
    {
        var entry = await Survey(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Site] = """<html><body><a href="/novita/trasparenza-amministrativa/">Amministrazione trasparente</a></body></html>""",
            [Site + "novita/trasparenza-amministrativa/"] = """
                <html><body><main>
                <a href="https://retecivica.comune.esempio.bt.it/portale/trasparenza/trasparenzaamministrativa.aspx?P=6700">Trasparenza dal 01-02.2026</a>
                <a href="https://ww2.gazzettaamministrativa.it/opencms/esempio">Trasparenza sino al 31-01-2026</a>
                </main></body></html>
                """,
        });

        Assert.Equal("apkappa-hypersic", entry.TransparencyPlatform);
        Assert.Equal("https://retecivica.comune.esempio.bt.it/portale/trasparenza/trasparenzaamministrativa.aspx?P=6700", entry.TransparencyUrl);
    }

    [Theory]
    [InlineData("Tassi di assenza", "comweb", Site + "it-it/amministrazione-trasparente")] // its own index: the section
    [InlineData("Vai al portale", "?", "https://esempio.traspare.com/announcements")] // no index: the address in the record stays
    public async Task The_sites_own_index_wins_over_an_application_in_the_record(string third, string platform, string url)
    {
        var entry = await Survey(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Site] = """<html><body><a href="/it-it/amministrazione-trasparente">Amministrazione trasparente</a></body></html>""",
            [Site + "it-it/amministrazione-trasparente"] = $"""
                <html><body><a href="https://esempio.traspare.com/announcements">Gare</a>
                <a href="/it-it/amministrazione-trasparente/bilanci/bilancio-preventivo-e-consuntivo">Bilancio preventivo e consuntivo</a>
                <a href="/it-it/amministrazione-trasparente/personale/dotazione-organica">Dotazione organica</a>
                <a href="/it-it/amministrazione-trasparente/personale/x">{third}</a></body></html>
                """,
            ["https://esempio.traspare.com/announcements"] = "<html><body>Gare</body></html>",
        }, known: "https://esempio.traspare.com/announcements");

        Assert.Equal((platform, url), (entry.TransparencyPlatform ?? "?", entry.TransparencyUrl));
    }

    [Theory]
    [InlineData("https://trasparenza.comune.esempio.bt.it/")]
    [InlineData(null)]
    public async Task The_vendors_site_is_never_the_section(string? portal)
    {
        const string Vendor = "https://www.isweb.it/pagina83_amministrazione-trasparente-a-riuso.html";
        var pages = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Site] = $"""<html><body>{(portal is null ? "" : $"<a href='{portal}'>Amministrazione trasparente</a>")}<a href="{Vendor}">Amministrazione trasparente a riuso</a></body></html>""",
            [Vendor] = "<html>IsWeb, il cms per siti accessibili</html>",
            ["https://trasparenza.comune.esempio.bt.it/"] = """<html><body><a href="/page/130/bilancio-preventivo-e-consuntivo.html">Bilancio</a></body></html>""",
        };

        var entry = await Survey(pages, known: Vendor);

        Assert.Equal((portal, portal is null ? null : "isweb"), (entry.TransparencyUrl, entry.TransparencyPlatform));
    }

    [Fact]
    public async Task Follows_the_html_redirect_of_a_home_page_and_says_when_it_is_built_by_javascript()
    {
        var entry = await Survey(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Site] = """<html><head><meta http-equiv="refresh" content="0;URL=https://www.comune.esempio.bt.it/sito/"></head><body></body></html>""",
            [Site + "sito/"] = """<!doctype html><html><head><base href="/sito/"><script src="./assets/env.js"></script></head><body><app-root></app-root></body></html>""",
        });

        Assert.Equal(Site + "sito/", entry.Website);
        Assert.Equal("no_transparency_link", entry.Result);
        Assert.Contains("built by JavaScript", entry.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_label_of_a_myportal_menu_may_come_before_its_address()
    {
        var entry = await Survey(new(StringComparer.Ordinal)
        {
            [Site] = MyPortal,
            [Site + "build.js"] = $$"""x={items:[{label:"Albo",url:"/albo"},{label:"Amministrazione trasparente",description:"Atti",url:"{{Portal}}"},{label:"Note legali",url:"/note"}]}""",
            [Portal] = "<p>portale</p>",
        });

        Assert.Equal(("known_platform", Portal), (entry.Result, entry.TransparencyUrl));
    }

    [Theory]
    [InlineData(6, "known_platform", "drupal-entity")]
    [InlineData(2, "unknown_platform", null)]
    public async Task The_section_of_a_site_made_of_the_contents_of_a_drupal_is_found_in_its_data(int sections, string result, string? platform)
    {
        const string Shell = "<html><head><title>Comune di Esempio</title></head><body><app-root></app-root><script src=\"main.js\"></script></body></html>";
        string[] names = ["Organizzazione", "Personale", "Performance", "Bilanci", "Opere pubbliche", "Enti controllati"];
        var list = string.Join(",", names.Take(sections).Select(n => $$"""{"title":"{{n}}","path":{"alias":"/{{n.Replace(' ', '-')}}"} }"""));
        var entry = await Survey(new(StringComparer.Ordinal)
        {
            [Site] = Shell,
            [Site + "amministrazione-trasparente"] = Shell,
            [Site + "api/entity?path=/amministrazione-trasparente"] = $$"""{"data":{"title":"Amministrazione trasparente","information_partials":[{"information_loader_informazioni":[{{list}}]}]} }""",
        });

        Assert.Equal((result, platform, Site + "amministrazione-trasparente"), (entry.Result, entry.TransparencyPlatform, entry.TransparencyUrl));
    }

    [Theory]
    [InlineData("""<script src="_content/comunixAgid.min.js"></script><div>Comun de Mareo</div>""", Site + "Hp/AmministrazioneTrasparente")]
    [InlineData("""<map name="m"><area shape="rect" coords="1,2,3,4" href="/at" alt="Amministrazione trasparente"></map>""", Site + "at")]
    public async Task The_link_may_be_added_by_a_script_or_be_the_area_of_an_image(string body, string url)
    {
        var entry = await Survey(new(StringComparer.Ordinal) { [Site] = $"<title>Comune di Esempio</title>{body}", [url] = "<p>Sezioni</p>" });
        Assert.Equal(url, entry.TransparencyUrl);
    }

    [Theory]
    [InlineData("https://www.google.com/", "<a href='/about'>About</a>", "anti-bot")]
    [InlineData("https://notfound.municipiumapp.it/?domain=x", "<p>non raggiungibile</p>", "does not exist")]
    public async Task A_home_page_that_sends_programs_elsewhere_is_not_a_page_without_the_link(string target, string page, string problem)
    {
        var pages = new Dictionary<string, string>(StringComparer.Ordinal) { [Site] = $"""<meta http-equiv="refresh" content="0;url={target}">""", [target] = page, [Portal] = "<p>portale</p>" };

        var closed = await Survey(pages);
        Assert.Equal(("website_unreachable", Site), (closed.Result, closed.Website));
        Assert.Contains(problem, closed.Problem, StringComparison.Ordinal);

        // The portal in the record has doors of its own.
        if (problem == "anti-bot")
        {
            var known = await Survey(pages, Portal);
            Assert.Equal(("known_platform", Site, Portal), (known.Result, known.Website, known.TransparencyUrl));
        }
    }

    [Fact]
    public async Task A_gambling_site_that_kept_the_name_of_the_municipality_is_not_its_own()
    {
        const string Reserved = "https://comune.esempio.bt.it/";
        var pages = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Site] = "<title>Comune di Esempio</title>" + string.Concat(Enumerable.Repeat("<p>Il casinò di Esempio</p>", 10)),
        };
        Assert.True(OfficialAddress.IsPassedOn(await Survey(pages)));

        pages[Reserved] = $"<title>Comune di Esempio</title><a href=\"{Portal}\">Amministrazione trasparente</a>";
        pages[Portal] = "<p>portale</p>";
        Assert.Equal((Reserved, "known_platform"), ((await Survey(pages)) is var found ? found.Website : null, found.Result));
    }

    [Theory]
    [InlineData("https://nuovo.it/", "https://nuovo.it/at", "known_platform", null, "https://nuovo.it/", "https://nuovo.it/at")]
    [InlineData("https://vecchio.it/", null, "website_unreachable", "website: no answer", "https://vecchio.it/", "https://vecchio.it/at")]
    [InlineData("https://www.google.com/", "https://portale.it/", "known_platform", null, "https://vecchio.it/", "https://portale.it/")]
    [InlineData("https://www.vecchio.it/", null, "no_transparency_link", OfficialAddress.PassedOn, null, null)]
    [InlineData("https://altro.it/", null, "no_transparency_link", OfficialAddress.PassedOn, "https://vecchio.it/", "https://vecchio.it/at")]
    public void People_are_shown_the_addresses_last_found_and_never_one_that_passed_to_others(string website, string? section, string result, string? problem, string? shownWebsite, string? shownSection)
    {
        var area = new ItalianOpenData.Model.AreaRef("110", "BT", "BT");
        var record = new ItalianOpenData.Model.Municipality { IstatCode = "110099", Name = "Esempio", Province = area, Region = area, SizeClass = ItalianOpenData.Model.SizeClass.Small, Website = "https://vecchio.it/", TransparencySection = "https://vecchio.it/at", Services = new Dictionary<string, bool?>(StringComparer.Ordinal) };
        var survey = new SurveyEntry { IstatCode = "110099", Name = "Esempio", IpaCode = "c_x", Website = website, TransparencyUrl = section, Result = result, Problem = problem };

        Assert.Equal((shownWebsite, shownSection), OfficialAddress.ToShow(record, survey));

        // What people have corrected is shown at once, and gives way to the page of that site the survey opens.
        Assert.Equal(("https://giusto.it/", "https://vecchio.it/at"), OfficialAddress.ToShow(record, survey, "https://giusto.it/"));
        survey.Website = "https://www.giusto.it/home";
        survey.Result = "known_platform";
        survey.Problem = null;
        Assert.Equal("https://www.giusto.it/home", OfficialAddress.ToShow(record, survey, "https://giusto.it/").Website);
    }
}
