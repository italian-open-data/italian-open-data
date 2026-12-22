using System.Net;
using System.Text;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Discovery;
using ItalianOpenData.Survey;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

public class SiscomBilanciTests
{
    private const string Base = "http://www.servizipubblicaamministrazione.it/cms/pubblicazioni/Home/tabid/21138/Default.aspx";

    // Excerpts of the portal (December 2026), "Comune di Santena".
    private static string Index(params int[] years) =>
        "<div class=\"DnnModule DnnModule-SiscomBilanciTrasparenza DnnModule-44165\">"
        + string.Concat(years.Select(y => $"""<a class="SiscomTitolo" href="{Base}?Ente=Comune di Esempio&amp;Anno={y}" style="display:inline-block;width:450px;">Bilancio {y}</a>"""))
        + "<a href=\"javascript:history.back()\">Indietro</a></div>";

    private static string Year(int y) => $"""
        <div class="DnnModule DnnModule-SiscomBilanciTrasparenza DnnModule-44165"> Bilancio {y}
        <a class="SiscomTitolo" href="{Base}?Ente=Comune di Esempio&amp;Anno={y}&amp;Tipo=BILANCIO CONSOLIDATO">BILANCIO CONSOLIDATO {y}</a>
        <a class="SiscomTitolo" href="{Base}?Ente=Comune di Esempio&amp;Anno={y}&amp;Tipo=BILANCIO CONSUNTIVO">RENDICONTO AL BILANCIO {y}</a>
        <a class="SiscomTitolo" href="{Base}?Ente=Comune di Esempio&amp;Anno={y}&amp;Tipo=BILANCIO PREVENTIVO">BILANCIO TRIENNALE {y}-{y + 2}</a></div>
        """;

    private static string Kind(int y, string kind, string prefix) => $"""
        <div class="DnnModule DnnModule-SiscomBilanciTrasparenza DnnModule-44165"> {kind} {y}
        <a class="SiscomTitolo" href="https://www.servizipubblicaamministrazione.it/bilanci/Comune%20di%20Esempio/{y}/{kind.Replace(" ", "%20")}/{prefix}-{y}-Nota%20Integrativa.PDF" target="_blank">Nota Integrativa.PDF</a><span><br /></span>
        <a class="SiscomTitolo" href="https://www.servizipubblicaamministrazione.it/bilanci/Comune%20di%20Esempio/{y}/{kind.Replace(" ", "%20")}/{prefix}-{y}-Allegato1%20(Formato%20.xls).XLS" target="_blank">Allegato1 (Formato .xls).XLS</a></div>
        """;

    [Fact]
    public void Finds_the_portal_a_section_links_whatever_the_address()
    {
        var section = new Uri("https://www.comune.esempio.to.it/Menu?IDDettaglio=1");

        var plain = SiscomBilanci.Link($"""<a class="card-title" href="{Base}?Ente=Comune di Esempio" target="_self">Bilanci</a>""", section);
        var mirror = SiscomBilanci.Link("""<a href="http://www.siscom.sm/cms/pubblicazioni/Home/tabid/21138/Default.aspx?Ente=Comune d&#39;Esempio&amp;Anno=2024">2024</a>""", section);

        Assert.Equal("https://www.servizipubblicaamministrazione.it/cms/pubblicazioni/Home/tabid/21138/Default.aspx?Ente=Comune%20di%20Esempio", plain!.AbsoluteUri);
        Assert.Equal("https://www.servizipubblicaamministrazione.it/cms/pubblicazioni/Home/tabid/21138/Default.aspx?Ente=Comune%20d%27Esempio", mirror!.AbsoluteUri);
        // CIC: single quotes around the address, which may hold an apostrophe.
        Assert.EndsWith("?Ente=Comune%20di%20Esempio", SiscomBilanci.Link($"<a href='{Base}?Ente=Comune%20di%20Esempio' title='Bilanci'>Bilanci</a>", section)!.OriginalString, StringComparison.Ordinal);
        Assert.EndsWith("?Ente=Comune%20d%27Esempio", SiscomBilanci.Link($"<a href=\"{Base}?Ente=Comune d'Esempio\" title=\"Bilanci\">Bilanci</a>", section)!.OriginalString, StringComparison.Ordinal);
        Assert.Null(SiscomBilanci.Link("""<a href="https://www.comune.esempio.to.it/Menu?IDDettaglio=2">Bilancio</a>""", section));
    }

    [Fact]
    public void Lists_years_newest_first_and_names_the_kinds_the_catalog_knows()
    {
        var years = SiscomBilanci.YearLinks(Index(2021, 2027, 2024), new Uri(Base));

        Assert.Equal([2027, 2024, 2021], years.Select(y => y.Year));
        Assert.Equal("Bilancio di previsione 2025", SiscomBilanci.Title("BILANCIO PREVENTIVO", 2025));
        Assert.Equal("Rendiconto 2025", SiscomBilanci.Title("BILANCIO CONSUNTIVO", 2025));
        Assert.Null(SiscomBilanci.Title("BILANCIO CONSOLIDATO", 2025));
    }

    [Fact]
    public async Task Reads_the_newest_years_forecast_and_statement_never_the_consolidated_budget()
    {
        var portal = new Portal();
        using var client = new HttpClient(portal);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });

        var listing = await SiscomBilanci.ReadAsync(web, new Uri($"{Base}?Ente=Comune%20di%20Esempio"), null, CancellationToken.None);

        Assert.True(listing.Recognised);
        Assert.Equal(
            ["Rendiconto 2027", "Bilancio di previsione 2027", "Rendiconto 2026", "Bilancio di previsione 2026", "Rendiconto 2025", "Bilancio di previsione 2025"],
            listing.Items.Select(i => i.Title));
        Assert.Equal(["PDF", "XLS"], listing.Items[1].Documents.Select(d => d.Format));
        Assert.Equal("Nota Integrativa.PDF", listing.Items[1].Documents[0].Name);
        Assert.DoesNotContain(portal.Asked, a => a.Contains("CONSOLIDATO", StringComparison.Ordinal) || a.Contains("Anno=2024", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_budget_section_leads_to_the_portal_and_another_section_does_not()
    {
        static string Section(string title) => $"""
            <span id="ctl00_ContentPlaceHolder1_ctl00_SiscomVociMenu1_LabelTitolo3" class="TitoloVociMenu ">{title}</span>
            <div id="ctl00_ContentPlaceHolder1_ctl00_SiscomVociMenu1_Panel3" class="Table3"> Collegamenti
            <a class="card-title" href="{Base}?Ente=Comune di Esempio" target="_self">Bilancio on line</a></div>
            <div id="ctl00_ContentPlaceHolder1_ctl00_SiscomVociMenu1_pnlFinale"></div>
            """;
        var portal = new Portal();
        using var client = new HttpClient(portal);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var url = new Uri("https://www.comune.esempio.to.it/Menu?IDDettaglio=1");

        var budget = await new SiscomAdapter().ReadSectionAsync(web, url, Section("Bilancio preventivo e consuntivo"), CancellationToken.None);
        var payments = await new SiscomAdapter().ReadSectionAsync(web, url, Section("Dati sui pagamenti"), CancellationToken.None);
        var direct = await new SiscomAdapter().ReadSectionAsync(web, url, Index(2025), CancellationToken.None);

        Assert.Equal(6, budget.Items.Count);
        Assert.True(payments.Recognised);
        Assert.Empty(payments.Items);
        Assert.Equal(["Rendiconto 2025", "Bilancio di previsione 2025"], direct.Items.Select(i => i.Title));
    }

    [Fact]
    public async Task A_budget_section_with_older_files_of_its_own_also_reads_the_portal()
    {
        const string section = $"""
            <span id="ctl00_ContentPlaceHolder1_ctl00_SiscomVociMenu1_LabelTitolo3" class="TitoloVociMenu ">Bilancio preventivo e consuntivo</span>
            <div id="ctl00_ContentPlaceHolder1_ctl00_SiscomVociMenu1_Panel3" class="Table3">
            <a href="portals/1/SiscomArchivio/8/Rendiconto2015.pdf">Rendiconto 2015 (1,2 MB - Pubblicato il 30/04/2016)</a>
            <a href="{Base}?Ente=Comune di Esempio">Bilancio on line</a></div>
            <div id="ctl00_ContentPlaceHolder1_ctl00_SiscomVociMenu1_pnlFinale"></div>
            """;
        using var client = new HttpClient(new Portal());
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });

        var listing = await new SiscomAdapter().ReadSectionAsync(web, new Uri("https://www.comune.esempio.to.it/Menu?IDDettaglio=1"), section, CancellationToken.None);

        Assert.Equal(7, listing.Items.Count);
        Assert.Contains(listing.Items, i => i.Title == "Rendiconto 2015");
        Assert.Contains(listing.Items, i => i.Title == "Rendiconto 2025");
    }

    [Theory]
    [InlineData(true)] // the index of the sections links the portal itself (ComWeb)
    [InlineData(false)] // the section's page links it (CIC, MyCity)
    public async Task The_portal_is_read_whatever_platform_links_it(bool direct)
    {
        const string link = $"<a href=\"{Base}?Ente=Comune di Esempio\">Bilancio preventivo e consuntivo</a>";
        var portal = new Portal
        {
            Site =
            {
                ["https://www.comune.esempio.no.it/at"] = $"<main>{(direct ? link : "<a href=\"/at/bilanci\">Bilancio preventivo e consuntivo</a>")}</main>",
                ["https://www.comune.esempio.no.it/at/bilanci"] = $"<main>{link}</main>",
            },
        };
        using var client = new HttpClient(portal);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var map = YamlMap.Parse(new StringReader("""
            version: "1"
            datasets:
              - dataset: A01
                sections: ["Bilanci > Bilancio preventivo e consuntivo"]
                include: 'previsio'
              - dataset: A02
                sections: ["Bilanci > Bilancio preventivo e consuntivo"]
                include: 'rendicont'
            """), TransparencySections.FileName, new Diagnostics());
        var discoverer = new Discoverer(web, [new EmptyAdapter()], TransparencySections.Parse(map!, Fixtures.Catalog())!, Fixtures.Catalog(), new DiscoveryOptions(),
            () => new DateTimeOffset(2026, 12, 22, 0, 0, 0, TimeSpan.Zero), TextWriter.Null);

        var result = await discoverer.DiscoverAsync(new SurveyEntry
        {
            IstatCode = "003999", Name = "Esempio", Result = "known_platform", TransparencyPlatform = "empty", TransparencyUrl = "https://www.comune.esempio.no.it/at",
        }, CancellationToken.None);

        Assert.Equal(["found", "found"], result.Datasets.Select(d => d.Outcome));
        Assert.Equal("Bilancio di previsione 2027", result.Datasets[0].Editions[0].Items[0].Title);
        Assert.Equal(portal.Asked.Count, portal.Asked.Distinct().Count());
    }

    /// <summary>A platform whose section pages hold no document of their own.</summary>
    private sealed class EmptyAdapter : ITransparencyAdapter
    {
        public string PlatformId => "empty";

        public Uri Root(Uri transparencyUrl) => transparencyUrl;

        public Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken) =>
            Task.FromResult(new SectionListing { Url = sectionUrl, Recognised = true });

        public Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    /// <summary>The portal's pages by year and kind; robots.txt is not there (everything allowed).</summary>
    private sealed class Portal : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        /// <summary>Pages of the municipality's own site.</summary>
        public Dictionary<string, string> Site { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = Uri.UnescapeDataString(request.RequestUri!.AbsoluteUri);
            Asked.Add(url);
            var anno = url.Split("Anno=") is [_, var a, ..] ? int.Parse(a[..4]) : 0;
            var html = Site.TryGetValue(url, out var own) ? own
                : !url.Contains("/cms/pubblicazioni/", StringComparison.Ordinal) ? null
                : url.Contains("Tipo=BILANCIO PREVENTIVO", StringComparison.Ordinal) ? Kind(anno, "BILANCIO PREVENTIVO", "BilancioPreventivo")
                : url.Contains("Tipo=BILANCIO CONSUNTIVO", StringComparison.Ordinal) ? Kind(anno, "BILANCIO CONSUNTIVO", "BilancioConsuntivo")
                : url.Contains("Tipo=", StringComparison.Ordinal) ? Kind(anno, "BILANCIO CONSOLIDATO", "BilancioConsolidato")
                : anno > 0 ? Year(anno)
                : Index(2024, 2025, 2026, 2027);
            var response = html is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("not found") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(html, Encoding.UTF8, "text/html") };
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }
}
