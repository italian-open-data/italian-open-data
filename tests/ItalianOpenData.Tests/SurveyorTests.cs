using System.Net;
using System.Text;
using ItalianOpenData.Survey;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

/// <summary>The survey of one municipality against fake sites.</summary>
public class SurveyorTests
{
    private const string Site = "https://www.comune.esempio.bt.it/";

    private sealed class FakeWeb(Dictionary<string, string> pages) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = pages.TryGetValue(request.RequestUri!.AbsoluteUri, out var html)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(html, Encoding.UTF8, "text/html") }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("not found") };
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }

    private static PlatformCatalog Catalog()
    {
        var map = YamlMap.Parse(new StringReader("""
            version: "1"
            platforms:
              - id: apkappa-hypersic
                name: APKAPPA Hypersic
                kind: transparency
                adapter: available
                match_html: ['/portale/trasparenza/trasparenzaamministrativa']
                match_link: ['/portale/trasparenza/trasparenzaamministrativa.aspx']
              - id: comweb
                name: ComWeb
                kind: transparency
                adapter: available
                match_html: ['/it-it/amministrazione-trasparente/bilanci/bilancio-preventivo']
              - id: isweb
                name: ISWEB
                kind: transparency
                adapter: available
                match_html: ['IsWeb, il cms', '/page/130/bilancio-preventivo-e-consuntivo']
                vendor_host: ['^(www\.)?isweb\.it$']
            """), PlatformCatalog.FileName, new Diagnostics());
        return PlatformCatalog.Parse(map!)!;
    }

    private static async Task<SurveyEntry> Survey(Dictionary<string, string> pages, string? known = null)
    {
        using var client = new HttpClient(new FakeWeb(pages));
        var surveyor = new Surveyor(client, Catalog(), new SurveyOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero, DnsOverHttps = null, KnownTransparency = known is null ? [] : new Dictionary<string, Uri> { ["110099"] = new(known) } },
            () => new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero), TextWriter.Null);
        return Assert.Single(await surveyor.RunAsync([new IpaMunicipality("110099", "Esempio", "c_x", Site)], CancellationToken.None));
    }

    private sealed class AlwaysBusy : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(request.RequestUri!.AbsolutePath == "/robots.txt" ? HttpStatusCode.NotFound : HttpStatusCode.TooManyRequests) { RequestMessage = request });
    }

    [Fact]
    public async Task The_sites_of_a_provider_that_keeps_asking_to_slow_down_are_left_for_the_next_run()
    {
        using var client = new HttpClient(new AlwaysBusy());
        var providers = new Providers(new ProviderOptions { Pauses = [TimeSpan.Zero] });
        var surveyor = new Surveyor(client, Catalog(), new SurveyOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero, DnsOverHttps = null, MaxParallel = 1 },
            () => new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero), TextWriter.Null, providers);

        var entries = await surveyor.RunAsync(
            [new IpaMunicipality("110001", "Primo", "c_a", "https://primo.fornitore.it/"), new IpaMunicipality("110002", "Secondo", "c_b", "https://secondo.fornitore.it/")], CancellationToken.None);

        // Only the one that was asked has a failure to remember.
        Assert.Equal(["110001"], entries.Select(e => e.IstatCode));
    }

    [Fact]
    public async Task A_page_that_only_points_to_the_portal_gives_way_to_the_portal()
    {
        var entry = await Survey(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Site] = """<html><body><a href="/novita/trasparenza-amministrativa/">Amministrazione trasparente</a></body></html>""",
            [Site + "novita/trasparenza-amministrativa/"] = """
                <html><body><main>
                <a href="https://retecivica.comune.esempio.bt.it/portale/trasparenza/trasparenzaamministrativa.aspx?P=6700">Trasparenza dal 01-02.2026</a>
                <a href="https://ww2.gazzettaamministrativa.it/opencms/esempio">Trasparenza sino al 31-01-2026</a>
                </main></body></html>
                """,
        });

        Assert.Equal("apkappa-hypersic", entry.TransparencyPlatform);
        Assert.Equal("https://retecivica.comune.esempio.bt.it/portale/trasparenza/trasparenzaamministrativa.aspx?P=6700", entry.TransparencyUrl);
    }

    [Theory]
    [InlineData("Tassi di assenza", "comweb", Site + "it-it/amministrazione-trasparente")] // its own index: the section
    [InlineData("Vai al portale", "?", "https://esempio.traspare.com/announcements")] // no index: the address in the record stays
    public async Task The_sites_own_index_wins_over_an_application_in_the_record(string third, string platform, string url)
    {
        var entry = await Survey(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Site] = """<html><body><a href="/it-it/amministrazione-trasparente">Amministrazione trasparente</a></body></html>""",
            [Site + "it-it/amministrazione-trasparente"] = $"""
                <html><body><a href="https://esempio.traspare.com/announcements">Gare</a>
                <a href="/it-it/amministrazione-trasparente/bilanci/bilancio-preventivo-e-consuntivo">Bilancio preventivo e consuntivo</a>
                <a href="/it-it/amministrazione-trasparente/personale/dotazione-organica">Dotazione organica</a>
                <a href="/it-it/amministrazione-trasparente/personale/x">{third}</a></body></html>
                """,
            ["https://esempio.traspare.com/announcements"] = "<html><body>Gare</body></html>",
        }, known: "https://esempio.traspare.com/announcements");

        Assert.Equal((platform, url), (entry.TransparencyPlatform ?? "?", entry.TransparencyUrl));
    }

    [Theory]
    [InlineData("https://trasparenza.comune.esempio.bt.it/")]
    [InlineData(null)]
    public async Task The_vendors_site_is_never_the_section(string? portal)
    {
        const string Vendor = "https://www.isweb.it/pagina83_amministrazione-trasparente-a-riuso.html";
        var pages = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Site] = $"""<html><body>{(portal is null ? "" : $"<a href='{portal}'>Amministrazione trasparente</a>")}<a href="{Vendor}">Amministrazione trasparente a riuso</a></body></html>""",
            [Vendor] = "<html>IsWeb, il cms per siti accessibili</html>",
            ["https://trasparenza.comune.esempio.bt.it/"] = """<html><body><a href="/page/130/bilancio-preventivo-e-consuntivo.html">Bilancio</a></body></html>""",
        };

        var entry = await Survey(pages, known: Vendor);

        Assert.Equal((portal, portal is null ? null : "isweb"), (entry.TransparencyUrl, entry.TransparencyPlatform));
    }

    [Fact]
    public async Task Follows_the_html_redirect_of_a_home_page_and_says_when_it_is_built_by_javascript()
    {
        var entry = await Survey(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Site] = """<html><head><meta http-equiv="refresh" content="0;URL=https://www.comune.esempio.bt.it/sito/"></head><body></body></html>""",
            [Site + "sito/"] = """<!doctype html><html><head><base href="/sito/"><script src="./assets/env.js"></script></head><body><app-root></app-root></body></html>""",
        });

        Assert.Equal(Site + "sito/", entry.Website);
        Assert.Equal("no_transparency_link", entry.Result);
        Assert.Contains("built by JavaScript", entry.Problem, StringComparison.Ordinal);
    }
}
