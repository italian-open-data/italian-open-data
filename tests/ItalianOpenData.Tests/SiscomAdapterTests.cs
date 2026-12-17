using ItalianOpenData.Discovery;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Model;

namespace ItalianOpenData.Tests;

public class SiscomAdapterTests
{
    private static readonly Uri Section = new("https://www.comune.esempio.fg.it/Menu?IDDettaglio=237177");

    // Excerpt of a section page.
    private const string Page = """
        <div id="ctl00_ContentPlaceHolder1_ctl00_SiscomVociMenu1_Panel3" class="Table3"> Descrizione
        <div class="card-body"> <a title="Scarica il file allegato" class="card-title" href="portals/1863/SiscomArchivio/8/Bilancio%20di%20previcione%202024-2026.zip" target="_blank"><i class='fa fa-file-archive m-1'></i><span>Bilancio di previsione 2024-2026 (5,68 MB - Pubblicato il 07/08/2025)</span></a><span class="card-text">Bilancio di previsione 2024-2026<br/></span> </div>
        <div class="card-body"> <a class="card-title" href="portals/1863/SiscomArchivio/8/rendiconto%202025.zip" target="_blank"><span>Rendiconto 2025 (3 MB - Pubblicato il 07/08/2026)</span></a> </div>
        <div class="card-body"> <a class="card-title" href="portals/1863/SiscomArchivio/8/Rendiconto%202022%20-%20Allegati.pdf"><span>RENDICONTO 2022 - Allegati (651,83 KB - Pubblicato il 01/06/2023)</span></a> </div>
        </div>
        <div id="ctl00_ContentPlaceHolder1_ctl00_SiscomVociMenu1_pnlVoci3">
        <a id="0" class="text-decoration-none title-large mb-3 d-block" href="Menu?IDDettaglio=331072">Bilancio Consuntivo 2018</a>
        <a href="Menu?IDDettaglio=331072">Bilancio Consuntivo 2018</a>
        </div>
        <div id="ctl00_ContentPlaceHolder1_ctl00_SiscomVociMenu1_pnlFinale"><span>Pagina aggiornata il 02/03/2026 18:30</span></div>
        """;

    [Fact]
    public void Reads_names_dates_and_formats_without_opening_the_files()
    {
        var listing = SiscomAdapter.Read(Section, Page);

        Assert.True(listing.Recognised);
        Assert.Equal(3, listing.Items.Count);
        var first = listing.Items[0];
        Assert.Equal("Bilancio di previsione 2024-2026", first.Title);
        Assert.Equal(new DateOnly(2025, 8, 7), first.PublishedOn);
        Assert.Equal(new DiscoveredDocument("https://www.comune.esempio.fg.it/portals/1863/SiscomArchivio/8/Bilancio%20di%20previcione%202024-2026.zip", "Bilancio di previsione 2024-2026", "ZIP"), Assert.Single(first.Documents));
        Assert.Equal("2025", TitleParser.Period(listing.Items[1].Title, PeriodKind.Year)?.ToString());
        Assert.Equal("PDF", listing.Items[2].Documents[0].Format);
    }

    [Fact]
    public void Lists_subsections_once()
    {
        var sub = Assert.Single(SiscomAdapter.Subsections(Page, Section));
        Assert.Equal("https://www.comune.esempio.fg.it/Menu?IDDettaglio=331072", sub.Url.AbsoluteUri);
        Assert.Equal("Bilancio Consuntivo 2018", sub.Name);
    }

    [Fact]
    public void A_subsection_adds_its_name_to_titles_that_lack_it()
    {
        var listing = SiscomAdapter.Read(Section, Page, "Conto annuale del personale");
        Assert.Equal("Bilancio di previsione 2024-2026 · Conto annuale del personale", listing.Items[0].Title);
    }

    [Fact]
    public void Other_pages_are_not_listings()
    {
        Assert.False(SiscomAdapter.Read(Section, "<html><body>Home</body></html>").Recognised);
    }

    [Fact]
    public void A_table_published_as_a_picture_in_the_description_is_a_publication()
    {
        const string page = """
            <div id="ctl00_ContentPlaceHolder1_ctl00_SiscomVociMenu1_Panel3" class="Table3"> <span id="Descrizione" class="title-xxlarge mb-3">Descrizione</span><span class="SiscomDescrizione2" style="display:inline-block;"><img src="portals/1995/SiscomImmaginiMenu/ImmagineNews_1995_30042026_141000_041.png" alt="1_trim_2026" width="1453" height="701" /><br /><br /></span>
            </div>
            <div id="ctl00_ContentPlaceHolder1_ctl00_SiscomVociMenu1_pnlVoci3"> </div>
            <div id="ctl00_ContentPlaceHolder1_ctl00_SiscomVociMenu1_pnlFinale"></div>
            """;
        var listing = SiscomAdapter.Read(Section, page, "1° trimestre 2026");

        var item = Assert.Single(listing.Items);
        Assert.Equal("1° trimestre 2026", item.Title);
        Assert.Equal("2026-Q1", TitleParser.Period(item.Title, PeriodKind.Quarter)?.ToString());
        var file = Assert.Single(item.Documents);
        Assert.Equal("https://www.comune.esempio.fg.it/portals/1995/SiscomImmaginiMenu/ImmagineNews_1995_30042026_141000_041.png", file.Url);
        Assert.Equal("PNG", file.Format);
    }

    [Theory]
    [InlineData("4° Trimestre 2024 - ANNO 2024", 2024)]
    [InlineData("Bilancio 2023-2025", 2025)]
    [InlineData("Atti generali", 0)]
    public void Subsections_are_ranked_by_the_latest_year_they_name(string name, int year) =>
        Assert.Equal(year, SiscomAdapter.LatestYear(name));
}
