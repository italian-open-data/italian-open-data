using System.Net;
using System.Text;
using ItalianOpenData.Discovery;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Web;

namespace ItalianOpenData.Tests;

/// <summary>Excerpts of the portals that publish as plain section pages (December 2026), with invented names.</summary>
public class SectionPagesTests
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

    private static IEnumerable<(string Title, DateOnly? On, string Url, string? Format)> Flat(SectionListing listing) =>
        listing.Items.SelectMany(i => i.Documents.Select(d => (i.Title, i.PublishedOn, d.Url, d.Format)));

    // ---- MyCity ----

    private const string Mc = "https://comune.esempio.it/amministrazione-trasparente/sezioni/";

    private static string McPage(string content) =>
        $"""<html><main><ul><a href="{Mc}9-regolamenti">Regolamenti</a><a href="{Mc}9-regolamenti/contenuti/1-menu">Menu</a></ul><h1><span>Sezione</span></h1>{content}</main><footer></footer></html>""";

    [Fact]
    public async Task MyCity_reads_subsections_and_the_files_of_each_publication()
    {
        var listing = await Read(new SectionPagesAdapter(SectionPagesAdapter.MyCity), Mc + "16-indicatore", McPage($"""<a href="{Mc}27-indicatore-tempestivita">Indicatore di tempestività</a>"""), new()
        {
            ["/amministrazione-trasparente/sezioni/27-indicatore-tempestivita"] = McPage($"""<h2><a href="{Mc}27-indicatore-tempestivita/contenuti/23-indicatore-2026"> Indicatore 2026 </a></h2>"""),
            ["/amministrazione-trasparente/sezioni/27-indicatore-tempestivita/contenuti/23-indicatore-2026"] =
                McPage("""<p>Data di pubblicazione: 24/06/2026</p><a href="https://mycity.s3.sbg.io.cloud.ovh.net/35/doc1.pdf">doc1.pdf</a>"""),
        });

        Assert.True(listing.Recognised);
        Assert.Equal(("Indicatore 2026 · Indicatore di tempestività", "https://mycity.s3.sbg.io.cloud.ovh.net/35/doc1.pdf", "PDF"),
            Assert.Single(Flat(listing).Select(f => (f.Title, f.Url, f.Format))));
    }

    [Fact]
    public async Task MyCity_publication_with_a_table_and_no_file_is_its_own_page()
    {
        var item = Mc + "27-indicatore/contenuti/23-indicatore-2026";
        var listing = await Read(new SectionPagesAdapter(SectionPagesAdapter.MyCity), Mc + "27-indicatore", McPage($"""<a href="{item}">Indicatore 2026</a>"""), new()
        {
            [new Uri(item).PathAndQuery] = McPage("<table><tr><td>I trimestre</td><td>-3,81</td></tr></table>"),
        });

        Assert.Equal((item, "HTML"), Assert.Single(Flat(listing).Select(f => (f.Url, f.Format))));
    }

    [Fact]
    public async Task MyCity_section_that_is_a_publication_is_read_as_one()
    {
        var listing = await Read(new SectionPagesAdapter(SectionPagesAdapter.MyCity), Mc + "8-beni/contenuti/33-patrimonio",
            """<main><h1> Patrimonio immobiliare </h1><a href="https://mycity.s3.sbg.io.cloud.ovh.net/7/beni.xlsx">beni.xlsx</a></main>""");

        Assert.Equal([("Patrimonio immobiliare", null, "https://mycity.s3.sbg.io.cloud.ovh.net/7/beni.xlsx", "XLSX")], Flat(listing));
    }

    [Fact]
    public async Task MyCity_publication_named_like_its_section_gives_one_publication_a_file()
    {
        var listing = await Read(new SectionPagesAdapter(SectionPagesAdapter.MyCity), Mc + "25-bilancio",
            $"""<main><h1>Bilancio preventivo e consuntivo</h1><a href="{Mc}25-bilancio/contenuti/62-bilancio">Bilancio preventivo e consuntivo</a></main>""", new()
        {
            ["/amministrazione-trasparente/sezioni/25-bilancio/contenuti/62-bilancio"] = McPage("""
                <a href="https://mycity.s3.sbg.io.cloud.ovh.net/1/a.pdf">Bilancio di previsione 2026-2028.pdf</a><a href="https://mycity.s3.sbg.io.cloud.ovh.net/2/b.pdf">Rendiconto 2025.pdf</a>
                """),
        });

        Assert.Equal(["Bilancio di previsione 2026-2028.pdf", "Rendiconto 2025.pdf"], listing.Items.Select(i => i.Title));
    }

    // ---- Comune Facile ----

    [Fact]
    public async Task Comune_facile_follows_only_the_pages_below_the_section()
    {
        const string cf = "https://www.comune.esempio.it/amministrazione-trasparente/bilanci/bilancio-preventivo/";
        var menu = """<a href="/amministrazione-trasparente/personale/tassi-di-assenza/">Tassi di assenza</a>""";
        var listing = await Read(new SectionPagesAdapter(SectionPagesAdapter.ComuneFacile), cf, $"""<main id="m">{menu}<a href="{cf}anno-2026/">Anno 2026</a></main>""", new()
        {
            ["/amministrazione-trasparente/bilanci/bilancio-preventivo/anno-2026/"] =
                $"""<main id="m">{menu}<table><tr><td><a href="/export/sites/default/amministrazione-trasparente/.galleries/PREVISIONE.pdf"> Bilancio di previsione</a></td><td>pdf - 8 KB</td></tr></table></main>""",
        });

        Assert.Equal([("Bilancio di previsione · Anno 2026", null, "https://www.comune.esempio.it/export/sites/default/amministrazione-trasparente/.galleries/PREVISIONE.pdf", "PDF")], Flat(listing));
    }

    // ---- CIC ----

    [Fact]
    public async Task Cic_reads_files_with_their_dates_and_folders()
    {
        const string cic = "https://www.comune.esempio.it/servizi/amministrazione-trasparente-dett/";
        var listing = await Read(new SectionPagesAdapter(SectionPagesAdapter.Cic), cic + "73/Bilancio/interni_13", """
            <h1>Bilancio</h1><a href='/servizi/amministrazione-trasparente-dett/76/Piano/#'>Piano (menu)</a><article id="descrizione"></article>
            <a href='/servizi/amministrazione-trasparente-dett/74/Bilancio preventivo/#'>Bilancio preventivo</a>
            """, new()
        {
            ["/servizi/amministrazione-trasparente-dett/74/Bilancio%20preventivo/"] = """
                <article id="descrizione"></article><a href='Anno 2026'><img src='/img/pdf.png' /></a>
                <a href='/cgi-bin/trasparenza/0115.pdf'>Avviso bilancio 2026 2028</a><p>Data pubblicazione : 15/01/2026 13:19</p>
                <a href='/cgi-bin/trasparenza/0116.pdf'>Avviso bilancio 2025 2027</a><p>Data pubblicazione : 16/01/2025 13:19</p>
                """,
        });

        Assert.Equal([
            ("Avviso bilancio 2026 2028 · Bilancio preventivo", new DateOnly(2026, 1, 15), "https://www.comune.esempio.it/cgi-bin/trasparenza/0115.pdf", "PDF"),
            ("Avviso bilancio 2025 2027 · Bilancio preventivo", new DateOnly(2025, 1, 16), "https://www.comune.esempio.it/cgi-bin/trasparenza/0116.pdf", "PDF"),
        ], Flat(listing));
    }

    // ---- CSC ----

    [Fact]
    public async Task Csc_takes_the_year_from_the_heading_and_the_format_from_the_hint()
    {
        var listing = await Read(new SectionPagesAdapter(SectionPagesAdapter.Csc), "https://www.comune.esempio.it/Pages/amministrazione_trasparente_v3_0/?code=AT.40.80", """
            <main><a href="?code=AT.40.90">Contrattazione</a>
            <div class="d-flex node-formatting-element"><h4>Anno 2026</h4></div>
            <div class="d-flex node-content-element"><a href=" https://csc.dati.ckube.it/repository/get.aspx?file=2xIT%3d" title="Scarica il file: Tassi I trim.pdf (7 KB)">Tassi di assenza - I trimestre</a>
            <span>Data iniziale di pubblicazione:</span> 09/04/2026</div><footer></footer>
            """);

        Assert.Equal([("Tassi di assenza - I trimestre · Anno 2026", new DateOnly(2026, 4, 9), "https://csc.dati.ckube.it/repository/get.aspx?file=2xIT%3d", "PDF")], Flat(listing));
    }

    [Fact]
    public async Task Csc_lists_are_read_by_their_csv_for_the_years_only()
    {
        const string page = "https://www.comune.esempio.it/Pages/amministrazione_trasparente_v3_0/?code=AT.C0";
        var listing = await Read(new SectionPagesAdapter(SectionPagesAdapter.Csc), page, """<main><a href="?code=AT.C0.20">Atti di concessione</a><a href="?code=AT.D0">Bilanci</a></main>""", new()
        {
            ["/Pages/amministrazione_trasparente_v3_0/?code=AT.C0.20"] = """<main><a href="/Pages/Payments/Subsidies_Grants/?pg=0">Elenco degli atti</a></main>""",
            ["/Pages/Payments/Subsidies_Grants/?pg=0"] = """<main>Rossi Mario <a href="https://voli.dati.ckube.it/modules/subsidies_grants/csv.aspx?res=1">CSV</a></main>""",
            ["/modules/subsidies_grants/csv.aspx?res=1"] = "\uFEFFProgressivo ; Attiva ; Data_pubblicazione ; Beneficiario-Nominativo \r\n\"[1 / 2025]\" ; true ; \"19/02/2025\" ; \"Rossi Mario\"\r\n\"[9 / 2023]\" ; true ; \"01/03/2023\" ; \"Bianchi Anna\"\r\n",
        });

        Assert.Equal(["Elenco degli atti 2025", "Elenco degli atti 2023"], listing.Items.Select(i => i.Title));
        Assert.All(listing.Items, i => Assert.Equal("CSV", Assert.Single(i.Documents).Format));
    }

    [Fact]
    public async Task Csc_section_with_only_a_link_to_another_reads_that_one()
    {
        const string page = "/Pages/amministrazione_trasparente_v3_0/?code=";
        var listing = await Read(new SectionPagesAdapter(SectionPagesAdapter.Csc), "https://www.comune.esempio.it" + page + "AT.J0.20",
            $"""<main><a href="?code=AT.J0">Opere pubbliche</a><a href="{page}AT.B0.10.10">Atti di programmazione - Link</a></main>""", new()
        {
            [page + "AT.B0.10.10"] = """<main><a href="https://csc.dati.ckube.it/repository/get.aspx?file=1" title="Scarica il file: P.pdf">Programma triennale 2026-2028</a></main>""",
        });

        Assert.Equal("Programma triennale 2026-2028", Assert.Single(listing.Items).Title);
    }

    [Fact]
    public async Task Every_branch_of_a_section_is_read_before_the_older_pages_of_one()
    {
        var years = Enumerable.Range(2010, 17).ToList();
        string Branch(int first) => McPage(string.Concat(years.Select(y => $"""<a href="{Mc}{first + y}-anno">Anno {y}</a>""")));
        string Year(string name, int y) => McPage($"""<a href="{Mc}5-x/contenuti/{(name == "Previsione" ? 1 : 2)}{y}-b">{name}</a>""");
        var pages = years.SelectMany(y => new[] { (10000 + y, "Previsione", y), (20000 + y, "Rendiconto", y) })
            .ToDictionary(x => $"/amministrazione-trasparente/sezioni/{x.Item1}-anno", x => Year(x.Item2, x.y));
        pages["/amministrazione-trasparente/sezioni/1-preventivo"] = Branch(10000);
        pages["/amministrazione-trasparente/sezioni/2-consuntivo"] = Branch(20000);

        var listing = await Read(new SectionPagesAdapter(SectionPagesAdapter.MyCity), Mc + "9-bilancio", McPage($"""<a href="{Mc}1-preventivo">Preventivo</a><a href="{Mc}2-consuntivo">Consuntivo</a>"""), pages);

        Assert.Equal(["Previsione · Anno 2026", "Previsione · Anno 2025", "Previsione · Anno 2024", "Previsione · Anno 2023"], listing.Items.Select(i => i.Title).Where(t => t.StartsWith('P')));
        Assert.Equal(4, listing.Items.Count(i => i.Title.StartsWith("Rendiconto", StringComparison.Ordinal)));
        Assert.Equal("26 older or minor subsections not read", listing.Note);
    }

    // ---- MEM Informatica ----

    private const string Mem = "https://www.comune.esempio.it/it/amministrazione-trasparente/adempimenti/";

    [Fact]
    public async Task Mem_reads_the_next_page_and_drops_what_changes_in_a_files_address()
    {
        string File(string id, string name, string date) => $"""<article><h3><a href="/download/{id}/tassi.pdf?b477{id}"><span>{name}</span></a></h3><dl><dt>Data pubblicazione:</dt><dd>{date}</dd></dl></article>""";
        var listing = await Read(new SectionPagesAdapter(SectionPagesAdapter.Mem), Mem + "tassi-di-assenza",
            $"""<main><h1>Tassi di assenza</h1>{File("a1", "Tassi 3° trimestre 2026", "28/10/2026")}<a href="{Mem}tassi-di-assenza?page=2">2</a><div id="link-riferimento"><a href="{Mem}bilanci">/it/amministrazione-trasparente/adempimenti/bilanci</a></div></main>""", new()
        {
            ["/it/amministrazione-trasparente/adempimenti/tassi-di-assenza?page=2"] = $"""<main><h1>Tassi di assenza</h1>{File("a2", "Tassi 1° trimestre 2024", "02/05/2024")}</main>""",
        });

        Assert.Equal([
            ("Tassi 3° trimestre 2026", new DateOnly(2026, 10, 28), "https://www.comune.esempio.it/download/a1/tassi.pdf", "PDF"),
            ("Tassi 1° trimestre 2024", new DateOnly(2024, 5, 2), "https://www.comune.esempio.it/download/a2/tassi.pdf", "PDF"),
        ], Flat(listing));
    }

    [Fact]
    public async Task Mem_grants_are_read_by_their_export_and_give_no_name()
    {
        var listing = await Read(new SectionPagesAdapter(SectionPagesAdapter.Mem), Mem + "tabellari/atti-di-concessione-2",
            """<main><h1>Atti di concessione</h1><table><tr><td>Rossi Mario</td></tr></table><a href="/it/export/incarichi/2">Esporta</a></main>""", new()
        {
            ["/it/export/incarichi/2"] = "\"Data pubblicazione\";\"Nome dell'impresa\";Oggetto\n10/02/2025;\"Rossi Mario\";Contributo\n11/03/2024;\"Bianchi Anna\";Contributo\n",
        });

        Assert.Equal([("Atti di concessione 2025", "CSV"), ("Atti di concessione 2024", "CSV")], Flat(listing).Select(f => (f.Title, f.Format!)));
    }

    [Fact]
    public async Task Mem_payments_give_quarters_and_an_export_that_fails_leaves_the_years_of_the_page()
    {
        const string export = """<a href="/it/export/pagamenti">Estrai in formato CSV</a>""";
        var payments = await Read(new SectionPagesAdapter(SectionPagesAdapter.Mem), Mem + "pagamenti/dati-sui-pagamenti", $"<main><h1>Dati sui pagamenti</h1>{export}</main>", new()
        {
            ["/it/export/pagamenti"] = "\uFEFFAnno;Trimestre;Importo;Beneficiario\n2026;3;10;\"Rossi Mario\"\n2026;3;12;\"Bianchi Anna\"\n2026;2;1;\"Verdi Ugo\"\n",
        });
        var failed = await Read(new SectionPagesAdapter(SectionPagesAdapter.Mem), Mem + "tabellari/atti",
            $"<main><h1>Atti</h1>{export}<table><tr><th>Data pubblicazione</th><th>Nome</th></tr><tr><td>10/11/2026</td><td>Rossi Mario</td></tr></table></main>");

        Assert.Equal(["Dati sui pagamenti 3° trimestre 2026", "Dati sui pagamenti 2° trimestre 2026"], payments.Items.Select(i => i.Title));
        Assert.Equal("Atti 2026", Assert.Single(failed.Items).Title);
    }

    // ---- trasparenzaPA ----

    [Fact]
    public async Task TrasparenzaPa_counts_a_file_linked_by_icon_and_name_once()
    {
        var listing = await Read(new SectionPagesAdapter(SectionPagesAdapter.TrasparenzaPa), "https://www.trasparenzapa.it/ente/ammintraspaTipo11.aspx?curnode=717&tipoid=7&comune=X000", """
            <label id="ctl_lblTitoloPagina">Tassi di assenza</label>
            <a href="https://www.trasparenzapa.it/Allegati/X000/MAGGIO%202026_5.xlsx"><img src="i.png" /></a>
            <a href="https://www.trasparenzapa.it/Allegati/X000/MAGGIO%202026_5.xlsx">TASSI MAGGIO 2026</a><div>Data Pubblicazione: 08/06/2026</div>
            <a href="https://www.trasparenzapa.it/Allegati/X000/MAGGIO%202026_5.xlsx">(Scarica)</a>
            """);

        Assert.Equal([("TASSI MAGGIO 2026", new DateOnly(2026, 6, 8), "https://www.trasparenzapa.it/Allegati/X000/MAGGIO%202026_5.xlsx", "XLSX")], Flat(listing));
    }

    [Fact]
    public async Task A_page_that_is_not_a_section_is_not_recognised() =>
        Assert.False((await Read(new SectionPagesAdapter(SectionPagesAdapter.Csc), "https://www.comune.esempio.it/pages/altro/", "<main></main>")).Recognised);

    // ---- GVCC (South Tyrol) ----

    private const string Bz = "https://www.comune.esempio.bz.it/system/web/transparenz2014_sgv.aspx";

    private static string BzTable(string param, string id, string text, string parent = "AA-1") => $"""<a href="{Bz}?gemeinde=1&id={id}&param={param}&parent_id={parent}">{text}</a>""";

    [Fact]
    public async Task Gvcc_reads_documents_quarters_and_absences()
    {
        var section = BzTable("TDetails", "AA-9", "Altro") + BzTable("ShowDocumenttable", "BB-1", "Bilancio preventivo") + BzTable("ShowDatatable", "BB-2", "Indicatore") + BzTable("TAssenze", "BB-3", "Assenze")
            + BzTable("ShowDatatable", "BB-4", "Di un'altra sezione", "ZZ-1");
        string Path(string param, string id) => new Uri($"{Bz}?gemeinde=1&id={id}&param={param}&parent_id=AA-1").PathAndQuery;
        var listing = await Read(new GvccAdapter(), Bz + "?gemeinde=1&id=AA-1&level=3&param=TDetails", section, new()
        {
            [Path("ShowDocumenttable", "BB-1")] = """<table><tr><th>Anno</th><th>Titolo</th><th>File</th></tr><tr><td>2026</td><td>Delibera di bilancio</td><td><a href="https://transparenz.gvcc.net/Transparenz/DlFile?id=5D">Download file</a></td></tr></table>""",
            [Path("ShowDatatable", "BB-2")] = "<table><tr><th>Anno</th><th>Trimestre</th><th>Indicatore</th></tr><tr><td>2026</td><td>3. trimestre</td><td>1</td></tr></table>",
            [Path("TAssenze", "BB-3")] = "<table><tr><th>Assenze mese: Dicembre</th><th>2025</th><th>2026</th></tr><tr><td>Totale</td><td>9.0</td><td></td></tr></table>",
        });

        Assert.Equal(["Delibera di bilancio · Anno 2026", "Indicatore 3° trimestre 2026", "Assenze 2025"], listing.Items.Select(i => i.Title));
        Assert.Equal("https://transparenz.gvcc.net/Transparenz/DlFile?id=5D", listing.Items[0].Documents[0].Url);
        Assert.Equal("HTML", listing.Items[1].Documents[0].Format);
    }

    [Fact]
    public void Gvcc_reads_a_table_of_links()
    {
        var items = GvccAdapter.Items("""<table><tr><th>Anno</th><th>Titolo</th><th>Link</th></tr><tr><td>2026</td><td>Programma delle opere</td><td><a href="https://www.ausschreibungen-suedtirol.it/demand/programs">Link alla pagina</a></td></tr></table>""", new Uri(Bz), "Atti");

        var item = Assert.Single(items);
        Assert.Equal(("Programma delle opere · Anno 2026", "HTML"), (item.Title, item.Documents[0].Format));
    }

    [Fact]
    public void Gvcc_never_takes_names_from_a_table_of_data()
    {
        var items = GvccAdapter.Items("<table><tr><th>Anno</th><th>Beneficiario</th><th>Importo</th></tr><tr><td>2026</td><td>Rossi Mario</td><td>100</td></tr><tr><td>2026</td><td>Bianchi Anna</td><td>50</td></tr></table>", new Uri(Bz), "Contributi");

        Assert.Equal("Contributi 2026", Assert.Single(items).Title);
    }

    [Fact]
    public async Task Csc_job_competitions_come_from_the_lists_of_open_and_closed_ones()
    {
        const string Calls = "/Pages/Bandi/procedure/diconcorso/";
        static string Page(string content) => $"<html><main><h1>Bandi di concorso</h1>{content}</main></html>";
        var section = Page($"""<a href="{Calls}?pg=0">Dettagli sulle procedure</a><h3>Concorso</h3><a href="https://www.comune.esempio.bs.it{Calls}?scadute=True&id=9">Informazioni relative al bando in oggetto</a>""");

        var listing = await Read(new SectionPagesAdapter(SectionPagesAdapter.Csc), "https://www.comune.esempio.bs.it/Pages/amministrazione_trasparente_v3_0/?code=AT.50", section, new()
        {
            [Calls + "?pg=0"] = Page("""<p>Nessun concorso</p><a href="?scadute=true">Bandi di concorso scaduti</a>"""),
            [Calls + "?scadute=true"] = Page("""<a href="?scadute=True&id=9"><span>Concorso per un istruttore</span><p>Data di pubblicazione all'Albo On Line: 13/01/2026</p><p>Termine di presentazione delle domande: 12/02/2026</p></a>"""),
            [Calls + "?scadute=True&id=9"] = Page("""<h4>Pubblicazioni</h4><a href="https://dati.ckube.it/repository/get.aspx?file=A" title="Scarica il file: Bando.pdf (379 KB)">Bando di concorso</a>"""),
        });

        Assert.Equal([("Concorso per un istruttore", new DateOnly(2026, 1, 13), "https://dati.ckube.it/repository/get.aspx?file=A", "PDF")], Flat(listing));
    }

    [Fact]
    public async Task Comune_Facile_job_competitions_have_a_page_each_and_a_date()
    {
        const string Calls = "/amministrazione-trasparente/bandi-di-concorso/";
        static string Page(string content) => $"<html><main>{content}</main></html>";

        var listing = await Read(new SectionPagesAdapter(SectionPagesAdapter.ComuneFacile), $"https://www.comune.esempio.bg.it{Calls}bandi-di-concorsi-scaduti/", Page($"""
            <table><tr><th><a href="{Calls}dettaglio-bandi-di-concorso/Bando-1/">Bando di concorso per un funzionario</a></th><td>25/09/2026, 14:34</td><td>26/09/2026, 14:47</td></tr></table>
            """), new() { [Calls + "dettaglio-bandi-di-concorso/Bando-1/"] = Page("""<a href="/export/sites/x/bando.pdf">Bando</a>""") });

        Assert.Equal([("Bando di concorso per un funzionario", new DateOnly(2026, 9, 25), "https://www.comune.esempio.bg.it/export/sites/x/bando.pdf", "PDF")], Flat(listing));
    }
}
