using ItalianOpenData.Discovery.Adapters;

namespace ItalianOpenData.Tests;

public class ActaGovAdapterTests
{
    private static readonly Uri Section = new("https://comune.esempio.accessocivico.it/amministrazione_trasparente.php?category=13&subcategory=40");
    private static readonly Uri Data = new("https://comune.esempio.accessocivico.it/api/amministrazione_trasparente.php?category=13&subcategory=40");

    [Fact]
    public void The_json_of_a_section_gives_title_date_and_files()
    {
        var item = Assert.Single(ActaGovAdapter.Read("""
            {"sottosezione_primo_livello":"Bilanci","data":[{"oggetto":"RENDICONTO  2025 &amp; allegati","data":"11/08/2026","descrizione":"",
              "allegati":"https://comune.esempio.accessocivico.it/files/13/entrate, spese 2025.PDF,https://comune.esempio.accessocivico.it/files/13/dati.xlsx"},{"oggetto":"","allegati":""}]}
            """, Data, Section)!);

        Assert.Equal(("RENDICONTO 2025 & allegati", new DateOnly(2026, 8, 11)), (item.Title, item.PublishedOn!.Value));
        Assert.Equal([("entrate, spese 2025.PDF", "PDF"), ("dati.xlsx", "XLSX")], item.Documents.Select(d => (d.Name, d.Format!)));
        Assert.Equal("https://comune.esempio.accessocivico.it/files/13/entrate,%20spese%202025.PDF", item.Documents[0].Url);
    }

    [Fact]
    public void A_grant_keeps_its_year_and_never_a_name()
    {
        var item = Assert.Single(ActaGovAdapter.Read("""
            {"data":[{"oggetto":"Contributo a Rossi","data":"21/05/2025","allegati":"https://comune.esempio.accessocivico.it/files/12/rossi.pdf","specific_data":{"benficiario":"Rossi","importo":"10"}}]}
            """, Data, Section)!);

        Assert.Equal("Atti di concessione 2025", item.Title);
        Assert.Equal([Data.AbsoluteUri, Section.AbsoluteUri], item.Documents.Select(d => d.Url));
    }

    [Theory]
    [InlineData("<html>")]
    [InlineData("[]")]
    public void Another_answer_is_not_a_section(string answer) => Assert.Null(ActaGovAdapter.Read(answer, Data, Section));

    [Theory]
    [InlineData("https://comune.esempio.accessocivico.it/")]
    [InlineData("https://comune.esempio.accessocivico.it/amministrazione_trasparente")]
    public void The_index_is_always_the_same_page(string address) =>
        Assert.Equal("https://comune.esempio.accessocivico.it/amministrazione_trasparente.php", new ActaGovAdapter().Root(new Uri(address)).AbsoluteUri);
}
