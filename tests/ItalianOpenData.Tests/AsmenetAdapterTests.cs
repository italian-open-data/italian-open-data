using ItalianOpenData.Discovery;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Model;

namespace ItalianOpenData.Tests;

public class AsmenetAdapterTests
{
    private static readonly Uri Section = new("https://trasparenzaesempio.asmenet.it/index.php?action=index&p=337");

    // Excerpt of a section page: subsections and a table in the content column, the whole tree in the right column.
    private const string Page = """
        <meta name="generator" content="AV2 Framework" />
        <div id="col1"><h2 class="titolo">Bilancio Preventivo e Consuntivo</h2>
        <ul class="liv0"><li><a href="index.php?action=index&amp;p=418" title="Bilancio consuntivo">Bilancio consuntivo</a></li>
        <li><a href="index.php?action=index&amp;p=417">Bilancio preventivo</a></li>
        <li><a href="index.php?action=index&amp;p=501">Rendiconti 2015</a></li>
        <li><a href="index.php?action=index&amp;p=502">Rendiconti 2019</a></li></ul>
        <table id="tabella_risultati" pageRows="5" class="tablesorter"><thead><tr><th>Data di pubblicazione</th><th>Data di aggiornamento</th><th>Descrizione Obbligo</th><th>Oggetto</th><th>Note</th><th>Elenco Documenti</th></tr></thead>
        <tr><td>  <p class="ogg_table"/>29/04/2025<br/></td><td>  <p class="ogg_table"/>//<br/></td><td>  <p class="ogg_table"/>Bilancio consuntivo<br/></td><td>  <p class="ogg_table"/><p>Rendiconto di gestione per l'esercizio 2024</p><br/></td><td>  <p class="ogg_table"/>Rendiconto 2024<br/></td>
        <td><div id="Allegato"><a target="_blank" href="index.php?action=index&amp;p=337&amp;event=vediallegato&amp;id=503&amp;seq=fileupload&amp;allegato=fileupload&amp;bid=768">DC72025.pdf</a></div> <br/>
        <div id="Allegato"><a target="_blank" href="index.php?action=index&amp;p=337&amp;event=vediallegato&amp;id=503&amp;seq=fileupload_1&amp;allegato=fileupload&amp;bid=768">Prospetto.xlsx</a></div></td></tr>
        <tr><td>  <p class="ogg_table"/>13/07/2023<br/></td><td>  <p class="ogg_table"/>04/09/2023<br/></td><td>  <p class="ogg_table"/>Bilancio preventivo<br/></td><td>  <p class="ogg_table"/><p>&nbsp;Bilancio di previsione 2023-2025</p><br/></td><td>  <p class="ogg_table"/><br/></td><td></td></tr>
        </table><a href="index.php?action=index&amp;p=337&amp;event=esportaXLS"></a>
        </div>
        <div id="col3"><ul><li><a href="index.php?action=index&amp;p=277">Disposizioni Generali</a></li><li><a href="index.php?action=index&amp;p=1">Amministrazione Trasparente</a></li></ul></div>
        """;

    [Fact]
    public void Reads_the_rows_with_dates_and_files()
    {
        var listing = AsmenetAdapter.Read(Section, Page);

        Assert.True(listing.Recognised);
        Assert.Equal(2, listing.Items.Count);
        var first = listing.Items[0];
        Assert.Equal("Rendiconto di gestione per l'esercizio 2024", first.Title);
        Assert.Equal("Rendiconto 2024", first.Content);
        Assert.Equal(new DateOnly(2025, 4, 29), first.PublishedOn);
        Assert.Null(first.ModifiedOn);
        Assert.Equal(["DC72025.pdf", "Prospetto.xlsx"], first.Documents.Select(d => d.Name));
        Assert.Equal("https://trasparenzaesempio.asmenet.it/index.php?action=index&p=337&event=vediallegato&id=503&seq=fileupload&allegato=fileupload&bid=768", first.Documents[0].Url);

        var second = listing.Items[1];
        Assert.Equal("Bilancio di previsione 2023-2025", second.Title);
        Assert.Equal(new DateOnly(2023, 9, 4), second.ModifiedOn);
        Assert.Empty(second.Documents);
    }

    [Fact]
    public void Subsections_come_from_the_content_column_undated_first_then_newest()
    {
        var names = AsmenetAdapter.Subsections(Page, Section).Select(s => s.Name).ToList();
        Assert.Equal(["Bilancio consuntivo", "Bilancio preventivo", "Rendiconti 2019", "Rendiconti 2015"], names);
    }

    [Fact]
    public void A_row_read_in_a_subsection_carries_its_name_when_the_title_lacks_it()
    {
        var listing = AsmenetAdapter.Read(new Uri("https://x.asmenet.it/index.php?action=index&p=543"), Page, "Indicatore trimestrale");
        Assert.Equal("Rendiconto di gestione per l'esercizio 2024 · Indicatore trimestrale", listing.Items[0].Title);
    }

    [Fact]
    public void A_page_of_another_platform_is_not_recognised() =>
        Assert.False(AsmenetAdapter.Read(Section, "<html><body>other</body></html>").Recognised);

    [Fact]
    public void Root_is_the_home_of_the_portal() =>
        Assert.Equal("http://trasparenzacaloveto.asmenet.it/", new AsmenetAdapter().Root(new Uri("http://trasparenzacaloveto.asmenet.it/index.php?action=index&p=368")).AbsoluteUri);

    [Fact]
    public void Act_numbers_beyond_next_year_are_not_periods()
    {
        Assert.Null(TitleParser.Exact("Determina n. 2099 contributo", PeriodKind.Year));
        Assert.Equal(new Period(PeriodKind.Year, 2025, 0), TitleParser.Exact("Determina n. 2081 del contributo 2025", PeriodKind.Year));
    }

    [Fact]
    public void A_main_section_may_be_one_list_without_subsections()
    {
        const string List = """<div id="col1"><h2>Opere Pubbliche</h2><table id="tabella_risultati"></table></div><div id="col3"><a href="index.php?action=index&amp;p=277">Disposizioni Generali</a></div>""";

        Assert.True(new AsmenetAdapter().ListsWithoutSubsections(List, Section));
        Assert.False(new AsmenetAdapter().ListsWithoutSubsections(Page, Section));
        Assert.False(new AsmenetAdapter().ListsWithoutSubsections("""<div id="col1"><h2>Servizi Erogati</h2></div>""", Section));
    }
}
