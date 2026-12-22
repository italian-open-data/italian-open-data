using System.Net;
using System.Text;
using ItalianOpenData.Discovery;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Web;

namespace ItalianOpenData.Tests;

public class OpenWebAdapterTests
{
    private const string Site = "https://servizi.comune.esempio.br.it";
    private static readonly Uri Section = new(Site + "/openweb/trasparenza/pagina.php?id=54");
    private static readonly Uri Register = new(Site + "/openweb/pratiche/registri.php?sezione=bilanciPreventivo");

    // Excerpts of the portal (December 2026).
    private static string Page(string content) => $"""
        <html><body data-home="/openweb"><a href="/openweb/pratiche/registri.php?sezione=menu">Percorso</a><!-- TITOLO PAGINA -->
        <h1 class="h3">Sezione</h1><a class="testo_pagina" href="#testo_pagina">Info</a><div id="testo_pagina"></div>{content}</body></html>
        """;

    private static string Act(int id, string year, string description, string date) => $"""
        <tr class="paginated_element"><td><a href='/openweb/pratiche/dett_registri.php?sezione=x&id={id}&codEstr=P_OP'>Vai</a></td>
        <td align='center'>{year}</td> <td>{description}</td> <td align='center'>133</td> <td>{date}</td></tr>
        """;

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

    private static PoliteFetcher Web(HttpClient client) => new(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });

    [Theory]
    [InlineData(Site + "/openweb/pratiche/registri.php?sezione=concorsi", Site + "/openweb/trasparenza/")]
    [InlineData(Site + "/openweb/trasparenza/?serv_id=5", Site + "/openweb/trasparenza/")]
    [InlineData("https://hosting.example.org/esempio/benefici/", "https://hosting.example.org/esempio/benefici/")]
    public void Starts_from_the_index(string url, string expected)
    {
        Assert.Equal(expected, new OpenWebAdapter().Root(new Uri(url)).AbsoluteUri);
    }

    [Theory]
    [InlineData("BILANCIO DI PREVISIONE 2026/2028 - APPROVAZIONE", 2026, false, "BILANCIO DI PREVISIONE 2026/2028 - APPROVAZIONE")]
    [InlineData("2026 - Conto annuale relativo all'annualità 2025", 2026, false, "Conto annuale relativo all'annualità 2025")]
    [InlineData("2026 - Elenco beni immobili confiscati", 2026, false, "2026 - Elenco beni immobili confiscati")]
    [InlineData("Approvazione del rendiconto della gestione", 2026, true, "Approvazione del rendiconto della gestione · 2025")]
    [InlineData("1° trimestre", 2026, false, "1° trimestre · Registro · 2026")]
    public void A_title_has_the_year_of_the_data(string description, int year, bool accounts, string expected)
    {
        Assert.Equal(expected, OpenWebAdapter.Title(description, "Registro", year, accounts));
    }

    [Fact]
    public async Task Reads_the_registers_of_a_section_and_the_files_of_an_act()
    {
        using var client = new HttpClient(new Pages(new(StringComparer.Ordinal)
        {
            [Register.PathAndQuery] = "<table>" + Act(26541, "2026", "BILANCIO DI PREVISIONE 2026/2028 - APPROVAZIONE", "20/02/2026")
                + "</table><a href='/openweb/pratiche/registri.php?table_delibere[page]=2&sezione=x'>2</a>",
            ["/openweb/pratiche/dett_registri.php?sezione=x&id=26541&codEstr=P_OP"] = """
                <a class='btn' type="." href='/openweb/portal/doc.php?id=pfile|id|10219|2026-04-29T13:02:01|file'>Delibera</a>
                <a class='btn' type=".pdf" href='/openweb/portal/doc.php?id=pallegato|id|23329|2026-04-29T13:01:55|file'>Stampa</a>
                <a href='/openweb/pratiche/registri.php?sezione=x'>Torna all'elenco</a>
                """,
        }));
        var adapter = new OpenWebAdapter();

        var listing = await adapter.ReadSectionAsync(Web(client), Section, Page("<a href='//servizi.comune.esempio.br.it/openweb/pratiche/registri.php?sezione=bilanciPreventivo'>Bilancio preventivo</a>"), CancellationToken.None);
        await adapter.LoadDocumentsAsync(Web(client), listing, listing.Items, CancellationToken.None);

        var item = Assert.Single(listing.Items);
        Assert.Equal(("BILANCIO DI PREVISIONE 2026/2028 - APPROVAZIONE", new DateOnly(2026, 2, 20)), (item.Title, item.PublishedOn));
        Assert.Equal([("Delibera", null), ("Stampa", "PDF")], item.Documents.Select(d => (d.Name, d.Format)));
        Assert.Equal(Site + "/openweb/portal/doc.php?id=pallegato%7Cid%7C23329%7C2026-04-29T13:01:55%7Cfile", item.Documents[1].Url);
        Assert.Equal("\"Bilancio preventivo\": only the latest acts read (first page)", listing.Note);
    }

    [Fact]
    public async Task Opens_a_register_again_before_the_acts_of_another()
    {
        const string Acts = "/openweb/pratiche/dett_registri.php?sezione=";
        const string Registers = "/openweb/pratiche/registri.php?sezione=";
        var pages = new Pages(new(StringComparer.Ordinal) { [Registers + "b"] = "<table></table>" });
        using var client = new HttpClient(pages);
        var web = Web(client);
        var adapter = new OpenWebAdapter();
        Publication Item(string register, int id) => new() { Title = "x", DocumentsKey = $"{Site}{Acts}{register}&id={id}" };

        var listing = await adapter.ReadSectionAsync(web, Section, Page($"<a href='{Registers}b'>B</a>"), CancellationToken.None);
        await adapter.LoadDocumentsAsync(web, listing, [Item("a", 1), Item("a", 2), Item("b", 3)], CancellationToken.None);

        Assert.Equal([Registers + "b", Registers + "a", Acts + "a&id=1", Acts + "a&id=2", Registers + "b", Acts + "b&id=3"], pages.Asked.Where(p => p != "/robots.txt"));
    }

    [Fact]
    public void Of_the_grants_only_the_years_are_read()
    {
        var register = OpenWebAdapter.Register(Act(1, "2026", "Contributo a Mario Rossi", "02/09/2026"), new Uri(Site + "/openweb/pratiche/registri.php?sezione=benefici"), "Atti");
        var albo = OpenWebAdapter.Register("<tr><td><a href='dett_benefici.php?id=1'>Vai</a></td><td>Tipo</td><td>Mario Rossi</td><td>RSS</td><td>x</td><td>21/04/2024</td><td>100</td></tr>",
            new Uri(Site + "/openweb/benefici/benefici.php"), "Albo");

        Assert.Equal(["Atti di concessione 2026", "Atti di concessione 2024"], register.Concat(albo).Select(i => i.Title));
        Assert.All(register.Concat(albo), i => Assert.Null(i.DocumentsKey)); // no act is opened
    }

    [Fact]
    public void Payments_are_given_by_quarter_with_the_page_that_shows_them()
    {
        var items = OpenWebAdapter.Payments(Page("""
            <h3>2026</h3><p>Trimestre 2 <a href="/openweb/data/contenuti_benefici/2026/2/Pagamenti_2026_t2.zip">Esporta</a></p>
            <h3>2025</h3><p>Trimestre 4 <a href="/openweb/data/contenuti_benefici/2025/4/Pagamenti_2025_t4.zip">Esporta</a></p>
            """), Section);

        Assert.Equal(["Dati sui pagamenti 2° trimestre 2026", "Dati sui pagamenti 4° trimestre 2025"], items.Select(i => i.Title));
        Assert.All(items, i => Assert.Equal(Section.AbsoluteUri, Assert.Single(i.Documents).Url));
    }

    [Fact]
    public async Task Another_page_is_not_recognised()
    {
        using var client = new HttpClient(new Pages([]));

        var listing = await new OpenWebAdapter().ReadSectionAsync(Web(client), Section, "<html><h2>The request is blocked.</h2></html>", CancellationToken.None);

        Assert.False(listing.Recognised);
    }
}
