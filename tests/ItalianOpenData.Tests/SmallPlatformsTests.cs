using System.Net;
using System.Text;
using ItalianOpenData.Discovery;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Web;

namespace ItalianOpenData.Tests;

/// <summary>Excerpts of the portals of the smaller vendors (December 2026), with invented names.</summary>
public class SmallPlatformsTests
{
    private sealed class Pages(Dictionary<string, string> pages) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var found = pages.TryGetValue(request.RequestUri!.PathAndQuery, out var html);
            return Task.FromResult(new HttpResponseMessage(found ? HttpStatusCode.OK : HttpStatusCode.NotFound)
            {
                RequestMessage = request,
                Content = new StringContent(html ?? "", Encoding.UTF8, "text/html"),
            });
        }
    }

    private static async Task<SectionListing> Read(ITransparencyAdapter adapter, string url, string html, Dictionary<string, string>? others = null)
    {
        using var client = new HttpClient(new Pages(others ?? []));
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var listing = await adapter.ReadSectionAsync(web, new Uri(url), html, CancellationToken.None);
        await adapter.LoadDocumentsAsync(web, listing, listing.Items, CancellationToken.None);
        return listing;
    }

    // ---- ConTrasparenza ----

    private const string Ct = "https://esempio.contrasparenza.it/trasparenza/";

    private static string CtPage(string content) => $"""<html><a href="{Ct}contenuto/1/menu-2020">Menu 2020</a><nav aria-label="sei qui:" role="navigation">Trasparenza</nav>{content}<footer class="Footer"></footer></html>""";

    [Fact]
    public async Task Contrasparenza_reads_items_subsections_and_files()
    {
        var listing = await Read(new ContrasparenzaAdapter(), Ct + "generale/79/bilancio", CtPage($"""<div id="subnav"><a href="{Ct}generale/360/bilancio-preventivo">Bilancio preventivo</a></div>"""), new()
        {
            ["/trasparenza/generale/360/bilancio-preventivo"] = CtPage($"""<ul><li><a href="{Ct}contenuto/878/bilancio-2026"><b>Bilancio 2026-2028</b><p>Pubblicato il 13/04/2026 11:43 Aggiornato il 14/04/2026 11:44</p></a></li></ul>"""),
            ["/trasparenza/contenuto/878/bilancio-2026"] = CtPage("""<a href="/documenti/allegati/trasparenza/52/bilancio.pdf">bilancio</a>"""),
        });

        var item = Assert.Single(listing.Items);
        Assert.Equal(("Bilancio 2026-2028", new DateOnly(2026, 4, 13)), (item.Title, item.PublishedOn));
        Assert.Equal(("https://esempio.contrasparenza.it/documenti/allegati/trasparenza/52/bilancio.pdf", "PDF"), (item.Documents[0].Url, item.Documents[0].Format));
    }

    [Fact]
    public async Task Contrasparenza_grants_give_years_and_never_names()
    {
        var listing = await Read(new ContrasparenzaAdapter(), Ct + "generale/33/atti-di-concessione", CtPage("""
            <h2>Atti di concessione</h2><table><thead><tr><th>Nome dell'impresa o dell'ente</th><th>Data Pubblicazione</th><th></th></tr></thead>
            <tbody><tr><td>Rossi Mario</td><td>10/06/2026</td><td></td></tr><tr><td>Bianchi Anna</td><td>01/02/2025</td><td></td></tr></tbody></table>
            """));

        Assert.Equal(["Atti di concessione 2026", "Atti di concessione 2025"], listing.Items.Select(i => i.Title));
        Assert.All(listing.Items, i => Assert.Equal(Ct + "generale/33/atti-di-concessione", Assert.Single(i.Documents).Url));
    }

    // ---- DG eGov ----

    private const string Dg = "https://dgegovpa.it/Esempio/AmministrazioneTrasparente/Bilanci/BilancioPreventivoConsuntivo";

    private static string DgPage(string content) => $"<html><main style=\"x\">{content}</main><footer id=\"f\"></footer></html>";

    [Fact]
    public async Task Dg_egov_reads_files_and_details_whether_or_not_the_address_ends_in_aspx()
    {
        var listing = await Read(new DgEgovAdapter(), Dg, DgPage("""
            <table><tr><th>Data pubblicazione</th><th>Documento</th></tr><tr><td> 15/01/2026 </td><td><a class="pdf" title="Clicca per aprire il documento (Nome file: Bilancio.pdf)"
            href="/Esempio/amministrazionetrasparente/AllegatoTrasparenza.aspx?id=2466">Bilancio di previsione 2026-2028</a><div>PDF • 1,31 Mb</div></td></tr></table>
            <ul><li><a href="BilancioPreventivoConsuntivo.aspx?dettaglio=206">Anno 2025</a></li></ul>
            """), new()
        {
            ["/Esempio/AmministrazioneTrasparente/Bilanci/BilancioPreventivoConsuntivo.aspx?dettaglio=206"] =
                DgPage("""<table><tr><td>02/05/2025</td><td><a href="/Esempio/amministrazionetrasparente/AllegatoTrasparenza.aspx?id=9">Rendiconto</a><div>XLSX • 20 Kb</div></td></tr></table>"""),
        });

        Assert.Equal([("Bilancio di previsione 2026-2028", new DateOnly(2026, 1, 15), "PDF"), ("Rendiconto · Anno 2025", new DateOnly(2025, 5, 2), "XLSX")],
            listing.Items.Select(i => (i.Title, i.PublishedOn!.Value, i.Documents[0].Format!)));
    }

    // ---- Sipal ----

    private const string Si = "https://esempio.maggiolicloud.it/atti/";

    private static string SiPage(string table) => $"""<html><link href="Sipal/css/Sipal.css"><table id="dgrIncarichi">{table}</table></html>""";

    [Fact]
    public void Sipal_index_is_the_list_inside_the_page()
    {
        var links = new SipalAdapter().SectionLinks("""
            <script>var array = [{"Descrizione":"Bilanci","Tipo":"P054","Livello":"1","Disabilitato":false , "subitems": [ {"Descrizione":"Bilancio preventivo", "Elementi":17,"Tipo":"8059","Livello":"2","subitems": null}]},
            {"Descrizione":"Indicatore di tempestivit\u00E0 dei pagamenti", "Elementi":12,"Tipo":"0007","Livello":"1","subitems": null}];</script>
            """, new Uri(Si + "Menu.aspx"))!;

        Uri budgets = new(Si + "AmministrazioneTrasparente.aspx?tipo=8059&LoadFromMenu=S");
        Assert.Equal([("Bilancio preventivo", budgets), ("Bilanci", budgets), ("Bilancio preventivo e consuntivo", budgets),
            ("Indicatore di tempestività dei pagamenti", new Uri(Si + "AmministrazioneTrasparente.aspx?tipo=0007&LoadFromMenu=S"))], links);
    }

    [Theory]
    [InlineData("https://esempio.maggiolicloud.it/atti/amministrazionetrasparente.aspx?tipo=0002")]
    [InlineData("https://esempio.maggiolicloud.it/atti/Login.aspx?Sezione=D")]
    public void Sipal_starts_from_the_menu(string url) => Assert.Equal(Si + "Menu.aspx", new SipalAdapter().Root(new Uri(url)).AbsoluteUri);

    [Theory]
    [InlineData("<th>Oggetto</th><th>Allegati</th>", "<td>Assenze anno 2026</td>")]
    [InlineData("<th>Estremi Atti (od)</th><th>Oggetto (oa)</th><th>Dettagli</th>", "<td></td><td>Assenze anno 2026</td>")]
    [InlineData("<th>Periodo (od)</th><th>Dettagli</th>", "<td>Assenze anno 2026</td>")]
    public async Task Sipal_rows_have_their_files_in_a_page_of_their_own(string header, string cells)
    {
        var listing = await Read(new SipalAdapter(), Si + "AmministrazioneTrasparente.aspx?tipo=8032",
            SiPage($"""<tr>{header}</tr><tr>{cells}<td><button onclick="ShowPageInModalDialog('Dettagli','AmministrazioneTrasparenteDett.aspx?ID_INCA=79222',false);"></button></td></tr>"""), new()
            {
                ["/atti/AmministrazioneTrasparenteDett.aspx?ID_INCA=79222"] = SiPage("""<tr><th>Allegati</th><th>Note</th></tr><tr><td><a href="GetFile.aspx?ID_ALLE=Kej-Q">assenze.xlsx</a></td><td>I trimestre</td></tr>"""),
            });

        var item = Assert.Single(listing.Items);
        Assert.Equal("Assenze anno 2026", item.Title);
        Assert.Equal(new DiscoveredDocument(Si + "GetFile.aspx?ID_ALLE=Kej-Q", "I trimestre (assenze.xlsx)", "XLSX"), Assert.Single(item.Documents));
    }

    [Fact]
    public async Task Sipal_tables_with_people_give_only_years()
    {
        var grants = await Read(new SipalAdapter(), Si + "AmministrazioneTrasparente.aspx?tipo=0001",
            "<html><link href=\"Sipal/css/Sipal.css\"><table><tr><th>Nominativo</th><th>Oggetto</th><th>Data Inizio</th><th>Allegati</th></tr><tr><td>Rossi Mario</td><td>Contributo a Rossi</td><td>1/3/2026</td><td></td></tr><tr><td>Bian"); // cut: too long
        var others = await Read(new SipalAdapter(), Si + "AmministrazioneTrasparente.aspx?tipo=0003", SiPage("<tr><th>Dipendente</th><th>Allegati</th></tr><tr><td>Rossi Mario</td><td></td></tr>"));

        Assert.Equal(["Anno 2026"], grants.Items.Select(i => i.Title));
        Assert.Empty(others.Items);
    }

    // ---- PA33 ----

    [Fact]
    public async Task Pa33_lists_titles_and_dates_without_files()
    {
        const string Row = """<tr><td><time datetime="2026-11-19">19/11/2026</time></td><td><div>Indicatore III Trimestre 2026</div></td><td><button>Dettagli</button></td></tr>""";
        var listing = await Read(new Pa33Adapter(), "https://www.pa33.it/ESEMPIO/Menu/0/371",
            """<section class="menu-content-section"><a href="https://www.pa33.it/ESEMPIO/SchedeGeneriche/Lista/37/373">Indicatore</a></section><footer></footer>""", new()
            {
                ["/ESEMPIO/SchedeGeneriche/Lista/37/373"] = $"<table><tr><th>Data pubblicazione</th><th>Descrizione documento</th><th>Azioni</th></tr>{Row}</table><table><tr><th>Nominativo</th><th>Azioni</th></tr><tr><td>Rossi Mario</td><td></td></tr></table>",
            });

        var item = Assert.Single(listing.Items);
        Assert.Equal(("Indicatore III Trimestre 2026", new DateOnly(2026, 11, 19), 0), (item.Title, item.PublishedOn, item.Documents.Count));
        Assert.Contains("no address", listing.Note);
        Assert.Equal("https://www.pa33.it/ESEMPIO", new Pa33Adapter().Root(new Uri("https://www.pa33.it/(S(vbmbns0pbvue5z10))/ESEMPIO/#1_0_0")).AbsoluteUri);
    }

    // ---- OnlinePA ----

    [Fact]
    public async Task Online_pa_never_reads_the_operator()
    {
        var listing = await Read(new OnlinePaAdapter(), "https://onlinepa.info/index.php?page=moduli&mod=6&ente=209&node=205", """
            <table><tr><th>Oggetto</th><th>Allegati</th><th>Operatore</th><th>Pubblicato</th><th>Ultima Modifica</th><th>Azioni</th></tr>
            <tr><td>BILANCIO DI PREVISIONE 2026_2028</td><td>Dettagli</td><td>ROSSI Mario</td><td>2026-01-08 12:26:11</td><td>2026-01-09 12:26:11</td><td></td></tr></table>
            <table><tr><th>Aggiornamento</th><th>Valore</th><th>Allegato</th><th>Ultima Modifica</th></tr><tr><td>II TRIMESTRE</td><td>67,00</td><td></td><td>08/07/2026 14:33</td></tr></table>
            """);

        Assert.Equal([("BILANCIO DI PREVISIONE 2026_2028", 0), ("II TRIMESTRE 2026", 1)], listing.Items.Select(i => (i.Title, i.Documents.Count)));
        Assert.DoesNotContain(listing.Items, i => i.Text.Contains("ROSSI", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("IV TRIMESTRE", 2026, 1, 20, "IV TRIMESTRE 2025")]
    [InlineData("III TRIMESTRE", 2026, 9, 29, "III TRIMESTRE 2026")]
    [InlineData("ANNUALE 2025", 2026, 1, 20, "ANNUALE 2025")]
    [InlineData("ANNUALE", 2026, 1, 20, null)]
    public void Online_pa_quarters_take_the_year_of_the_update(string text, int y, int m, int d, string? expected) =>
        Assert.Equal(expected, OnlinePaAdapter.Period(text, new DateOnly(y, m, d)));

    // ---- WordPress categories outside the API ----

    [Fact]
    public void WordPress_posts_are_read_from_the_page_of_the_category()
    {
        var posts = WordPressPagesAdapter.Posts(new Uri("https://www.comune.esempio.it/trasparenza/tassi-di-assenza/"), """
            <html><header><h2><a href="/novita/festa/">Festa</a></h2></header><main>
            <h3><a href="https://www.comune.esempio.it/amm-trasparente/assenze-2026/">Assenze 2026</a></h3>
            <a href="/trasparenza/bilanci/"><h3>Bilanci</h3></a>
            <a href=https://www.comune.esempio.it/amm_trasp/assenze-2025/ class="list-item"> <div><span class="text">Assenze 2025</span></div></a>
            <p><a href="/wp-content/uploads/2024/01/assenze.xls">Assenze 2024</a></p></main><footer></footer></html>
            """);

        Assert.Equal(["Assenze 2026", "Assenze 2025", "Assenze 2024"], posts.Select(p => p.Title));
        Assert.Equal("XLS", Assert.Single(posts[2].Documents).Format);
    }

    [Fact]
    public async Task WordPress_post_named_like_the_section_is_its_index()
    {
        const string Site = "https://www.comune.esempio.it";
        var listing = await Read(new WordPressPagesAdapter(), Site + "/trasparenza/bilancio-preventivo-e-consuntivo/", $"""
            <html><body class="archive tax-trasparenza term-bilanci term-598"><main><a href={Site}/amm_trasp/bilancio-preventivo-e-consuntivo/ class="list-item"><span class="text">Bilancio preventivo e consuntivo</span></a>
            <a href={Site}/amm_trasp/riferimenti-bilancio/ class="list-item"><span class="text">Riferimenti (Bilancio preventivo e consuntivo)</span></a></main></body></html>
            """, new()
        {
            ["/wp-json/wp/v2/taxonomies"] = "{}",
            ["/wp-json/wp/v2/types"] = "{}",
            ["/amm_trasp/bilancio-preventivo-e-consuntivo/"] = """<main><a href="/amm_trasp/">Amministrazione Trasparente</a><a href="/trasparenza/altro/">Altro</a><a href="/amm_trasp/bilancio-preventivo-e-consuntivo/anno-2026/">Anno 2026</a><a href="/amm_trasp/dup-2027/">DUP 2027-2029</a></main>""",
            ["/amm_trasp/bilancio-preventivo-e-consuntivo/anno-2026/"] = """<main><a href="/wp-content/uploads/bp.pdf">Bilancio di previsione</a></main>""",
        });

        Assert.Equal(["DUP 2027-2029", "Bilancio di previsione · Anno 2026"], listing.Items.Select(i => i.Title));
    }
}
