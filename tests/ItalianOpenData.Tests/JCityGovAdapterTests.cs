using System.Text;
using ItalianOpenData.Discovery;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Model;
using ItalianOpenData.Survey;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

public class JCityGovAdapterTests
{
    private const string Host = "https://example.trasparenza-valutazione-merito.it";

    private static Uri Section(int page) =>
        new($"{Host}/web/trasparenza/dettaglio-trasparenza?p_p_id=jcitygovmenutrasversaleleftcolumn_WAR_jcitygovalbiportlet&p_p_lifecycle=0&_jcitygovmenutrasversaleleftcolumn_WAR_jcitygovalbiportlet_current-page-parent=14361&_jcitygovmenutrasversaleleftcolumn_WAR_jcitygovalbiportlet_current-page={page}");

    // The menu as the section page carries it (excerpt).
    private const string Menu = """
        var a=[{alternateUrl:"",currentTypeMenu:"DEFAULT",header:false,idMenuItem:34502,livello:1,mainUrl:"/web/trasparenza/papca-ap/-/papca/igrid/23639",parentId:0,subMenuItem:[],title:"Storico atti"},
        {alternateUrl:"",idMenuItem:14361,livello:1,mainUrl:"",parentId:0,subMenuItem:[{alternateUrl:"",idMenuItem:14362,livello:2,mainUrl:"/web/trasparenza/papca-g/-/papca/igrid/23713",parentId:14361,title:"Indicatore di tempestività dei pagamenti"},
        {alternateUrl:"",idMenuItem:14348,livello:2,mainUrl:"/web/trasparenza/pab-s/-/pab/igrid/23730",parentId:14346,title:"Atti di concessione"},
        {alternateUrl:"",idMenuItem:14399,livello:2,mainUrl:"https://www.example.org/elsewhere",parentId:14346,title:"Esterno"}]}];
        """;

    [Fact]
    public void Finds_the_grid_of_the_section_and_never_the_albo_pretorio()
    {
        Assert.Equal($"{Host}/web/trasparenza/papca-g/-/papca/igrid/23713", JCityGovAdapter.GridUrl(Section(14362), Menu)!.AbsoluteUri);
        Assert.Equal($"{Host}/web/trasparenza/pab-s/-/pab/igrid/23730", JCityGovAdapter.GridUrl(Section(14348), Menu)!.AbsoluteUri);
        Assert.Null(JCityGovAdapter.GridUrl(Section(34502), Menu)); // papca-ap: albo pretorio
        Assert.Null(JCityGovAdapter.GridUrl(Section(14361), Menu)); // a parent with no grid
        Assert.Null(JCityGovAdapter.GridUrl(Section(14399), Menu)); // an external address
        Assert.Null(JCityGovAdapter.GridUrl(new Uri($"{Host}/web/trasparenza/trasparenza"), Menu)); // the index
    }

    [Fact]
    public void Finds_the_grid_in_the_menu_links_of_older_versions()
    {
        // Stornara: no menu data in the scripts, only in the links.
        const string html = """
            <a href="https://example.trasparenza-valutazione-merito.it/web/trasparenza/dettaglio-trasparenza?x=1&amp;current-page=12493" id="menu-item-full-header-12493" data-resource="Pianificazione e governo del territorio" data-mainurl="/web/trasparenza/papca-g/-/papca/igrid/15458" data-alternateurl="" data-idmenuitem="12493" data-idparentitem="0" data-isFoglia="true">
            <a href="#" data-mainurl="/web/trasparenza/papca-ap/-/papca/igrid/15416" data-idmenuitem="12401">
            """;
        Assert.Equal($"{Host}/web/trasparenza/papca-g/-/papca/igrid/15458", JCityGovAdapter.GridUrl(Section(12493), html)!.AbsoluteUri);
        Assert.Null(JCityGovAdapter.GridUrl(Section(12401), html)); // albo pretorio
    }

    [Fact]
    public void Root_is_the_index_whatever_page_the_survey_found()
    {
        var adapter = new JCityGovAdapter();
        Assert.Equal($"{Host}/web/trasparenza/trasparenza", adapter.Root(new Uri($"{Host}/web/trasparenza/albo-pretorio")).AbsoluteUri);
    }

    [Fact]
    public void Reads_a_publication_grid()
    {
        const string html = """
            <div>30 risultati</div><table><thead><tr><th>Tipo Atto</th><th>Oggetto</th><th>Periodo Pubblicazione</th></tr></thead><tbody>
            <tr class="master-detail-list-line master-detail-list-line-odd" data-id="4433549"> <td tabindex="0" role="cell" class="categoria text"><span class="categoria categoria_categoria">TRASPARENZA, VALUTAZIONE E MERITO</span></td> <td tabindex="0" role="cell" class="oggetto text">MISURE ORGANIZZATIVE VOLTE A GARANTIRE LA TEMPESTIVIT&Agrave; DEI PAGAMENTI (ART. 9, DECRETO LEGGE 1° LUGLIO 2009, N. 78, CONVERTITO DALLA LEGGE 3 AGOSTO 2009, N. 102). RICHIESTA DI PUBBLICAZIONE SITO WEB III° TRIMESTRE 2026. </td> <td tabindex="0" role="cell" class="periodo-pubblicazione date"> 05/10/2026 <br /> 31/12/2031 </td> <td class="actions"> <a class="master-detail-list-link-a" title="Visualizza Allegato" href="https://example.trasparenza-valutazione-merito.it/web/trasparenza/papca-g/-/papca/display/4433549?p_p_state=pop_up"><span class="badge">3</span></a> </td> </tr>
            <tr class="master-detail-list-line master-detail-list-line-even" data-id="4310847"> <td class="categoria text">TRASPARENZA</td> <td tabindex="0" role="cell" class="oggetto text">RICHIESTA DI PUBBLICAZIONE SITO WEB II° TRIMESTRE 2026.</td> <td tabindex="0" role="cell" class="periodo-pubblicazione date"> 06/07/2026 <br /> 31/12/2031 </td> <td class="actions"><a title="Apri Dettaglio" href="https://example.trasparenza-valutazione-merito.it/web/trasparenza/papca-g/-/papca/display/4310847?p_p_state=pop_up"></a></td> </tr>
            </tbody></table><span>Pagina 1 di 2</span>
            """;
        var listing = JCityGovAdapter.ReadGrid(new Uri($"{Host}/web/trasparenza/papca-g/-/papca/igrid/23713"), html);

        Assert.True(listing.Recognised);
        Assert.Equal(2, listing.Items.Count);
        var first = listing.Items[0];
        Assert.StartsWith("MISURE ORGANIZZATIVE VOLTE A GARANTIRE LA TEMPESTIVITÀ", first.Title, StringComparison.Ordinal);
        Assert.Equal(new DateOnly(2026, 10, 5), first.PublishedOn);
        Assert.Equal($"{Host}/web/trasparenza/papca-g/-/papca/display/4433549?p_p_state=pop_up", first.DocumentsKey);
        Assert.Equal("first page of 2 read (newest publications)", listing.Note);

        // The laws quoted in the subject are not the period.
        Assert.Equal("2026-Q3", TitleParser.Period(first.Title, PeriodKind.Quarter, out _)?.ToString());
    }

    [Fact]
    public void Grants_grid_keeps_the_year_and_date_only_never_people()
    {
        const string html = """
            <table><tbody>
            <tr class="master-detail-list-line master-detail-list-line-odd"> <!-- Anno beneficio --> <td tabindex="0" role="cell" class="anno-beneficio number"> 2025 </td> <td tabindex="0" role="cell" class="norma-titolo text">DETERMINA N. 1878 DEL 2025 <td class="modalita-individuazione text">CONTRIBUTO ECONOMICO CONCESSO A MARIO ROSSI</td> <td tabindex="0" role="cell" class="beneficiario text">MARIO ROSSI</td> <td tabindex="0" role="cell" class="responsabile text">Anna Bianchi</td> <td class="importo currency">€ 1.400,00</td> <td tabindex="0" role="cell" class="data-atto date"> 31/12/2025 </td> <td class="actions"> <a title="Apri Dettaglio" href="https://example.trasparenza-valutazione-merito.it/web/trasparenza/pab-s/-/pab/display/135694?p_p_state=pop_up"></a> </td> </tr>
            </tbody></table>
            """;
        var listing = JCityGovAdapter.ReadGrid(new Uri($"{Host}/web/trasparenza/pab-s/-/pab/igrid/23730"), html);

        var item = Assert.Single(listing.Items);
        Assert.Equal("Anno beneficio 2025", item.Title);
        Assert.Equal(new DateOnly(2025, 12, 31), item.PublishedOn);
        Assert.Null(item.DocumentsKey); // the act's page names people too: never opened
        Assert.DoesNotContain("ROSSI", item.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Bianchi", item.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Reads_the_files_of_a_publication()
    {
        static string Atob(string url) => Convert.ToBase64String(Encoding.UTF8.GetBytes(url));
        var download = $"{Host}/web/trasparenza/papca-g?p_p_id=jcitygovalbopubblicazioni_WAR_jcitygovalbiportlet&p_p_lifecycle=2&p_p_resource_id=downloadAllegato&_jcitygovalbopubblicazioni_WAR_jcitygovalbiportlet_id=11402531";
        var html = $"""
            <tr> <td><strong>Titolo</strong></td> <td><strong>Descrizione</strong></td> <td><strong>Scarica</strong></td> </tr>
            <tr data-chiave-allegato="3115249" data-mimetype="application/pdf"> <td tabindex="0" role="cell">TEMPESTIVIT&Agrave; 2026 3°TRIM SIGNED</td> <td>Documento principale</td> <td> <a data-title="x" onclick="window.open(atob('{Atob(download)}'), '_blank')" href="javascript:void(0)"></a> </td> </tr>
            <tr data-chiave-allegato="3115250" data-mimetype="application/vnd.ms-excel"> <td tabindex="0" role="cell">REPORT ITP Fatture </td> <td>Allegato</td> <td> <a onclick="window.open(atob('{Atob(download + "2")}'), '_blank')" href="javascript:void(0)"></a> </td> </tr>
            <tr data-chiave-allegato="3115251" data-mimetype="application/pdf"> <td>Elsewhere</td> <td></td> <td> <a onclick="window.open(atob('{Atob("https://evil.example.org/x.pdf")}'), '_blank')"></a> </td> </tr>
            """;
        var docs = JCityGovAdapter.Documents(html, new Uri($"{Host}/web/trasparenza/papca-g/-/papca/display/4433549?p_p_state=pop_up")).ToList();

        Assert.Equal(2, docs.Count); // a file on another host is not taken
        Assert.Equal(new DiscoveredDocument(download, "TEMPESTIVITÀ 2026 3°TRIM SIGNED", "PDF"), docs[0]);
        Assert.Equal("XLS", docs[1].Format);
    }

    [Fact]
    public void Unknown_page_is_not_recognised()
    {
        var listing = JCityGovAdapter.ReadGrid(new Uri($"{Host}/web/trasparenza/papca-g/-/papca/igrid/1"), "<html><body>Errore</body></html>");
        Assert.False(listing.Recognised);
    }
}

/// <summary>The whole discovery of one municipality against a fake JCityGov portal.</summary>
public class JCityGovDiscoveryTests
{
    private const string Host = "https://esempio.trasparenza-valutazione-merito.it";
    private const string Index = Host + "/web/trasparenza/trasparenza";
    private const string Detail = Host + "/web/trasparenza/dettaglio-trasparenza?p_p_id=menu&_menu_current-page-parent=14313&_menu_current-page=14319";
    private const string Grid = Host + "/web/trasparenza/papca-g/-/papca/igrid/23635";

    private sealed class FakePortal(Dictionary<string, string> pages) : HttpMessageHandler
    {
        public List<string> Requested { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Requested.Add(url);
            var response = pages.TryGetValue(url, out var html)
                ? new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(html, Encoding.UTF8, "text/html") }
                : new HttpResponseMessage(System.Net.HttpStatusCode.NotFound) { Content = new StringContent("not found") };
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }

    private static string Display(int id, string url) => $"""
        <tr data-chiave-allegato="{id}" data-mimetype="application/pdf"><td>Tassi di assenza</td><td>Documento principale</td>
        <td><a onclick="window.open(atob('{Convert.ToBase64String(Encoding.UTF8.GetBytes(url))}'), '_blank')" href="javascript:void(0)"></a></td></tr>
        """;

    [Fact]
    public async Task Reads_each_section_once_and_never_takes_the_index_for_it()
    {
        // The index repeats itself under every menu entry (hidden links), and links the section twice.
        var menu = $"""<a href="{Detail}" data-mainurl="/web/trasparenza/papca-g/-/papca/igrid/23635" data-idmenuitem="14319">Tassi di assenza</a>""";
        var pages = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Index] = $"""
                <a style="display:none;" href="{Index}">Tassi di assenza</a>
                <a href="{Detail}">Tassi di assenza</a>
                <a href="{Detail}&amp;p_p_col_id=column-2">Tassi di assenza</a>
                """,
            [Detail] = menu,
            [Detail + "&p_p_col_id=column-2"] = menu,
            [Grid] = $"""
                <table>
                <tr class="master-detail-list-line"><td class="oggetto text">TASSI DI ASSENZA II° TRIMESTRE 2026</td><td class="periodo-pubblicazione date">10/07/2026<br/>31/12/2031</td><td><a href="{Host}/web/trasparenza/papca-g/-/papca/display/2?p_p_state=pop_up"></a></td></tr>
                <tr class="master-detail-list-line"><td class="oggetto text">TASSI DI ASSENZA I° TRIMESTRE 2026</td><td class="periodo-pubblicazione date">10/04/2026<br/>31/12/2031</td><td><a href="{Host}/web/trasparenza/papca-g/-/papca/display/1?p_p_state=pop_up"></a></td></tr>
                </table>
                """,
            [Host + "/web/trasparenza/papca-g/-/papca/display/2?p_p_state=pop_up"] = Display(2, Host + "/web/trasparenza/papca-g?p_p_resource_id=downloadAllegato&_id=2"),
            [Host + "/web/trasparenza/papca-g/-/papca/display/1?p_p_state=pop_up"] = Display(1, Host + "/web/trasparenza/papca-g?p_p_resource_id=downloadAllegato&_id=1"),
        };
        var server = new FakePortal(pages);
        using var client = new HttpClient(server);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var diagnostics = new Diagnostics();
        var map = YamlMap.Parse(new StringReader("""
            version: "1"
            datasets:
              - dataset: A07
                sections: ["Personale > Tassi di assenza"]
            """), TransparencySections.FileName, diagnostics);
        var discoverer = new Discoverer(web, [new JCityGovAdapter()], TransparencySections.Parse(map!, Fixtures.Catalog())!, Fixtures.Catalog(), new DiscoveryOptions(),
            () => new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero), TextWriter.Null);
        var entry = new SurveyEntry
        {
            IstatCode = "071099",
            Name = "Esempio",
            Result = "known_platform",
            TransparencyPlatform = "maggioli-jcitygov",
            TransparencyUrl = Host + "/web/trasparenza/albo-pretorio",
        };

        var a07 = Assert.Single(Assert.Single(await discoverer.RunAsync([entry], CancellationToken.None)).Datasets);

        Assert.Equal("found", a07.Outcome);
        Assert.DoesNotContain(Index, a07.SectionUrls);
        Assert.Equal(["2026-Q2", "2026-Q1"], a07.Editions.Select(e => e.Period));
        Assert.All(a07.Editions, e => Assert.Equal(1, e.ItemCount)); // not once per address of the section
        Assert.Equal(Host + "/web/trasparenza/papca-g?p_p_resource_id=downloadAllegato&_id=1", Assert.Single(a07.Editions[1].Items.SelectMany(i => i.Documents)).Url);
        Assert.Equal(1, server.Requested.Count(u => u == Grid));
        Assert.DoesNotContain(server.Requested, u => u.Contains("albo", StringComparison.Ordinal));
    }

    [Fact]
    public void A_grid_linked_by_newer_menus_is_its_own_section()
    {
        var grid = new Uri($"{Host}/web/trasparenza/papca-g/-/papca/igrid/1224563");
        Assert.Equal(grid, JCityGovAdapter.GridUrl(grid, "<html></html>"));
        Assert.Null(JCityGovAdapter.GridUrl(new Uri($"{Host}/web/trasparenza/papca-ap/-/papca/igrid/1"), "<html></html>")); // albo pretorio
    }

    [Fact]
    public void Of_a_job_competition_only_the_files_of_the_call_are_read()
    {
        static string Row(string kind, string files, string note = "") => $"""<tr> <th tabindex="0" role="cell" scope="row" class="row-albi-soggetto-header " >{kind}</th> <td class="row-albi-soggetto-column-allegati" ><ul>{files}</ul></td><td>{note}</td></tr>""";
        static string File(string name, int id) => $"""<li> <span>{name}</span>&nbsp; <a title="download allegato firmato" href="{Host}/web/trasparenza/pas?p_p_resource_id=downloadAllegato&amp;s=true&amp;id={id}"><img/></a> <a title="download allegato" href="{Host}/web/trasparenza/pas?p_p_resource_id=downloadAllegato&amp;s=false&amp;id={id}"><img/></a> <hr> </li>""";
        var grid = new Uri(Host + "/web/trasparenza/pas/-/pas/igrid/25219");

        var listing = JCityGovAdapter.ReadGrid(grid, $"""
            <table class="table-albi-soggetto table table-bordered" role="table"><thead><tr><th><div> SETTORE TECNICO - Bando chiuso il 18/11/2026 </div></th></tr></thead><tbody><tr><td>
            <table class="table table-bordered table-soggetto"><tbody>{Row("Oggetto", "", "Bando di concorso per un istruttore")}{Row("Bando", File("Bando di concorso", 1))}{Row("Esiti ovvero la graduatoria", File("Persone", 2))}</tbody></table>
            """);

        var call = Assert.Single(listing.Items);
        Assert.Equal(("Bando di concorso per un istruttore", (DateOnly?)null, new DateOnly(2026, 11, 18)), (call.Title, call.PublishedOn, call.ClosesOn));
        Assert.Equal(new DiscoveredDocument(Host + "/web/trasparenza/pas?p_p_resource_id=downloadAllegato&s=false&id=1", "Bando di concorso", null), Assert.Single(call.Documents));
        Assert.False(JCityGovAdapter.ReadGrid(grid, "<html></html>").Recognised);

        static string Table(string rows) => $"""<div id="x_bodyContainerSogg"><table class="table-albi-soggetto table table-bordered"><thead></thead><tbody>{rows}</tbody></table></div>""";
        var none = JCityGovAdapter.ReadGrid(grid, Table(Row("Oggetto", "", "Nessun concorso pubblicato in questo momento") + Row("Bando", "")));
        Assert.True(none.Recognised);
        Assert.Empty(none.Items);
        Assert.False(JCityGovAdapter.ReadGrid(grid, Table(Row("Oggetto", "", "Incarico") + Row("Curriculum", File("Persona", 3)))).Recognised); // people, not calls
    }

    private static string Card(string title, params (string Label, string Cell)[] rows) => $"""
        <table class="table-albi-soggetto table table-bordered" role="table"><thead><tr><th class="table-albi-soggetto-header"><div>{title}</div></th></tr></thead><tbody><tr><td><table><tbody>
        {string.Concat(rows.Select(r => $"""<tr><th scope="row" class="row-albi-soggetto-header " >{r.Label}</th><td>{r.Cell}</td></tr>"""))}
        </tbody></table></td></tr></tbody></table>
        """;

    private static SectionListing ReadCards(params string[] cards) =>
        JCityGovAdapter.ReadGrid(new Uri(Host + "/web/trasparenza/pas/-/pas/igrid/10248"), $"""<div id="x_bodyContainerSogg">{string.Concat(cards)}</div>""");

    [Theory]
    [InlineData("Nessun soggetto presente", true)]
    [InlineData("Nessun bando presente", true)]
    [InlineData("Servizio non disponibile", false)]
    public void A_page_of_cards_without_any_is_an_empty_section(string says, bool recognised)
    {
        var listing = JCityGovAdapter.ReadGrid(new Uri(Host + "/web/trasparenza/pas/-/pas/igrid/10248"), $"""<div class="alert alert-info" style="text-align: center;">{says}</div>""");

        Assert.Equal(recognised, listing.Recognised);
        Assert.Empty(listing.Items);
    }

    [Fact]
    public void The_cards_of_companies_are_counted_and_never_named()
    {
        var listing = ReadCards(
            Card("Acqua S.r.l.", ("Ragione sociale (ragione sociale)", "Acqua"), ("Risultati di bilancio degli ultimi tre esercizi", "ANNO 2024: 10.187.210€; ANNO 2023: 2029,50"), ("Incarichi di amministratore della società", "Rossi Mario")),
            Card("ROSSI MARIO", ("Ragione sociale (ragione sociale)", ""), ("Risultati di bilancio degli ultimi tre esercizi", "")));

        var item = Assert.Single(listing.Items);
        Assert.Equal("Schede degli enti controllati e delle società partecipate: 2, bilanci fino al 2024", item.Title);
        Assert.Equal(new DiscoveredDocument(Host + "/web/trasparenza/pas/-/pas/igrid/10248", item.Title, "HTML"), Assert.Single(item.Documents));
        Assert.Equal("2024", TitleParser.Period(item.Title, ItalianOpenData.Model.PeriodKind.Year, out _).ToString());
        Assert.Equal("Schede degli enti controllati e delle società partecipate: 1", ReadCards(Card("Acqua S.r.l.", ("Ragione sociale", "Acqua"))).Items[0].Title);
    }

    [Fact]
    public void The_offices_are_counted_and_the_cards_of_people_are_not_read()
    {
        Assert.Equal("Articolazione degli uffici, schede: 1", Assert.Single(ReadCards(Card("Anagrafe", ("Denominazione Ufficio livello dirigenziale", "Anagrafe"), ("Nominativo", "Rossi Mario"))).Items).Title);

        var consultants = ReadCards(Card("ROSSI MARIO", ("Curriculum", ""), ("Compenso", "1.000")));
        Assert.False(consultants.Recognised);
        Assert.Empty(consultants.Items);
    }

    [Fact]
    public void The_documents_of_a_card_are_publications_without_its_title()
    {
        var file = $"""<ul><li> <span>Attestazione OIV 2025</span>&nbsp; <a href="{Host}/web/trasparenza/pas?p_p_resource_id=downloadAllegato&amp;id=7">x</a></li></ul>""";

        var item = Assert.Single(ReadCards(Card("ROSSI MARIO", ("Data di pubblicazione", "16/12/2026"), ("Documento", file))).Items);

        Assert.Equal(("Attestazione OIV 2025", new DateOnly(2026, 12, 16)), (item.Title, item.PublishedOn));
        Assert.Equal(Host + "/web/trasparenza/pas?p_p_resource_id=downloadAllegato&id=7", Assert.Single(item.Documents).Url);
    }

    [Theory]
    [InlineData("", "the menu of the portal gives no address for this section")]
    [InlineData("#", "the menu of the portal gives no address for this section")]
    [InlineData("/web/trasparenza/papca-ap/-/papca/igrid/9", null)] // the albo pretorio: an address, that we never read
    public async Task A_section_the_menu_does_not_link_says_so(string address, string? note)
    {
        using var client = new HttpClient();
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var html = $"""<a class="x" data-mainurl="{address}" data-idmenuitem="22606" tabindex="0">Organigramma</a>""";

        var listing = await new JCityGovAdapter().ReadSectionAsync(web, new Uri(Host + "/web/trasparenza/dettaglio-trasparenza?x_current-page=22606"), html, CancellationToken.None);

        Assert.Equal((false, note), (listing.Recognised, listing.Note));
    }
}
