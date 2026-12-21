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
