using System.Net;
using System.Text;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Web;

namespace ItalianOpenData.Tests;

public class HalleyAdapterTests
{
    private const string App = "https://portale.example.org/esempio/zf/index.php/trasparenza/index/";
    private static readonly Uri Section = new(App + "index/categoria/120");

    private static string Row(string href, string title, string inserted) => $"""
        <tr data-href="{href}" data-target='_blank'><td class=" break-all">
        <a href="{href}" target='_blank' class="prevent-default">
        {title} (0.77 MB)	</a>
        <div class="small" style="margin-top:10px;">Inserita il {inserted}	</div>
        <div class="small">Modificata il 23/05/2025	</div></td></tr>
        """;

    private static string File(int n) => $"/esempio/zf/index.php/trasparenza/index/visualizza-documento-generico/categoria/120/documento/{n}";

    [Theory]
    [InlineData("https://www.halleyweb.com/c018085/zf/index.php/bandi-gara/bandi-gara/bandi", "https://www.halleyweb.com/c018085/zf/index.php/trasparenza/index/index")]
    [InlineData("https://www.halleyweb.com/c018085/hh/login.php", "https://www.halleyweb.com/c018085/zf/index.php/trasparenza/index/index")]
    [InlineData("https://egov.example.org/zf/index.php/trasparenza/index/index/categoria/186", "https://egov.example.org/zf/index.php/trasparenza/index/index")]
    [InlineData("https://www.comune.esempio.it/amministrazione-trasparente", "https://www.comune.esempio.it/amministrazione-trasparente")]
    public void Starts_from_the_index_of_the_sections(string url, string expected)
    {
        Assert.Equal(expected, new HalleyAdapter().Root(new Uri(url)).AbsoluteUri);
    }

    [Fact]
    public void A_folder_of_the_menu_stands_for_its_sections_and_its_hidden_link_is_ignored()
    {
        const string menu = """
            <ul><li class='folder'><a style='display:none!important;' href='/esempio/zf/index.php/trasparenza/index/index/categoria/217'>Bilanci</a><a href='#' target='_self'>Bilanci</a>
            <ul><li><a href='/esempio/zf/index.php/trasparenza/index/index/categoria/120'>Bilancio preventivo e consuntivo</a></li></ul></li>
            <li><a href='/esempio/zf/index.php/trasparenza/index/index/categoria/136'>Informazioni ambientali</a></li>
            <li><a href='/esempio/mc/mc_p_ricerca.php'>Albo pretorio</a></li></ul>
            """;

        var links = HalleyAdapter.Menu(menu, new Uri(App + "index"));

        Assert.Equal(
            [("Bilancio preventivo e consuntivo", "120"), ("Bilanci", "120"), ("Informazioni ambientali", "136")],
            links.Select(l => (l.Text, l.Url.Segments[^1])));
    }

    [Fact]
    public void Reads_the_rows_and_leaves_out_the_albo_pretorio()
    {
        var html = "<table>" + Row(File(1232), "BILANCIO DI PREVISIONE SPESE 2025", "22/05/2025")
            + Row("https://portale.example.org/esempio/mc/mc_p_dettaglio.php?id_pubbl=1", "Atto", "13/10/2026")
            + Row("#", "Un titolo senza file", "-")
            + Row("http://alboesempio.example.net/allegati.php?id_doc=1", "Atto", "13/10/2026") + "</table>";

        var page = HalleyAdapter.Read(Section, html);

        var item = Assert.Single(page.Items);
        Assert.True(page.Recognised);
        Assert.Equal((2, 4), (page.Albo, page.Rows.Count));
        Assert.Equal(("BILANCIO DI PREVISIONE SPESE 2025", new DateOnly(2025, 5, 22), new DateOnly(2025, 5, 23)), (item.Title, item.PublishedOn, item.ModifiedOn));
        Assert.Equal("https://portale.example.org" + File(1232), Assert.Single(item.Documents).Url);
    }

    [Theory]
    [InlineData("/zf/index.php/trasparenza/index/visualizza-documento-generico/categoria/120/page/4/documento/12")]
    [InlineData("/esempio/zf/index.php/trasparenza/index/visualizza-documento-generico/categoria/120/documento/12")]
    public void A_file_keeps_its_address_whatever_page_lists_it(string href)
    {
        var item = Assert.Single(HalleyAdapter.Read(new Uri(Section.AbsoluteUri + "/page/4"), Row(href, "Bilancio 2024", "22/05/2025")).Items);

        Assert.Equal("https://portale.example.org" + File(12), Assert.Single(item.Documents).Url);
    }

    [Fact]
    public void Of_the_search_by_beneficiary_only_the_years_are_read()
    {
        var page = HalleyAdapter.Read(Section, """
            <select name="anno_operazione" id="anno-esportazione"><option value="">Seleziona anno provvedimento</option><option value="2026">2026</option><option value="2025">2025</option></select>
            <table class="cms-table"><tr><td>Mario Rossi</td><td>Atto 1</td><td>100,00</td><td>2026</td></tr></table>
            """);

        Assert.Equal(["Atti di concessione 2026", "Atti di concessione 2025"], page.Items.Select(i => i.Title));
        Assert.All(page.Items, i => Assert.Equal(Section.AbsoluteUri, Assert.Single(i.Documents).Url));
    }

    [Theory]
    [InlineData("<td colspan=4>Nessun documento caricato per la categoria selezionata</td>", true)]
    [InlineData("<p>Accesso negato</p>", false)]
    public void An_empty_section_is_recognised_and_another_page_is_not(string html, bool recognised)
    {
        Assert.Equal(recognised, HalleyAdapter.Read(Section, html).Recognised);
    }

    private sealed class Pages(Dictionary<string, string> pages) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri!.AbsolutePath);
            var found = pages.TryGetValue(request.RequestUri!.AbsoluteUri, out var html);
            return Task.FromResult(new HttpResponseMessage(found ? HttpStatusCode.OK : HttpStatusCode.NotFound)
            {
                RequestMessage = request,
                Content = new StringContent(html ?? "", Encoding.UTF8, "text/html"),
            });
        }
    }

    [Theory]
    [InlineData("10/01/2025", 3, null)] // recent: every page
    [InlineData("10/01/2019", 2, "only the latest 2 of 3 pages read")] // page 2 reaches 2019: page 3 is older still
    public async Task Reads_the_pages_until_the_rows_are_old(string secondPage, int items, string? note)
    {
        const string pager = "<a href=\"/esempio/zf/index.php/trasparenza/index/index/categoria/120/page/3\">3</a>";
        var web = new Pages(new(StringComparer.Ordinal)
        {
            [Section.AbsoluteUri + "/page/2"] = Row(File(2), "Bilancio 2024", secondPage) + pager,
            [Section.AbsoluteUri + "/page/3"] = Row(File(1), "Bilancio 2023", "10/01/2018") + pager,
        });
        using var client = new HttpClient(web);
        var fetcher = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });

        var listing = await new HalleyAdapter().ReadSectionAsync(fetcher, Section, Row(File(3), "Bilancio 2025", "10/01/2026") + pager, CancellationToken.None);

        Assert.Equal((items, note), (listing.Items.Count, listing.Note));
    }

    [Theory]
    [InlineData("22/05/2025", 45, 45)] // the list is that of the page: every row, and one more request for a page's files
    [InlineData("01/01/2020", 45, 11)] // another list: the pages in order (here page 2 has one row and there is no page 3)
    public async Task A_long_section_is_read_through_its_list(string listed, int rows, int expected)
    {
        const string pager = "<a href=\"/esempio/zf/index.php/trasparenza/index/index/categoria/120/page/5\">5</a>";
        static string Rows(int from, int count) => string.Concat(Enumerable.Range(from, count).Select(n => Row(File(n), $"Allegato {n}", "22/05/2025")));
        var web = new Pages(new(StringComparer.Ordinal)
        {
            [App + "esporta-csv/categoria/120"] = "\"Descrizione\";\"Peso\";\"Data inserimento\";\"Data ultima modifica\"\r\n"
                + string.Concat(Enumerable.Range(0, rows).Select(n => $"\"Allegato \"\"{n}\"\"; x\";\"1 KB\";\"{listed}\";\"23/05/2025\"\r\n")),
            [Section.AbsoluteUri + "/page/2"] = Rows(10, 1) + pager,
            [Section.AbsoluteUri + "/page/4"] = Rows(30, 10) + pager,
        });
        using var client = new HttpClient(web);
        var fetcher = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var adapter = new HalleyAdapter();

        var listing = await adapter.ReadSectionAsync(fetcher, Section, Rows(0, 10) + pager, CancellationToken.None);

        Assert.Equal(expected, listing.Items.Count);
        if (expected == rows)
        {
            web.Asked.Clear();
            await adapter.LoadDocumentsAsync(fetcher, listing, [listing.Items[32], listing.Items[35]], CancellationToken.None);

            Assert.Equal(new Uri(Section.AbsoluteUri + "/page/4").AbsolutePath, Assert.Single(web.Asked));
            Assert.Equal("Allegato \"32\"; x", listing.Items[32].Title);
            Assert.Equal("https://portale.example.org" + File(32), Assert.Single(listing.Items[32].Documents).Url);
            Assert.Equal(20, listing.Items.Count(i => i.Documents.Count == 1)); // pages 1 and 4
        }
    }
}
