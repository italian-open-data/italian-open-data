using System.Net;
using System.Text;
using ItalianOpenData.Discovery;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Model;
using ItalianOpenData.Web;

namespace ItalianOpenData.Tests;

public class SaturnWebTests
{
    private static readonly Uri Url = new("https://www.servizipubblicaamministrazione.it/servizi/saturnwebaffid/Home.aspx?ce=esmp001");

    // Excerpt of the page (December 2026), names replaced: the form, the per-page list, the table, the update date.
    private static string Page(string rows, int year = 2026) => $"""
        <form name="aspnetForm" method="post" action="./Home.aspx?ce=esmp001" id="aspnetForm">
        <input type="hidden" name="__VIEWSTATE" id="__VIEWSTATE" value="/wEPDwUJ&amp;x" />
        <input type="hidden" name="__EVENTVALIDATION" value="ev1" />
        <div class="PanelOpenData"><input type="submit" name="ctl00$ContentPlaceHolder1$ButtonCSV" value="Esportazione CSV (OPEN DATA)" />
        Da data <input name="ctl00$ContentPlaceHolder1$txtDaData" type="text" value="01/01/{year}" id="a" /></div>
        <div id="ctl00_ContentPlaceHolder1_PanelRicercaDate">
        Da data <input name="ctl00$ContentPlaceHolder1$txtDaData" type="text" value="01/01/{year}" id="b" />
        a data <input name="ctl00$ContentPlaceHolder1$txtAData" type="text" value="31/12/{year}" />
        <input type="submit" name="ctl00$ContentPlaceHolder1$Button2" value="Ricerca" /></div>
        <select name="ctl00$ContentPlaceHolder1$cmbPerPag" id="c"><option value="10">10</option><option selected="selected" value="100">100</option><option value="Tutti">Tutti</option></select>
        {rows}
        </form>
        <span>Dati aggiornati al:</span> <span id="ctl00_DataAggiornamentoWeb" class="text-white">17/12/2026</span>
        """;

    private const string TwoRows = """
        <div id="ctl00_ContentPlaceHolder1_pnlVisPagina"><table class="table">
        <tr><th>Beneficiario</th><th>Importo</th><th>Oggetto</th><th>Norma/Titolo</th><th>Modalità di individuazione</th></tr>
        <tr><td class="ColonnaElencoSx">MARIO ROSSI</td><td>1.788,69</td><td>RIMBORSO</td><td>DETERMINA n. 12 del 29/07/2026</td><td>Contributo</td></tr>
        <tr class="AspNet-GridView-Alternate"><td>ASSOCIAZIONE X</td><td>350,00</td><td>CONTRIBUTO</td><td>DELIBERA n. 3</td><td>Contributo</td></tr>
        </table></div>
        """;

    private const string Nothing = """<span id="ctl00_ContentPlaceHolder1_LabelNonPresentiElenco">Nessun atto di concessione trovato con i parametri richiesti!</span>""";

    [Fact]
    public void Recognises_the_application_by_its_address()
    {
        Assert.True(SaturnWeb.Is(Url));
        Assert.True(SaturnWeb.Is(new Uri("https://www.servizipubblicaamministrazione.it/servizi/SaturnWebAffid/Home.aspx?Ce=x")));
        Assert.False(SaturnWeb.Is(new Uri("https://www.comune.esempio.no.it/Menu?IDDettaglio=1")));
    }

    [Fact]
    public void Counts_rows_and_keeps_their_dates_never_their_names()
    {
        var rows = SaturnWeb.Rows(Page(TwoRows));

        Assert.NotNull(rows);
        Assert.True(rows.Value.Complete);
        Assert.Equal([new DateOnly(2026, 7, 29), null], rows.Value.Dates);
    }

    [Fact]
    public void Nothing_found_is_an_empty_list_and_another_page_is_not_a_list()
    {
        Assert.Empty(SaturnWeb.Rows(Page(Nothing))!.Value.Dates);
        Assert.Null(SaturnWeb.Rows("<html><body>Errore</body></html>"));
    }

    [Fact]
    public void A_table_cut_off_is_not_complete()
    {
        var cut = TwoRows[..TwoRows.IndexOf("</table>", StringComparison.Ordinal)];
        Assert.False(SaturnWeb.Rows(cut)!.Value.Complete);
    }

    [Fact]
    public void Reads_the_year_the_update_date_and_the_formats()
    {
        Assert.Equal(2026, SaturnWeb.DefaultYear(Page(TwoRows)));
        Assert.Equal(new DateOnly(2026, 12, 17), SaturnWeb.UpdatedOn(Page(TwoRows)));
        Assert.Equal(["CSV", "HTML"], SaturnWeb.Formats(Page(TwoRows)));
    }

    [Fact]
    public void Searches_a_whole_year_with_every_row_on_one_page()
    {
        var fields = SaturnWeb.Search(Page(TwoRows), 2025);

        Assert.Equal(fields.Count, fields.Select(f => f.Key).Distinct().Count()); // a field twice in the page is sent once
        var map = fields.ToDictionary(f => f.Key, f => f.Value);
        Assert.Equal("/wEPDwUJ&x", map["__VIEWSTATE"]);
        Assert.Equal("01/01/2025", map["ctl00$ContentPlaceHolder1$txtDaData"]);
        Assert.Equal("31/12/2025", map["ctl00$ContentPlaceHolder1$txtAData"]);
        Assert.Equal("Tutti", map["ctl00$ContentPlaceHolder1$cmbPerPag"]);
        Assert.Equal("Ricerca", map["ctl00$ContentPlaceHolder1$Button2"]);
        Assert.False(map.ContainsKey("ctl00$ContentPlaceHolder1$ButtonCSV")); // the export is never asked for
    }

    [Fact]
    public async Task Reads_this_year_and_the_one_before_as_counts()
    {
        var portal = new FormPortal(new Dictionary<int, string> { [2026] = Page(TwoRows), [2025] = Page(Nothing, 2025) });
        using var client = new HttpClient(portal);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });

        var listing = await SaturnWeb.ReadAsync(web, Url, Page(TwoRows), CancellationToken.None);

        Assert.True(listing.Recognised);
        Assert.Equal(2, listing.Items.Count);
        Assert.All(listing.Items, i => Assert.Equal("Atti di concessione 2026", i.Title));
        Assert.Equal("2026", TitleParser.Period(listing.Items[0].Title, PeriodKind.Year)?.ToString());
        Assert.DoesNotContain(listing.Items, i => i.Text.Contains("ROSSI", StringComparison.Ordinal));
        Assert.Equal(["CSV", "HTML"], listing.Items[0].Documents.Select(d => d.Format));
        Assert.Equal(new DateOnly(2026, 12, 17), listing.Items[0].ModifiedOn);
        Assert.Equal([2026, 2025], portal.Years);
    }

    [Fact]
    public async Task No_act_in_either_year_is_an_empty_section_that_says_so()
    {
        var portal = new FormPortal(new Dictionary<int, string> { [2026] = Page(Nothing), [2025] = Page(Nothing, 2025) });
        using var client = new HttpClient(portal);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });

        var listing = await SaturnWeb.ReadAsync(web, Url, Page(Nothing), CancellationToken.None);

        Assert.True(listing.Recognised);
        Assert.Empty(listing.Items);
        Assert.Equal("no act of concession in 2025–2026 (data updated on 2026-12-17)", listing.Note);
    }

    /// <summary>Answers each POST with the page of the year it asks for; robots.txt is not there (everything allowed).</summary>
    private sealed class FormPortal(Dictionary<int, string> years) : HttpMessageHandler
    {
        public List<int> Years { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            HttpResponseMessage response;
            if (request.Method == HttpMethod.Post)
            {
                var body = await request.Content!.ReadAsStringAsync(cancellationToken);
                var year = int.Parse(WebUtility.UrlDecode(body).Split("txtDaData=01/01/")[1][..4]);
                Years.Add(year);
                response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(years[year], Encoding.UTF8, "text/html") };
            }
            else
            {
                response = new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("not found") };
            }

            response.RequestMessage = request;
            return response;
        }
    }
}
