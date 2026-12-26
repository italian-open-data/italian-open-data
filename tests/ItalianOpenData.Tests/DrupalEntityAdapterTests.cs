using ItalianOpenData.Discovery.Adapters;

namespace ItalianOpenData.Tests;

public class DrupalEntityAdapterTests
{
    private static readonly Uri Section = new("https://www.comune.esempio.pd.it/bilanci");

    private static DrupalEntityAdapter.Entity Page(string fields) =>
        DrupalEntityAdapter.Parse($$"""{"data":{"type":"information","title":"Bilanci","changed":"2026-01-09T10:24:09+00:00",{{fields}} } }""", Section)!;

    private static string Text(string html) => $$"""{"type":"text","text_body":{"value":"no","processed":{{System.Text.Json.JsonSerializer.Serialize(html)}}} }""";

    [Fact]
    public void The_data_of_a_page_are_asked_by_its_path() =>
        Assert.Equal("https://www.comune.esempio.pd.it/api/entity?path=/bilanci", DrupalEntityAdapter.Data(new Uri(Section + "/")).AbsoluteUri);

    [Fact]
    public void The_pages_below_are_in_the_lists_wherever_their_address_is()
    {
        var page = Page("""
            "information_partials":[{"type":"information_loader","information_loader_informazioni":[
              {"title":"Bilancio preventivo e consuntivo ","created":"2024-04-15T10:53:19+00:00","path":{"alias":"/bilancio-preventivo-e-consuntivo"},"information_partials":[{"type":"information_loader"}]},{"title":"Senza pagina","path":{"alias":null}}]}]
            """);

        var (link, created, hasList) = Assert.Single(page.Below);
        Assert.Equal((new DateOnly(2024, 4, 15), true), (created!.Value, hasList));
        Assert.Equal(("Bilancio preventivo e consuntivo", "https://www.comune.esempio.pd.it/bilancio-preventivo-e-consuntivo"), (link.Text, link.Url.AbsoluteUri));
        Assert.Equal("<ul><li><a href=\"https://www.comune.esempio.pd.it/bilancio-preventivo-e-consuntivo\">Bilancio preventivo e consuntivo</a></li></ul>", DrupalEntityAdapter.Index([link, link]));
        Assert.Equal(new DateOnly(2026, 1, 9), page.Changed);
    }

    [Fact]
    public void A_file_takes_the_year_written_above_it()
    {
        var page = Page($$"""
            "information_partials":[{{Text("<div><strong>Anno 2026</strong></div><a href=\"/sites/default/files/2026-02/a.pdf\"><strong>GENNAIO</strong></a><p><b>2025</b></p><a href=\"/sites/default/files/2025-02/b.csv\">GENNAIO</a><a href=\"/altra-pagina\">Archivio</a><a href=\"https://altrove.example.org/x\">Altrove</a><a href=\"/argomenti/bilancio\">Bilancio</a>")}}]
            """);

        Assert.Equal([("GENNAIO", "Anno 2026", "PDF"), ("GENNAIO", "2025", "CSV")], page.Files.Select(f => (f.Name, f.Heading!, f.Format!)));
        Assert.Equal(["Archivio"], page.Linked.Select(l => l.Text));
    }

    [Fact]
    public void Attachments_and_the_files_of_a_document_are_files()
    {
        var page = Page("""
            "field_documenti":[{"fid":1,"furl":"https://www.comune.esempio.pd.it/sites/default/files/dup.pdf","fname":"DUP 2026-2028"}],
            "information_partials":[{"type":"attachments","attachments_attachments":[{"field_descrizione":null,"field_media_file":{"filename":"piano 2026.ods","uri":{"value":"public://x","url":"/sites/default/files/2026-11/piano%202026.ods"}}}]}]
            """);

        Assert.Equal(
            [("DUP 2026-2028", "https://www.comune.esempio.pd.it/sites/default/files/dup.pdf", "PDF"), ("piano 2026.ods", "https://www.comune.esempio.pd.it/sites/default/files/2026-11/piano%202026.ods", "ODS")],
            page.Files.Select(f => (f.Name, f.Url, f.Format!)));
    }

    [Fact]
    public void Links_written_inside_other_links_are_put_right()
    {
        var html = """<p>&lt;a href=&quot;<a href="http://www.esempio.it/files/bilancio.pdf&quot;&gt;Bilancio">http://www.esempio.it/files/bil…</a> 2020&lt;/a&gt;</p>""";

        var file = Assert.Single(Page($"\"information_body\":{{\"processed\":{System.Text.Json.JsonSerializer.Serialize(html)}}}").Files);

        Assert.Equal(("Bilancio 2020", "http://www.esempio.it/files/bilancio.pdf"), (file.Name, file.Url));
    }

    [Fact]
    public void Figures_written_in_a_page_say_what_they_are_and_of_when()
    {
        var html = "<p>ai sensi del DPCM 22 settembre 2014</p><p><strong>Anno 2026</strong>&nbsp;- INDICATORE TRIMESTRALE</p><ul><li>I trimestre : -15,64*</li><li>II trimestre : -19,17*</li><li>III trimestre: -18,94*</li></ul>"
            + "<table><tr><td>data di riferimento</td><td>totale debito</td></tr><tr><td>31/03/2026</td><td>0</td></tr><tr><td>30/06/2026</td><td>0</td></tr></table>";

        Assert.Equal(
            ["Indicatore di tempestività dei pagamenti I trimestre 2026", "Indicatore di tempestività dei pagamenti II trimestre 2026", "Indicatore di tempestività dei pagamenti III trimestre 2026", "Ammontare complessivo dei debiti e numero delle imprese creditrici 2026"],
            Page($"\"information_partials\":[{Text(html)}]").Figures);
        Assert.Empty(DrupalEntityAdapter.FiguresIn("<p>Anno 2026: I trimestre in pubblicazione</p>"));
        Assert.Empty(DrupalEntityAdapter.FiguresIn("<table><tr><td>Parere 12/2026</td><td>debiti fuori bilancio</td></tr></table>"));
    }

    [Fact]
    public void A_file_whose_text_is_its_address_takes_its_name() =>
        Assert.Equal("Parere 12 2026.pdf", Assert.Single(Page($"\"information_partials\":[{Text("<a href=\"/sites/default/files/Parere_12_2026.pdf\">https://www.comune.esempio.pd.it/sites/default/fi…</a>")}]").Files).Name);

    [Fact]
    public void A_grant_keeps_its_year_and_never_a_name()
    {
        var page = Page($$""" "information_partials":[{{Text("<a href=\"/sites/default/files/2026-06/Associazione_Mario_Rossi.pdf\">Associazione Mario Rossi</a>")}}] """);

        var item = Assert.Single(DrupalEntityAdapter.Grants(page, Section));

        Assert.Equal(("Atti di concessione 2026", Section.AbsoluteUri, "PDF"), (item.Title, item.Documents[0].Url, item.Documents[0].Format));
        Assert.DoesNotContain("Rossi", item.Text + item.Documents[0].Name, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Not found")]
    [InlineData("""{"message":"no"}""")]
    [InlineData("""{"data":[]}""")]
    public void Any_other_answer_is_no_page(string json) => Assert.Null(DrupalEntityAdapter.Parse(json, Section));
}
