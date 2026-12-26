using System.Text.Json;
using ItalianOpenData.Survey;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

public class PlatformCatalogTests
{
    private static (PlatformCatalog? Catalog, Diagnostics Diagnostics) Parse(string yaml)
    {
        var diagnostics = new Diagnostics();
        var map = YamlMap.Parse(new StringReader(yaml), PlatformCatalog.FileName, diagnostics);
        return (map is null ? null : PlatformCatalog.Parse(map), diagnostics);
    }

    /// <summary>The real catalog shipped in the repository.</summary>
    private static PlatformCatalog RepositoryCatalog()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, PlatformCatalog.FileName)))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var diagnostics = new Diagnostics();
        var catalog = PlatformCatalog.Load(dir.FullName, diagnostics);
        Assert.Empty(diagnostics.Items);
        return catalog!;
    }

    [Fact]
    public void Repository_catalog_is_valid()
    {
        var catalog = RepositoryCatalog();
        Assert.Contains(catalog.Platforms, p => p.Id == "halley" && p.Kind == PlatformKind.Transparency);
        Assert.Contains(catalog.Platforms, p => p.Id == "halley" && p.Kind == PlatformKind.Website);
    }

    [Theory]
    [InlineData("https://cerignola.halleyweb.it/zf/index.php/trasparenza", "halley")]
    [InlineData("https://lesina.halleyegov.it/amministrazione/trasparenza/trasparenza.html", "halley")]
    [InlineData("http://egov.hseweb.it/sgrotondo/zf/index.php/trasparenza/index/index", "halley")]
    [InlineData("https://trasparenza.parsec326.it/it/web/faeto/amministrazione-trasparente", "parsec326")]
    [InlineData("https://servizionline.hspromilaprod.hypersicapp.net/cmstroia/portale/trasparenza", "apkappa-hypersic")]
    [InlineData("https://stornara.maggiolicloud.it/atti/menu.aspx", "maggioli-sipal")]
    [InlineData("https://comunedeliceto.traspare.com/transparency", "traspare")]
    [InlineData("https://dgegovpa.it/Torremaggiore/AmministrazioneTrasparente/", "dg-egov")]
    [InlineData("https://acquaviva.soluzionipa.it/openweb/trasparenza/", "soluzionipa-openweb")]
    [InlineData("https://servizi.comune.giovinazzo.ba.it/openweb/trasparenza/", "soluzionipa-openweb")]
    [InlineData("https://retecivica.comune.sanferdinandodipuglia.bt.it/portale/trasparenza/trasparenzaamministrativa.aspx?P=6700", "apkappa-hypersic")]
    public void Recognises_transparency_portals_by_address(string url, string expected)
    {
        Assert.Equal(expected, RepositoryCatalog().DetectByLink(PlatformKind.Transparency, new Uri(url))?.Id);
    }

    [Theory]
    [InlineData("azwafni.soluzionipa.it", "soluzionipa-openweb")]
    [InlineData("ruvodipuglia.comuneweb.it", "comuneweb")]
    [InlineData("opencity02a.b-cdn.net", "opencity")]
    public void Recognises_closed_transparency_portals_by_dns(string cname, string expected)
    {
        Assert.Equal(expected, RepositoryCatalog().DetectByFingerprint(PlatformKind.Transparency, null, null, null, [cname, "192.0.2.1"])?.Id);
    }

    [Fact]
    public void Recognises_wordpress_transparency_trees_by_template_and_not_a_page_that_links_elsewhere()
    {
        var catalog = RepositoryCatalog();
        var at = new Uri("https://www.comune.x.ba.it/amministrazione-trasparente/");
        Assert.Equal("wordpress-agid", catalog.Detect(PlatformKind.Transparency, at, """<body class="page-template page-template-amministrazione-trasparente page page-id-417">""")?.Id);
        Assert.Equal("soluzionipa-openweb", catalog.Detect(PlatformKind.Transparency, at,
            """<body class="page-template-pagina_standard page-id-2239"><a href="https://servizi.comune.x.ba.it/openweb/trasparenza/">Amministrazione Trasparente</a>""")?.Id);
    }

    [Fact]
    public void Recognises_parsec_wordpress_sites_by_page_but_not_the_vendor_site_by_address()
    {
        var catalog = RepositoryCatalog();
        Assert.Null(catalog.DetectByHost(PlatformKind.Transparency, new Uri("https://www.parsec326.it/")));
        const string page = """<footer><a href="https://www.parsec326.it" title="Realizzato da Parsec 3.26">Parsec 3.26</a></footer>""";
        Assert.Equal("parsec326", catalog.Detect(PlatformKind.Transparency, new Uri("https://www.comune.x.fg.it/amministrazione-trasparente/"), page)?.Id);
    }

    [Fact]
    public void Does_not_recognise_a_plain_municipal_site_by_address()
    {
        Assert.Null(RepositoryCatalog().DetectByHost(PlatformKind.Transparency, new Uri("https://www.comune.lucera.fg.it/")));
    }

    [Fact]
    public void Recognises_halley_hosting_from_robots_and_server_header()
    {
        var catalog = RepositoryCatalog();
        const string robots = "User-agent: *\nDisallow: /\n\nUser-agent: concierge_bot\nDisallow: /assets/\n";
        Assert.Equal("halley", catalog.DetectByFingerprint(PlatformKind.Website, null, null, robots)?.Id);
        Assert.Equal("halley", catalog.DetectByFingerprint(PlatformKind.Website, null, "HGATE", null)?.Id);
        Assert.Equal("halley", catalog.DetectByFingerprint(PlatformKind.Transparency, null, "HGATE", null)?.Id);
        Assert.Null(catalog.DetectByFingerprint(PlatformKind.Website, null, "nginx", "User-agent: *\nDisallow: /\n"));
    }

    [Theory]
    [InlineData("egov.hseweb.it", "halley")]
    [InlineData("195.78.210.236", "halley")]
    [InlineData("anzanodipuglia.web.parsec326.cloud", "parsec326")]
    public void Recognises_hosting_from_dns(string answer, string expected)
    {
        Assert.Equal(expected, RepositoryCatalog().DetectByFingerprint(PlatformKind.Website, null, null, null, [answer])?.Id);
    }

    [Fact]
    public void Recognises_by_html_marker_first_match_wins()
    {
        var (catalog, diagnostics) = Parse("""
            version: "1"
            platforms:
              - id: a
                name: A
                kind: website
                adapter: none
                match_html: ['marker-a']
              - id: b
                name: B
                kind: website
                adapter: planned
                match_html: ['marker']
            """);
        Assert.Empty(diagnostics.Items);
        Assert.Equal("a", catalog!.Detect(PlatformKind.Website, null, "<p>MARKER-A</p>")?.Id);
        Assert.Equal("b", catalog.Detect(PlatformKind.Website, null, "<p>marker</p>")?.Id);
        Assert.Null(catalog.Detect(PlatformKind.Transparency, null, "<p>marker</p>"));
    }

    [Fact]
    public void Same_id_is_allowed_once_per_kind()
    {
        var (catalog, diagnostics) = Parse("""
            version: "1"
            platforms:
              - { id: x, name: X, kind: website, adapter: none, match_html: ['x'] }
              - { id: x, name: X, kind: transparency, adapter: none, match_html: ['x'] }
              - { id: x, name: X, kind: transparency, adapter: none, match_html: ['y'] }
            """);
        Assert.Null(catalog);
        Assert.Single(diagnostics.Items, d => d.Message.Contains("duplicate platform id 'x'", StringComparison.Ordinal));
    }

    [Fact]
    public void Rejects_invalid_regex_unknown_keys_and_platforms_without_markers()
    {
        var (catalog, diagnostics) = Parse("""
            version: "1"
            platforms:
              - { id: a, name: A, kind: website, adapter: none, match_host: ['(unclosed'] }
              - { id: b, name: B, kind: website, adapter: none, colour: red, match_html: ['b'] }
              - { id: c, name: C, kind: website, adapter: none }
            """);
        Assert.Null(catalog);
        Assert.Contains(diagnostics.Items, d => d.Message.Contains("invalid regular expression", StringComparison.Ordinal));
        Assert.Contains(diagnostics.Items, d => d.Message.Contains("colour", StringComparison.Ordinal));
        Assert.Contains(diagnostics.Items, d => d.Message.Contains("platform 'c' needs at least one", StringComparison.Ordinal));
    }
}

public class HtmlLinksTests
{
    private static readonly Uri Home = new("https://www.comune.example.it/");

    [Theory]
    [InlineData("www.comune.stornara.fg.it.", "https://www.comune.stornara.fg.it/")]
    [InlineData("  https://WWW.Comune.Foggia.IT/it ", "https://www.comune.foggia.it/it")]
    [InlineData("http://www.comune.carpino.fg.it", "http://www.comune.carpino.fg.it/")]
    [InlineData("www://comune.serrata.it", "https://comune.serrata.it/")]
    public void Normalizes_indicepa_addresses(string raw, string expected)
    {
        Assert.Equal(expected, HtmlLinks.NormalizeWebsite(raw)?.AbsoluteUri);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ftp://example.it")]
    public void Rejects_unusable_addresses(string? raw)
    {
        Assert.Null(HtmlLinks.NormalizeWebsite(raw));
    }

    [Fact]
    public void Upgrades_http_to_https_only()
    {
        Assert.Equal("https://a.it/x?y=1", HtmlLinks.UpgradeToHttps(new Uri("http://a.it/x?y=1")).AbsoluteUri);
        Assert.Equal("https://a.it:8443/", HtmlLinks.UpgradeToHttps(new Uri("https://a.it:8443/")).AbsoluteUri);
    }

    [Fact]
    public void Reads_anchors_with_fallback_text_and_skips_non_pages()
    {
        var links = HtmlLinks.Anchors("""
            <a href="/amministrazione-trasparente/">Amministrazione <b>Trasparente</b></a>
            <a href="https://other.it/at" title="Amm. trasparente"><img src="x.png"></a>
            <a href="javascript:void(0)">js</a><a href="mailto:a@b.it">mail</a><a href="#top">top</a>
            """, Home);
        Assert.Equal(2, links.Count);
        Assert.Equal("https://www.comune.example.it/amministrazione-trasparente/", links[0].Url.AbsoluteUri);
        Assert.Contains("Trasparente", links[0].Text, StringComparison.Ordinal);
        Assert.Equal("Amm. trasparente", links[1].Text);
    }

    [Fact]
    public void Gazzetta_amministrativa_gives_way_to_any_other_link_unless_it_is_the_current_one()
    {
        const string Old = "https://ww2.gazzettaamministrativa.it/opencms/opencms/_x";
        Uri? Find(string other, string old) => HtmlLinks.FindTransparencyLink(HtmlLinks.Anchors($"<a href='/it/page/1'>{other}</a><a href='{Old}'>{old}</a>", Home), Home);

        Assert.Equal("/it/page/1", Find("Amministrazione trasparente Dati e documenti della PA", "Amministrazione trasparente")?.AbsolutePath);
        Assert.Equal(Old, Find("Amministrazione trasparente sino al 21/01/2021", "Amministrazione trasparente dal 24/01/2021")?.AbsoluteUri);
        Assert.Equal(Old, Find("Servizi", "Amministrazione trasparente")?.AbsoluteUri);
    }

    [Theory]
    [InlineData("Amministrazione trasparente", "/web/albo/menu-trasparenza", false)]
    [InlineData("Amministrazione Trasparente", "/home/albo-atti/Amministrazione-Trasparente-dal-08.08.2024.html", false)]
    [InlineData("Albo pretorio e Amministrazione trasparente", "/amministrazione-trasparente", false)]
    [InlineData("Albo e trasparenza", "/albo_online/trasparenza", true)]
    [InlineData("Albo pretorio", "/trasparenza", true)]
    [InlineData("Amministrazione trasparente", "/web/trasparenza/albo-pretorio", true)]
    [InlineData("Atti", "/web/albo/menu-trasparenza", true)]
    [InlineData("Bandi di gara", "https://albo.example.org/esempio/contratti/", true)]
    public void The_albo_pretorio_is_told_from_the_transparency_section_near_it(string text, string path, bool albo) =>
        Assert.Equal(albo, HtmlLinks.IsAlboPretorio(new HtmlLink(text, new Uri(Home, path))));

    [Theory]
    [InlineData("Amministrazione trasparente fino al 30/06/2025", "Amministrazione trasparente dal 01/07/2025")]
    [InlineData("Amministrazione trasparente", "Amministrazione Trasparente dal 01.12.2026")]
    [InlineData("Amministrazione trasparente (archivio)", "Amministrazione trasparente del Comune, pagina principale")]
    [InlineData("Amministrazione trasparente dal 2013 al 2020", "Amministrazione Trasparente NUOVO (dal 01-01-2020)")]
    [InlineData("Amministrazione trasparente e altre informazioni", "Amministrazione trasparente")]
    [InlineData("Amministrazione trasparente sino al 21/01/2021", "Amministrazione trasparente attuale")]
    public void Of_two_transparency_links_the_current_one_is_chosen(string other, string current)
    {
        var links = HtmlLinks.Anchors($"""<a href="/old">{other}</a><a href="/now">{current}</a>""", Home);

        Assert.Equal("/now", HtmlLinks.FindTransparencyLink(links, Home)?.AbsolutePath);
    }

    [Fact]
    public void Finds_the_transparency_link_shortest_text_first_and_never_the_page_itself()
    {
        var links = HtmlLinks.Anchors("""
            <a href="/">Amministrazione trasparente</a>
            <a href="/news/1">Novità in Amministrazione trasparente: pubblicati i bilanci</a>
            <a href="/at">Amministrazione Trasparente</a>
            """, Home);
        Assert.Equal("https://www.comune.example.it/at", HtmlLinks.FindTransparencyLink(links, Home)?.AbsoluteUri);
    }

    [Fact]
    public void Falls_back_to_the_address_of_the_link()
    {
        var links = HtmlLinks.Anchors("""<a href="/x">Servizi</a><a href="/trasparenza/index">Sezione</a>""", Home);
        Assert.Equal("https://www.comune.example.it/trasparenza/index", HtmlLinks.FindTransparencyLink(links, Home)?.AbsoluteUri);
        Assert.Null(HtmlLinks.FindTransparencyLink(HtmlLinks.Anchors("""<a href="/x">Servizi</a>""", Home), Home));
    }

    [Fact]
    public void Never_takes_the_albo_pretorio_for_the_transparency_section()
    {
        // Monte Sant'Angelo: three "Leggi di più" links on the vendor's portal, the albo pretorio first.
        var links = HtmlLinks.Anchors("""
            <a href="https://x.trasparenza-valutazione-merito.it/web/trasparenza/albo-pretorio">Leggi di più</a>
            <a href="https://x.trasparenza-valutazione-merito.it/web/trasparenza/trasparenza">Leggi di più</a>
            """, Home);
        Assert.Equal("https://x.trasparenza-valutazione-merito.it/web/trasparenza/trasparenza", HtmlLinks.FindTransparencyLink(links, Home)?.AbsoluteUri);
        Assert.Null(HtmlLinks.FindTransparencyLink(HtmlLinks.Anchors("""<a href="/albo_online/trasparenza">Albo e trasparenza</a>""", Home), Home));
    }

    [Fact]
    public void Reads_generator_and_iframes()
    {
        const string html = """
            <meta name="generator" content="WordPress 7.2" />
            <iframe src="https://portal.example.com/at"></iframe>
            """;
        Assert.Equal("WordPress 7.2", HtmlLinks.Generator(html));
        Assert.Equal("https://portal.example.com/at", Assert.Single(HtmlLinks.Iframes(html, Home)).AbsoluteUri);
    }

    [Fact]
    public void Follows_an_html_redirect()
    {
        Assert.Equal("https://www.comune.example.it/sito/",
            HtmlLinks.MetaRefresh("""<meta http-equiv="refresh" content="0;URL=https://www.comune.example.it/sito/">""", Home)?.AbsoluteUri);
        Assert.Equal("https://www.comune.example.it/home",
            HtmlLinks.MetaRefresh("""<META HTTP-EQUIV='Refresh' CONTENT='5; url=/home'>""", Home)?.AbsoluteUri);
        Assert.Null(HtmlLinks.MetaRefresh("""<meta http-equiv="refresh" content="300">""", Home));
        Assert.Null(HtmlLinks.MetaRefresh("<title>Comune</title>", Home));
        Assert.Equal("http://www.example.it/", HtmlLinks.MetaRefresh("<html><body><script>window.location='http://www.example.it'</script></body></html>", Home)?.AbsoluteUri);
        Assert.Null(HtmlLinks.MetaRefresh("<html><body><script>document.cookie='a=1'; window.location='http://www.example.it'</script></body></html>", Home));
        Assert.Null(HtmlLinks.MetaRefresh("<html><body><p>Comune</p><script>window.location='http://www.example.it'</script></body></html>", Home));
    }

    [Fact]
    public void Recognises_anti_bot_challenge_pages()
    {
        Assert.True(HtmlLinks.IsBotChallenge("<html><head><title>One moment, please...</title></head></html>"));
        Assert.True(HtmlLinks.IsBotChallenge("<title>Just a moment...</title>"));
        Assert.True(HtmlLinks.IsBotChallenge("<html><title>Bot Verification</title><script>grecaptcha</script></html>"));
        Assert.True(HtmlLinks.IsBotChallenge("<title>Comune di Malcesine - Verifica in corso</title>"));
        Assert.False(HtmlLinks.IsBotChallenge("<title>Comune di Cagnano Varano</title>"));
    }

    [Fact]
    public void A_menu_link_opened_by_javascript_gives_its_data_mainurl()
    {
        // Maggioli JCityGov, newer menu (Arcore, December 2026).
        const string html = """
            <a style="display: none;" href="">Pagamenti dell'amministrazione</a>
            <a id="menu-item-header-59332" class="menu-item-header foglia" data-resource="Pagamenti dell'amministrazione - Dati sui pagamenti"
               data-mainurl="/web/trasparenza/papca-g/-/papca/igrid/1224563" data-idmenuitem="59332" onclick="return false;" href="#"><span>Dati sui pagamenti</span></a>
            <a href="#top">Torna su</a>
            """;

        var link = Assert.Single(HtmlLinks.Anchors(html, new Uri("https://arcore.trasparenza-valutazione-merito.it/web/trasparenza/trasparenza")));

        Assert.Equal("Dati sui pagamenti", link.Text);
        Assert.Equal("https://arcore.trasparenza-valutazione-merito.it/web/trasparenza/papca-g/-/papca/igrid/1224563", link.Url.AbsoluteUri);
    }
}

public class IndicePaTests
{
    [Fact]
    public void Keeps_only_municipalities_and_strips_the_prefix()
    {
        using var json = JsonDocument.Parse("""
            {"success": true, "result": {"records": [
              {"Codice_IPA": "c_c514", "Denominazione_ente": "Comune di Cerignola", "Codice_comune_ISTAT": "071020", "Sito_istituzionale": "www.comune.cerignola.fg.it"},
              {"Codice_IPA": "cia_fg4", "Denominazione_ente": "Consorzio di Igiene Ambientale Bacino Fg4", "Codice_comune_ISTAT": "071020", "Sito_istituzionale": null},
              {"Codice_IPA": "c_xxxx", "Denominazione_ente": "Comune di Nessuno", "Codice_comune_ISTAT": "", "Sito_istituzionale": null}
            ]}}
            """);
        var municipality = Assert.Single(IndicePa.Parse(json));
        Assert.Equal(new IpaMunicipality("071020", "Cerignola", "c_c514", "www.comune.cerignola.fg.it"), municipality with { TaxCode = null });
    }

    [Fact]
    public void Two_municipalities_with_the_same_code_are_two()
    {
        using var json = JsonDocument.Parse("""
            {"success": true, "result": {"records": [
              {"Codice_IPA": "c_b364", "Denominazione_ente": "Comune di Caines", "Codice_comune_ISTAT": "021073", "Sito_istituzionale": null},
              {"Codice_IPA": "c_h284", "Denominazione_ente": "Comune di Rifiano", "Codice_comune_ISTAT": "021073", "Sito_istituzionale": null},
              {"Codice_IPA": "c_new", "Denominazione_ente": "Comune di Altro", "Codice_comune_ISTAT": "021073", "Sito_istituzionale": null}
            ]}}
            """);
        var warnings = new List<string>();
        Assert.Equal([("021014", "Caines"), ("021073", "Rifiano")], IndicePa.Parse(json, warnings.Add).Select(m => (m.IstatCode, m.Name)));
        Assert.Contains("Comune di Altro (c_new)", Assert.Single(warnings), StringComparison.Ordinal); // a case nobody knows yet is not lost in silence
    }

    [Fact]
    public void Keeps_Rome_listed_as_Roma_Capitale()
    {
        using var json = JsonDocument.Parse("""
            {"success": true, "result": {"records": [
              {"Codice_IPA": "BRM2B3KM", "Denominazione_ente": "UNCEM DELEGAZIONE REGIONALE DEL LAZIO", "Codice_comune_ISTAT": "058091", "Sito_istituzionale": "www.uncem.example", "Codice_fiscale_ente": "00000000001"},
              {"Codice_IPA": "c_h501", "Denominazione_ente": "ROMA CAPITALE", "Codice_comune_ISTAT": "058091", "Sito_istituzionale": "www.comune.roma.it", "Codice_fiscale_ente": "02438750586"},
              {"Codice_IPA": "cmrc", "Denominazione_ente": "Citta' Metropolitana di Roma Capitale", "Codice_comune_ISTAT": "058091", "Sito_istituzionale": null}
            ]}}
            """);
        var rome = Assert.Single(IndicePa.Parse(json));
        Assert.Equal(new IpaMunicipality("058091", "Roma", "c_h501", "www.comune.roma.it", "02438750586"), rome);
    }

    [Fact]
    public void Keeps_municipalities_named_without_Comune_di()
    {
        using var json = JsonDocument.Parse("""
            {"success": true, "result": {"records": [
              {"Codice_IPA": "c_m397", "Denominazione_ente": "Comune Alluvioni Piovera", "Codice_comune_ISTAT": "006192", "Sito_istituzionale": null},
              {"Codice_IPA": "c_f392", "Denominazione_ente": "Montagna sulla strada del vino", "Codice_comune_ISTAT": "021053", "Sito_istituzionale": null}
            ]}}
            """);
        Assert.Equal(["Alluvioni Piovera", "Montagna sulla strada del vino"], IndicePa.Parse(json).Select(m => m.Name));
    }
}

public class DnsAnswerTests
{
    [Fact]
    public void Reads_cname_chain_and_addresses()
    {
        using var json = JsonDocument.Parse("""
            {"Status": 0, "Answer": [
              {"name": "www.comune.chieuti.fg.it.", "type": 5, "data": "egov.hseweb.it."},
              {"name": "egov.hseweb.it.", "type": 5, "data": "www.halleyweb.com."},
              {"name": "www.halleyweb.com.", "type": 1, "data": "195.78.210.236"}
            ]}
            """);
        Assert.Equal(["egov.hseweb.it", "www.halleyweb.com", "195.78.210.236"], Surveyor.ParseDnsAnswer(json));
    }

    [Fact]
    public void No_answer_is_an_empty_list()
    {
        using var json = JsonDocument.Parse("""{"Status": 3}""");
        Assert.Empty(Surveyor.ParseDnsAnswer(json));
    }

}
