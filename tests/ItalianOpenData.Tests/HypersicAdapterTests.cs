using ItalianOpenData.Discovery.Adapters;

namespace ItalianOpenData.Tests;

public class HypersicAdapterTests
{
    private static readonly Uri Section = new("https://servizionline.example.it/cmsx/portale/trasparenza/trasparenzaamministrativadocs.aspx?R=1&CP=124");

    // The shape of a section page: an introduction with legal references, then groups of publications.
    private const string SectionHtml = """
        <html><body><nav><ul><li><a href="/cmsx/listaservizi.aspx">Servizi</a></li></ul></nav>
        <div id="ctl00_ctl00_area_main_ContentPlaceHolderContenuto_trasparenza_container_sidebar">
        <article title="Testo"><p><a href="http://www.normattiva.it/uri-res/N2Ls?urn:nir">Art. 4-bis</a></p></article>
        <article title="Documenti"><div class="accordion-item mb-2"><h3 class="accordion-header" id="heading1">
        <button class="accordion-button"><span class="d-flex flex-column"><span class="fs-5 text-uppercase">Dati sui pagamenti 2026</span></span></button></h3>
        <div class="accordion-collapse"><ul class="it-list">
        <li><div class="card"><div class="text-dark fs-6"> <p>File Scaricabili </p> </div>
        <span class="chip-label" style="font-size:small">Pubblicato il </span>
        <span class="chip-label" style="font-size:small">Aggiornato al 15/10/2026</span>
        <a href="trasparenzaamministrativadettaglio.aspx?CP=124&amp;CDOC=723" class="read-more">Vai alla scheda</a></div></li>
        </ul></div></div>
        <div class="accordion-item mb-2"><h3 class="accordion-header" id="heading2">
        <button class="accordion-button"><span class="d-flex flex-column"><span class="fs-5 text-uppercase">Anno 2024</span></span></button></h3>
        <div class="accordion-collapse"><ul class="it-list">
        <li><div class="card"><div class="text-dark fs-6"> <p>Rendiconto 2023</p> </div>
        <span class="chip-label">Pubblicato il 30/04/2024</span>
        <a href="trasparenzaamministrativadettaglio.aspx?CP=124&amp;CDOC=588" class="read-more">Vai alla scheda</a></div></li>
        <li><div class="card"><div class="text-dark fs-6"> <p>Anno 2024</p> </div>
        <a href="trasparenzaamministrativadettaglio.aspx?CP=124&amp;CDOC=589" class="read-more">Vai alla scheda</a></div></li>
        </ul></div></div></article></div></body></html>
        """;

    private const string DetailHtml = """
        <html><body><div id="x_trasparenza_container_sidebar">
        <article class="table-sanification-area mt-2" id="sidebar_art1_intestazione" title="Intestazione"><p>BILANCIO DI PREVISIONE 2026-2028</p></article>
        <article class="table-sanification-area mt-3" id="sidebar_art4_allegati" title="Allegati"><ul class="it-list">
        <li><a class="d-flex" target="_blank" href="/cmsx/portale/trasparenza/getfile.aspx?ref=14074">
        <div class="me-0"><svg class="icon"><use xlink:href="/cmsx/assets/sprites.svg#it-clip"></use></svg></div>
        <div class="text-dark fs-6 my-2 my-lg-0" style="flex: 80%"> Pagamenti I trimestre 2026 </div>
        <div class="text-end"><small class="metadata">Data di pubblicazione</small> <span>12/05/2026</span></div></a></li>
        <li><a class="d-flex" target="_blank" href="/cmsx/portale/trasparenza/getfile.aspx?ref=16268">
        <div class="text-dark fs-6 my-2 my-lg-0"> pagamenti_II_trim_2026.xlsx </div></a></li>
        </ul></article>
        <article id="other"><a href="getfile.aspx?ref=999">not an attachment</a></article></div></body></html>
        """;

    [Fact]
    public void Reads_the_publications_of_a_section_with_their_group()
    {
        var listing = HypersicAdapter.Read(Section, SectionHtml);
        Assert.True(listing.Recognised);
        Assert.Equal(3, listing.Items.Count);

        var first = listing.Items[0];
        Assert.Equal("File Scaricabili · Dati sui pagamenti 2026", first.Title);
        Assert.Equal(new DateOnly(2026, 10, 15), first.ModifiedOn);
        Assert.Null(first.PublishedOn);
        Assert.Equal("https://servizionline.example.it/cmsx/portale/trasparenza/trasparenzaamministrativadettaglio.aspx?CP=124&CDOC=723", first.DocumentsKey);

        // The title's own year comes first; a title that repeats its group is kept as it is.
        Assert.Equal("Rendiconto 2023 · Anno 2024", listing.Items[1].Title);
        Assert.Equal(new DateOnly(2024, 4, 30), listing.Items[1].PublishedOn);
        Assert.Equal("Anno 2024", listing.Items[2].Title);
    }

    [Fact]
    public void The_error_page_is_not_a_section()
    {
        var listing = HypersicAdapter.Read(Section, "<html><title>Errore</title><body>Si è verificato un errore</body></html>");
        Assert.False(listing.Recognised);
    }

    [Fact]
    public void An_empty_section_is_recognised()
    {
        var listing = HypersicAdapter.Read(Section, "<div id=\"a_trasparenza_container_sidebar\"><article title=\"Documenti\"></article></div>");
        Assert.True(listing.Recognised);
        Assert.Empty(listing.Items);
    }

    [Fact]
    public void Reads_the_files_of_a_publication()
    {
        var page = new Uri("https://servizionline.example.it/cmsx/portale/trasparenza/trasparenzaamministrativadettaglio.aspx?R=1&CP=124&CDOC=723");
        var documents = HypersicAdapter.Documents(DetailHtml, page).ToList();
        Assert.Equal(2, documents.Count);
        Assert.Equal("https://servizionline.example.it/cmsx/portale/trasparenza/getfile.aspx?ref=14074", documents[0].Url);
        Assert.Equal("Pagamenti I trimestre 2026", documents[0].Name);
        Assert.Null(documents[0].Format); // getfile.aspx says nothing: the weekly check finds the real format
        Assert.Equal("XLSX", documents[1].Format);
    }

    [Theory]
    [InlineData("BILANCIO DI PREVISIONE 2026-2028", "Bilancio di Previsione", "BILANCIO DI PREVISIONE 2026-2028")]
    [InlineData("File Scaricabili", "Dati sui pagamenti 2026", "File Scaricabili · Dati sui pagamenti 2026")]
    [InlineData("", "Anno 2025", "Anno 2025")]
    [InlineData("PIAO 2025", null, "PIAO 2025")]
    public void Combines_title_and_group(string title, string? group, string expected)
    {
        Assert.Equal(expected, HypersicAdapter.Combine(title, group));
    }
}

public class HypersicSubsectionTests
{
    [Fact]
    public void Lists_the_subsections_once_each_on_the_same_host()
    {
        const string html = """
            <article class="" id="sec3_sidebar_art3" title="Sottosezioni"><ul>
            <li><a href="trasparenzaamministrativadocs.aspx?CP=318"><span>Conto annuale del personale</span></a></li>
            <li><a href="trasparenzaamministrativadocs.aspx?CP=318">Conto annuale del personale</a></li>
            <li><a href="trasparenzaamministrativadocs.aspx?CP=319">Costo personale <b>tempo indeterminato</b></a></li>
            <li><a href="https://other.example.org/trasparenzaamministrativadocs.aspx?CP=1">elsewhere</a></li>
            </ul></article><article id="next"><a href="trasparenzaamministrativadocs.aspx?CP=999">not a subsection</a></article>
            """;
        var section = new Uri("https://portale.example.it/cmsx/portale/trasparenza/trasparenzaamministrativadocs.aspx?R=1&CP=317");
        var subsections = HypersicAdapter.Subsections(html, section).ToList();
        Assert.Equal(2, subsections.Count);
        Assert.Equal("https://portale.example.it/cmsx/portale/trasparenza/trasparenzaamministrativadocs.aspx?CP=318", subsections[0].Url.AbsoluteUri);
        Assert.Equal("Costo personale tempo indeterminato", subsections[1].Name);
    }

    [Fact]
    public void Publications_of_a_subsection_carry_its_name()
    {
        const string html = """
            <div id="a_trasparenza_container_sidebar"><ul><li><div class="text-dark fs-6"><p>Anno 2024</p></div>
            <a href="trasparenzaamministrativadettaglio.aspx?CP=318&amp;CDOC=5">Vai alla scheda</a></li></ul></div>
            """;
        var url = new Uri("https://portale.example.it/cmsx/portale/trasparenza/trasparenzaamministrativadocs.aspx?CP=318");
        var item = Assert.Single(HypersicAdapter.Read(url, html, "Conto annuale del personale").Items);
        Assert.Equal("Anno 2024 · Conto annuale del personale", item.Title);
    }
}
