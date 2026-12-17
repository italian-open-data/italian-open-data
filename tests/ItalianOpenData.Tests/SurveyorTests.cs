using System.Net;
using System.Text;
using ItalianOpenData.Survey;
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
            """), PlatformCatalog.FileName, new Diagnostics());
        return PlatformCatalog.Parse(map!)!;
    }

    private static async Task<SurveyEntry> Survey(Dictionary<string, string> pages)
    {
        using var client = new HttpClient(new FakeWeb(pages));
        var surveyor = new Surveyor(client, Catalog(), new SurveyOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero, DnsOverHttps = null },
            () => new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero), TextWriter.Null);
        return Assert.Single(await surveyor.RunAsync([new IpaMunicipality("110099", "Esempio", "c_x", Site)], CancellationToken.None));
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
