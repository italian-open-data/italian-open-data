using ItalianOpenData.Discovery;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Model;

namespace ItalianOpenData.Tests;

public class TraspareAdapterTests
{
    private static readonly Uri Section = new("https://comuneesempio.traspare.com/transparency?area=258");

    // Excerpt of a section page.
    private const string Page = """
        <div class="main col-md-9"> <div class="panel panel-primary panel-public"> <div class="panel-heading custom-panel-heading"> <div class="title lead"><b>Indicatore di tempestività dei pagamenti</b></div> </div>
        <div class="panel-body"> <p><a href="http://80.21.127.52:8888/Trasparenza/Trasparenza.jsp?AreaTematica=17">Documenti fino al 31/12/2016</a></p><p><a href="https://comuneesempio.traspare.com/transparency/download_upload/39" target="_blank">Tempo medio pagamenti anno 2015</a></p> </div> </div>
        <div class="panel panel-primary panel-public"> <div class="panel-body"> <p> <b>Oggetto:</b> <span data-toggle="tooltip" title="TEMPI MEDI DI PAGAMENTO 3° TRIMESTRE 2026"> TEMPI MEDI DI PAGAMENTO 3&deg; TRIMESTRE 2026 </span> <br> <b>Numero Protocollo:</b> 0010821/2026 <br> <b> 30/10/2026 </b> </p>
        <table class="table"> <tr> <td><img alt="Allegati" /></td> <td class="td-documents"> <div> Generico </div> <div class="text-muted"> Indicatore di tempestività dei pagamenti 3° Trimetre 2026.pdf </div> </td>
        <td class="text-right td-documents"> <a title="Scarica" class="traspare-icon button_download_file" href="/fs_public_action?do=download_document&amp;id=146280"> <i></i> </a> </td> </tr> </table> </div> </div>
        <div class="panel panel-primary panel-public"> <div class="panel-body"> <p> <b>Oggetto:</b> <span title="x"> Indicatore di tempestività dei pagamenti 2° Trimestre 2026 </span> <br> <b> 22/07/2026 </b> </p>
        <table class="table"> <tr> <td class="td-documents"> <div class="text-muted"> itp_2trim_2026.xlsx </div> </td> <td> <a class="button_download_file" href="/fs_public_action?do=download_document&amp;id=142828"></a> </td> </tr>
        <tr> <td class="td-documents"> <div class="text-muted"> itp_2trim_2026.pdf </div> </td> <td> <a class="button_download_file" href="/fs_public_action?do=download_document&amp;id=142829"></a> </td> </tr> </table> </div> </div>
        <ul class="pagination"><li><a href="/transparency?area=258&amp;page=2">2</a></li><li><a href="/transparency?area=258&amp;page=13">13</a></li></ul>
        """;

    [Fact]
    public void Reads_publications_with_their_files()
    {
        var listing = TraspareAdapter.Read(Section, Page);

        Assert.True(listing.Recognised);
        Assert.Equal("first page of 13 read (newest publications)", listing.Note);
        Assert.Equal(3, listing.Items.Count);

        var old = listing.Items[0]; // linked in the section's description
        Assert.Equal("Tempo medio pagamenti anno 2015", old.Title);
        Assert.Equal("https://comuneesempio.traspare.com/transparency/download_upload/39", Assert.Single(old.Documents).Url);

        var q3 = listing.Items[1];
        Assert.Equal("TEMPI MEDI DI PAGAMENTO 3° TRIMESTRE 2026", q3.Title);
        Assert.Equal(new DateOnly(2026, 10, 30), q3.PublishedOn);
        Assert.Equal(new DiscoveredDocument("https://comuneesempio.traspare.com/fs_public_action?do=download_document&id=146280", "Indicatore di tempestività dei pagamenti 3° Trimetre 2026.pdf", "PDF"), Assert.Single(q3.Documents));
        Assert.Equal("2026-Q3", TitleParser.Period(q3.Title, PeriodKind.Quarter)?.ToString());

        var q2 = listing.Items[2];
        Assert.Equal(["XLSX", "PDF"], q2.Documents.Select(d => d.Format));
    }

    [Fact]
    public void Root_is_the_index_and_other_pages_are_not_listings()
    {
        Assert.Equal("https://comuneesempio.traspare.com/transparency", new TraspareAdapter().Root(new Uri("https://comuneesempio.traspare.com/transparency?area=1")).AbsoluteUri);
        Assert.False(TraspareAdapter.Read(new Uri("https://comuneesempio.traspare.com/transparency"), Page).Recognised);
        Assert.False(TraspareAdapter.Read(Section, "<html>Errore</html>").Recognised);
    }
}
