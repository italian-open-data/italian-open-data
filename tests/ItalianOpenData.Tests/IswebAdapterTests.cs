using System.Net;
using System.Text;
using ItalianOpenData.Discovery;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Model;
using ItalianOpenData.Web;

namespace ItalianOpenData.Tests;

public class IswebAdapterTests
{
    private const string First = "https://trasparenza.comune.esempio.li.it";
    private const string Second = "https://esempio.patisweb.it";

    // Excerpts of the two versions of the portal (December 2026).
    private static string FirstPage(string main, string side = "") =>
        $"""<html><div class="col-md-8 contenutoCentrale">{main}</div><aside class="col-md-4 colonna-dx">{side}</aside><a href="/archiviofile/menu 2026.pdf">x</a></html>""";

    private static string SecondPage(string main, string of = "", string list = "") =>
        $"""<html><div id="main">{main}</div><div class="container my-5"><h3>Esplora le sottosezioni di <span class="explorePage">{of}</span></h3><ul>{list}</ul></div><nav id="banner-cards"><a href="https://esempio.trasparenza-valutazione-merito.it/">Albo pretorio</a></nav></html>""";

    private sealed class Pages(Dictionary<string, string> pages) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!.PathAndQuery);
            var found = pages.TryGetValue(request.RequestUri!.PathAndQuery, out var html);
            return Task.FromResult(new HttpResponseMessage(found ? HttpStatusCode.OK : HttpStatusCode.NotFound)
            {
                RequestMessage = request,
                Content = new StringContent(html ?? "", Encoding.UTF8, "text/html"),
            });
        }
    }

    private static async Task<(SectionListing Listing, Pages Server)> Read(string url, string html, Dictionary<string, string>? others = null, bool files = false)
    {
        var server = new Pages(others ?? []);
        using var client = new HttpClient(server);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var adapter = new IswebAdapter();
        var listing = await adapter.ReadSectionAsync(web, new Uri(url), html, CancellationToken.None);
        if (files)
        {
            await adapter.LoadDocumentsAsync(web, listing, listing.Items, CancellationToken.None);
        }

        return (listing, server);
    }

    [Theory]
    [InlineData(First + "/pagina54_tassi-di-assenza.html", First + "/")]
    [InlineData(Second + "/page/66/tassi-di-assenza.html", Second + "/")]
    [InlineData(First + "/", First + "/")]
    public void Starts_from_the_home_page_of_the_portal(string url, string expected)
    {
        Assert.Equal(expected, new IswebAdapter().Root(new Uri(url)).AbsoluteUri);
    }

    [Fact]
    public async Task Absences_of_the_first_version_come_from_the_open_data()
    {
        const string Csv = "/export_open_data_csv.php?id_sezione=54&id_oggetto=59";
        var (listing, _) = await Read(First + "/pagina54_tassi-di-assenza.html", FirstPage($"""
            <form method="post" action="{First}/export_open_data_csv.php?id_sezione=54&amp;id_oggetto=59"></form>
            <table><tr><th>Struttura</th><th><a>Anno</a></th><th>Periodo</th><th>% presenza</th><th>% assenza totale</th></tr>
            <tr><td>Settore II</td><td>2026</td><td>ottobre</td><td>77.21</td><td>22.79</td></tr></table>
            """), new(StringComparer.Ordinal) { [Csv] = "Struttura;Periodo;Anno;\"Perc. presenza\"\n\"II; Lavori\";ottobre;2026;77\n\"III\";ottobre;2026;89\n\"II\";\"II trimestre\";2025;80\n" });

        Assert.Equal(["Tassi di assenza 4° trimestre 2026", "Tassi di assenza II trimestre 2025"], listing.Items.Select(i => i.Title));
        Assert.Equal([(First + "/pagina54_tassi-di-assenza.html", "HTML"), (First + Csv, "CSV")], listing.Items[0].Documents.Select(d => (d.Url, d.Format!)));
    }

    [Fact]
    public async Task Tables_of_the_second_version_are_read_page_by_page()
    {
        static string Table(string quarter) => $"""<table><tr><th>Beneficiario</th><th>Anno</th><th>Trimestre</th><th>Importo</th></tr><tr><td>Mario Rossi</td><td>2026</td><td>{quarter}</td><td>1</td></tr></table>""";
        var (listing, server) = await Read(Second + "/page/154/dati-sui-pagamenti.html", SecondPage(Table("2") + "<a href=\"/page/154/x.html?p=2\">2</a>"),
            new(StringComparer.Ordinal) { ["/page/154/dati-sui-pagamenti.html?p=2"] = SecondPage(Table("1")) });

        Assert.Equal(["Dati sui pagamenti 2° trimestre 2026", "Dati sui pagamenti 1° trimestre 2026"], listing.Items.Select(i => i.Title));
        Assert.Equal(["/robots.txt", "/page/154/dati-sui-pagamenti.html?p=2"], server.Asked);
        Assert.Null(listing.Note);
    }

    [Fact]
    public async Task Of_the_grants_only_the_years_are_kept()
    {
        var (listing, _) = await Read(Second + "/page/126/atti-di-concessione.html", SecondPage("""
            <table><tr><th>Oggetto</th><th>Beneficiario</th><th>Struttura organizzativa</th><th>Anno</th></tr>
            <tr><td><a href="/page/126/details/1/contributo-mario-rossi.html">Contributo</a></td><td>Mario Rossi</td><td>Sociale</td><td>2026</td></tr>
            <tr><td>Contributo</td><td>Anna Verdi</td><td>Sociale</td><td>2026</td></tr></table>
            """));

        Assert.Equal(["Atti di concessione 2026", "Atti di concessione 2026"], listing.Items.Select(i => i.Title)); // one for each, to be counted
        Assert.All(listing.Items, i => Assert.Null(i.DocumentsKey)); // no act is opened
    }

    [Fact]
    public async Task The_table_of_the_staff_is_not_read()
    {
        var (listing, _) = await Read(Second + "/page/64/dotazione-organica.html", SecondPage("""
            <table><tr><th>Nome</th><th>Ruolo</th><th>Email</th></tr><tr><td><a href="/page/64/details/1/mario-rossi.html">Mario Rossi</a></td><td>Istruttore</td><td>x</td></tr></table>
            <a href="/media/esempio/file_archive/Conto_annuale.pdf">Conto annuale.pdf</a>
            """));

        Assert.Equal("Conto annuale.pdf", Assert.Single(listing.Items).Title);
    }

    [Fact]
    public async Task Programmes_of_works_have_their_date()
    {
        var (listing, _) = await Read(Second + "/page/167/atti-di-programmazione-delle-opere-pubbliche.html", SecondPage("""
            <table><tr><th>Oggetto</th><th>Data</th></tr><tr><td><a href="/page/167/details/16/piano.html">Piano Triennale OO.PP: Anno 2026-2028</a></td><td>19-10-2026</td></tr></table>
            """));

        var item = Assert.Single(listing.Items);
        Assert.Equal(("Piano Triennale OO.PP: Anno 2026-2028", new DateOnly(2026, 10, 19), Second + "/page/167/details/16/piano.html"), (item.Title, item.PublishedOn, item.DocumentsKey));
    }

    [Fact]
    public async Task Budgets_are_rows_with_their_files_in_the_page_of_each()
    {
        var (listing, _) = await Read(Second + "/page/130/bilancio-preventivo-e-consuntivo.html", SecondPage("""
            <table><tr><th>Nome</th><th>Anno</th><th>Tipologia</th></tr>
            <tr><td><a href="/page/130/details/2233/x.html">C.C. 12/2026: Rendiconto di gestione 2025</a></td><td>2026</td><td>bilancio consuntivo</td></tr>
            <tr><td><a href="/page/130/details/1/y.html">Allegati</a></td><td>2026</td><td>bilancio consuntivo</td></tr></table>
            """), new(StringComparer.Ordinal)
        {
            ["/page/130/details/2233/x.html"] = SecondPage("""<a href="/download/19.html"> Rendiconto (pdf, 1402.65 Kb) </a> Url: <a href="/download/19.html">https://esempio/download/19.html</a>"""),
        }, files: true);

        Assert.Equal([("C.C. 12/2026: Rendiconto di gestione 2025", "bilancio consuntivo"), ("Allegati · 2025", "bilancio consuntivo")], listing.Items.Select(i => (i.Title, i.Content!)));
        Assert.Equal(new DiscoveredDocument(Second + "/download/19.html", "Rendiconto", "PDF"), Assert.Single(listing.Items[0].Documents));
        Assert.Equal(2025, TitleParser.Period(listing.Items[0].Text, PeriodKind.Year)!.Value.Year); // not the year of the act's number
    }

    [Fact]
    public async Task Subpages_of_the_first_version_are_read_and_name_their_files()
    {
        var (listing, _) = await Read(First + "/pagina739_indicatore.html",
            FirstPage("<a href=\"/contenuto1_anno-2025_739.html\">Anno 2025</a>", "<a href=\"/contenuto2_anno-2026_739.html\">Anno 2026</a><a href=\"/contenuto3_altro_770.html\">Altra sezione</a>"),
            new(StringComparer.Ordinal)
            {
                ["/contenuto1_anno-2025_739.html"] = FirstPage("<a href=\"https://trasparenza.comune.esempio.li.it//../archiviofile/x/Indice%20I%20trim%202025.pdf\">vedi 2025</a>"),
                ["/contenuto2_anno-2026_739.html"] = FirstPage("<a href=\"https://trasparenza.comune.esempio.li.it//../archiviofile/x/I.pdf\">I trimestre</a>"),
            });

        Assert.Equal(["I trimestre · Anno 2026", "vedi 2025"], listing.Items.Select(i => i.Title));
        Assert.Equal(new DiscoveredDocument(First + "/archiviofile/x/I.pdf", "I trimestre", "PDF"), Assert.Single(listing.Items[0].Documents));
    }

    [Fact]
    public void Siblings_are_not_subpages()
    {
        const string List = """<li><a href="/page/900/2026-indice.html"><h4>2026 - Indice</h4></a></li>""";
        var section = new Uri(Second + "/page/159/indicatore-di-tempestivita-dei-pagamenti.html");

        Assert.Equal("2026 - Indice", Assert.Single(IswebAdapter.Subpages(SecondPage("", "Indicatore di tempestività dei pagamenti", List), section)).Name);
        Assert.Empty(IswebAdapter.Subpages(SecondPage("", "Pagamenti dell'amministrazione", List), section));
    }

    [Fact]
    public async Task Files_with_a_poor_name_take_that_of_the_file()
    {
        var (listing, _) = await Read(Second + "/page/154/x.html", SecondPage("<a href=\"/media/esempio/file_archive/Uff/33 ELENCO_PAGAMENTI 2025.pdf\">vedi</a><a href=\"https://www.example.org/x.pdf\">altrove</a>"));

        Assert.Equal("vedi · 33 ELENCO PAGAMENTI 2025", Assert.Single(listing.Items).Title);
    }

    [Fact]
    public async Task The_buildings_are_as_of_the_last_update()
    {
        var (listing, _) = await Read(First + "/pagina734_patrimonio-immobiliare.html",
            FirstPage("<table><tr><th>Nome</th><th>Indirizzo</th></tr><tr><td><a href=\"archivio55_1.html\">Scuola</a></td><td>Via Roma</td></tr></table>") + "Pubblicato il 07-04-2022 aggiornato al 23-06-2026");

        Assert.Equal("Patrimonio immobiliare · aggiornato nel 2026", Assert.Single(listing.Items).Title);
    }

    [Fact]
    public async Task Another_page_is_not_recognised_and_a_link_elsewhere_is_told()
    {
        Assert.False((await Read(First + "/", "<html><h2>Manutenzione</h2></html>")).Listing.Recognised);
        Assert.Equal("the section only links elsewhere: dgegovpa.it",
            (await Read(First + "/pagina48_x.html", FirstPage("<a href=\"https://dgegovpa.it/X\">Atti</a><a href=\"https://www.normattiva.it/x\">Legge</a>"))).Listing.Note);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Job_competitions_are_rows_with_their_files_in_the_page_of_each(bool first)
    {
        var (section, call) = first ? ("/pagina639_bandi-di-concorso.html", "/archivio22_bandi-di-concorso_0_17_639_1.html") : ("/page/5/bandi-di-concorso.html", "/page/5/details/17/bando.html");
        string Page(string main) => first ? FirstPage(main) : SecondPage(main);
        var table = $"""<table><tr><th>Stato</th><th><a href="/x">Oggetto</a></th><th>Data di pubblicazione</th><th><span>&#9660; </span>Data di scadenza</th></tr><tr><td>Scaduto</td><td><a href="{call}">Bando di concorso per un istruttore</a></td><td>04/06/2026</td><td>04/07/2026</td></tr></table>""";

        var (listing, _) = await Read((first ? First : Second) + section, Page(table), new() { [call] = Page("""<a href="/download/68.html">Bando (pdf, 433.8 Kb)</a>""") }, files: true);
        var (tenders, _) = await Read((first ? First : Second) + section.Replace("concorso", "gara", StringComparison.Ordinal), Page(table));

        var item = Assert.Single(listing.Items);
        Assert.Equal(("Bando di concorso per un istruttore", new DateOnly(2026, 6, 4)), (item.Title, item.PublishedOn));
        Assert.Equal(("Bando", "PDF"), (Assert.Single(item.Documents).Name, item.Documents[0].Format));
        Assert.Empty(tenders.Items);
    }
}
