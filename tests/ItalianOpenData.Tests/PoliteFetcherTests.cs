using System.Net;
using System.Text;
using ItalianOpenData.Web;

namespace ItalianOpenData.Tests;

public class PoliteFetcherTests
{
    /// <summary>Answers from a fixed map: a page, or a redirect to another address; like the real client, it follows no redirect itself.</summary>
    private sealed class Redirecting(Dictionary<string, (HttpStatusCode Status, string Body)> answers) : HttpMessageHandler
    {
        public List<string> Requested { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Requested.Add(url);
            var (status, body) = answers.TryGetValue(url, out var answer) ? answer : (HttpStatusCode.NotFound, "not found");
            var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "text/html"), RequestMessage = request };
            if ((int)status is >= 300 and < 400)
            {
                response.Headers.Location = new Uri(body, UriKind.RelativeOrAbsolute);
            }

            return Task.FromResult(response);
        }
    }

    [Fact]
    public async Task Follows_a_redirect_from_https_to_http_that_the_client_does_not()
    {
        var handler = new Redirecting(new()
        {
            ["https://www.comune.esempio.to.it/Menu?IDDettaglio=1"] = (HttpStatusCode.Found, "http://www.vendor.example/servizi/app/Home.aspx?Ce=x"),
            ["http://www.vendor.example/servizi/app/Home.aspx?Ce=x"] = (HttpStatusCode.OK, "<html>the list</html>"),
        });
        using var client = new HttpClient(handler);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });

        var page = await web.GetAsync(new Uri("https://www.comune.esempio.to.it/Menu?IDDettaglio=1"), CancellationToken.None);

        Assert.True(page.Ok);
        Assert.Equal("<html>the list</html>", page.Html);
        Assert.Equal("http://www.vendor.example/servizi/app/Home.aspx?Ce=x", page.FinalUrl!.AbsoluteUri);
    }

    /// <summary>A site whose robots.txt fails some times before it answers, and a page the HTTP client itself was sent to another site for.</summary>
    private sealed class Robots(int failures, string robots, string? sentTo = null) : HttpMessageHandler
    {
        private int _failures = failures;

        public int Pages { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/robots.txt")
            {
                if (sentTo is null || request.RequestUri.Host == new Uri(sentTo).Host)
                {
                    return _failures-- > 0
                        ? throw new HttpRequestException(HttpRequestError.ConnectionError, "reset")
                        : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(robots, Encoding.UTF8, "text/plain"), RequestMessage = request });
                }

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request });
            }

            Pages++;
            var final = sentTo is null ? request : new HttpRequestMessage(HttpMethod.Get, sentTo);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("the page", Encoding.UTF8, "text/html"), RequestMessage = final });
        }
    }

    private static Task<WebPage> Get(HttpMessageHandler handler) =>
        new PoliteFetcher(new HttpClient(handler), new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero }).GetAsync(new Uri("https://www.comune.esempio.bt.it/at"), CancellationToken.None);

    [Theory]
    [InlineData(1, "User-agent: *\nDisallow: /", false, true)] // asked again: it forbids
    [InlineData(1, "User-agent: *\nDisallow: /admin/", true, false)]
    [InlineData(2, "User-agent: *\nDisallow: /admin/", false, false)] // never known: not read, and not "forbidden"
    public async Task Nothing_is_read_until_robots_txt_is_known(int failures, string robots, bool ok, bool forbidden)
    {
        var site = new Robots(failures, robots);
        var page = await Get(site);
        Assert.Equal((ok, forbidden, ok ? 1 : 0), (page.Ok, page.RobotsBlocked, site.Pages));
        Assert.Equal(!ok && !forbidden, page.Problem?.StartsWith("connection refused or reset", StringComparison.Ordinal) ?? false);
    }

    [Theory]
    [InlineData("User-agent: *\nDisallow: /", false)]
    [InlineData("User-agent: *\nDisallow: /admin/", true)]
    public async Task The_site_a_page_sends_to_has_rules_of_its_own(string robots, bool ok)
    {
        var page = await Get(new Robots(0, robots, "https://portale.example.it/esempio/trasparenza"));
        Assert.Equal((ok, !ok, "portale.example.it"), (page.Ok, page.RobotsBlocked, page.FinalUrl!.Host));
        Assert.Equal(ok ? "the page" : null, page.Html);
    }

    [Fact]
    public async Task Stops_following_redirects_after_a_few()
    {
        var answers = new Dictionary<string, (HttpStatusCode, string)>();
        for (var i = 0; i < 10; i++)
        {
            answers[$"https://loop.example/{i}"] = (HttpStatusCode.Found, $"https://loop.example/{i + 1}");
        }

        var handler = new Redirecting(answers);
        using var client = new HttpClient(handler);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });

        var page = await web.GetAsync(new Uri("https://loop.example/0"), CancellationToken.None);

        Assert.False(page.Ok);
        Assert.Equal(1 + PoliteFetcher.MaxManualRedirects, handler.Requested.Count(u => !u.EndsWith("robots.txt", StringComparison.Ordinal)));
    }
}
