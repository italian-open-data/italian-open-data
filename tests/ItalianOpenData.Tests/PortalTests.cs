using System.Net;
using System.Text;
using System.Text.Json;
using ItalianOpenData.Checks;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.National;
using ItalianOpenData.Scoring;
using ItalianOpenData.Site;
using ItalianOpenData.Util;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

/// <summary>The links to the national portals: shown apart, never counted as something we found.</summary>
public class PortalTests
{
    private static readonly Portal Board = new("board", "Cruscotto", "AgID", "CC-BY-4.0", "https://board.example/", "https://board.example/town.html?istat={istat}#{topic}");

    private static readonly PortalCatalog Portals = new()
    {
        Links = new Dictionary<string, PortalLink>
        {
            ["A03"] = new(Board, "A03", "payments", "MEF", "Payments, <only> totals", null),
            ["C15"] = new(Board, "C15", "incomes", "Finance", "Incomes", null),
            ["C19"] = new(Board, "C19", "health", "Health", "Hospitals", null, Everywhere: false),
        },
    };

    private static DatasetScore Dataset(string id, string status, string holder = "municipality") => new()
    {
        Id = id,
        Category = id[..1],
        Title = id,
        Frequency = "annual",
        Priority = "high",
        Holder = holder,
        CountsForPublicationIndex = holder == "municipality",
        Status = status,
        AvailableAnywhere = status == "published",
    };

    private static SitePages.Inputs Inputs(params DatasetScore[] datasets) => new(
        new ScoresFile
        {
            MethodVersion = "0.2",
            CatalogVersion = "0.1",
            GeneratedAt = DateTimeOffset.UnixEpoch,
            ReferenceDate = new DateOnly(2026, 12, 26),
            Municipalities = [new MunicipalityScore { IstatCode = "071020", Name = "Cerignola", Province = "Foggia", Region = "Puglia", SizeClass = "medium", Datasets = [.. datasets] }],
        },
        Repository: null, new StateFile(), Survey: null, Discoveries: null, Platforms: null, RepositoryUrl: null)
    {
        Portals = Portals,
    };

    private static string Page(SitePages.Inputs input) => SitePages.Municipality(input, input.Scores.Municipalities[0]);

    [Theory]
    [InlineData("nn", "else", 0, 2)] // the icon lights up in another colour, and the count of the municipality stays 0
    [InlineData("--", "else", 0, 2)]
    [InlineData("on", "part", 1, 1)] // what opens already needs no portal
    [InlineData("oo", "full", 2, 0)]
    [InlineData("xx", "closed", 0, 2)] // there, but closed: it stays in sight
    [InlineData("/n", "else", 0, 1)] // what does not apply has nothing to look up
    public void A_portal_is_counted_apart(string states, string css, int open, int elsewhere)
    {
        var theme = new Theme("budget", "Budget", null, false, [0, 1]);
        var count = Themes.Count(theme, states.Select(c => (DatasetState)c).ToList(), new HashSet<int> { 0, 1 });
        Assert.Equal((css, open, elsewhere), (count.Css, count.Open, count.Elsewhere));
        Assert.Equal(0, Themes.Count(theme, states.Select(c => (DatasetState)c).ToList()).Elsewhere);
    }

    [Fact]
    public void The_page_leads_to_the_portal_and_says_whose_the_data_are()
    {
        var html = Page(Inputs(Dataset("A03", "missing"), Dataset("A04", "missing")));
        Assert.Contains("href=\"https://board.example/town.html?istat=071020#payments\"", html, StringComparison.Ordinal);
        Assert.Contains(">look it up on Cruscotto</a><small>data: MEF</small>", html, StringComparison.Ordinal);
        Assert.Contains("0 of 2<small class=\"e\">1 more on Cruscotto</small>", html, StringComparison.Ordinal);
        Assert.Contains("looked for, not there", html, StringComparison.Ordinal); // the gap of the municipality does not go away
        Assert.Contains("it does not mean that the municipality publishes them", html, StringComparison.Ordinal);

        Assert.Contains(">also on Cruscotto</a>", Page(Inputs(Dataset("A03", "published"))), StringComparison.Ordinal);
        Assert.DoesNotContain("board.example/town", Page(Inputs(Dataset("A03", "not_applicable"))), StringComparison.Ordinal);
        Assert.DoesNotContain("board.example", Page(Inputs(Dataset("A03", "missing")) with { Portals = null }), StringComparison.Ordinal);
    }

    [Fact]
    public void What_only_the_portal_has_does_not_look_like_something_left_to_do()
    {
        var input = Inputs(Dataset("A03", "missing"), Dataset("C15", "to_verify", "other"), Dataset("C19", "to_verify", "other"));
        var html = Page(input);
        Assert.DoesNotContain("not searched yet", html, StringComparison.Ordinal);
        Assert.DoesNotContain("(national list)", html, StringComparison.Ordinal);
        Assert.Contains("if there are any, on Cruscotto", html, StringComparison.Ordinal); // a hospital is not everywhere

        // Nor does it lead to a list of municipalities that would be empty.
        var list = MunicipalitiesPage.Page(input);
        Assert.Contains("<option value=\"A03\">", list, StringComparison.Ordinal);
        Assert.DoesNotContain("<option value=\"C15\">", list, StringComparison.Ordinal);
        var overview = new StringBuilder();
        Overview.Write(overview, input);
        Assert.Contains("has=A03", overview.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("has=C15", overview.ToString(), StringComparison.Ordinal);
        Assert.Equal([0, 1], Site.Portals.Places(Portals, input.Scores.Municipalities[0].Datasets).Order());
    }

    [Fact]
    public void The_file_of_a_municipality_keeps_the_portal_apart_from_what_we_found()
    {
        var input = Inputs(Dataset("A03", "missing"), Dataset("A04", "missing"));
        var datasets = JsonDocument.Parse(MunicipalityDetail.Json(input, input.Scores.Municipalities[0])).RootElement.GetProperty("datasets");
        Assert.Equal("missing", datasets[0].GetProperty("state").GetString());
        Assert.False(datasets[0].TryGetProperty("link", out _));
        Assert.Equal("""{"name":"Cruscotto","url":"https://board.example/town.html?istat=071020#payments","holds":"Payments, <only> totals","source":"MEF","license":"CC-BY-4.0"}""", datasets[0].GetProperty("portal").GetRawText());
        Assert.False(datasets[1].TryGetProperty("portal", out _));
    }

    [Fact]
    public void The_list_of_the_municipalities_carries_the_portal_once()
    {
        var html = MunicipalitiesPage.Page(Inputs(Dataset("A03", "missing")));
        Assert.Contains("\"portals\":[[\"0\",\"https://board.example/town.html?istat={istat}#payments\",\"look it up on Cruscotto\",\"also on Cruscotto\",\"data: MEF\",\"1\",\"\"]]", html, StringComparison.Ordinal);
        Assert.Contains("th tile else", html, StringComparison.Ordinal); // the legend
        Assert.DoesNotContain("tile else\"", MunicipalitiesPage.Page(Inputs(Dataset("A03", "missing")) with { Portals = null }), StringComparison.Ordinal);
    }

    [Fact]
    public void The_real_catalog_leads_only_where_it_should()
    {
        var root = RepoPaths.FindRoot(AppContext.BaseDirectory)!;
        var diagnostics = new Diagnostics();
        var catalog = RepositoryLoader.LoadCatalog(root, diagnostics)!;
        var portals = PortalCatalog.Load(root, catalog, diagnostics)!;
        Assert.False(diagnostics.HasErrors);
        Assert.Equal("https://cruscotto-italia.dati.gov.it/comune.html?istat=071020#opere", portals.Links["A09"].Address("071020"));
        Assert.DoesNotContain(portals.Links.Values, l => l.Topic == "runts"); // it names people
        Assert.All(portals.Links.Keys, id => Assert.NotNull(catalog.Dataset(id)!.Theme)); // each has a place on the site

        const string Text = "version: '1'\nportals:\n  - id: a\n    name: A\n    publisher: A\n    landing_page: https://a.example/\n    municipality_page: https://a.example/?c={istat}#{topic}\n    datasets:\n      - { dataset: A03, topic: x, source: S, holds: H }\n";
        PortalCatalog? Read(string text) => PortalCatalog.Parse(YamlMap.Parse(new StringReader(text), "test", new Diagnostics())!, catalog);
        Assert.True(Read(Text)!.Links["A03"].Everywhere);
        Assert.Null(Read(Text.Replace("A03", "Z99", StringComparison.Ordinal)));
        Assert.Null(Read(Text.Replace("{istat}", "1", StringComparison.Ordinal)));
        Assert.Null(Read(Text.Replace("https://a.example/?", "javascript:a?", StringComparison.Ordinal)));
        Assert.Null(Read(Text + "      - { dataset: A03, topic: y, source: S, holds: H }\n")); // two portals for one dataset
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "[{ id: 'payments' }, { id: 'incomes' }, { id: \"health\" }]", 0)]
    [InlineData(HttpStatusCode.OK, "[{ id: 'payments' }, { id: 'incomes' }]", 1)] // a part has gone
    [InlineData(HttpStatusCode.NotFound, "", 1)]
    public async Task The_check_opens_one_page_and_looks_for_the_parts(HttpStatusCode status, string script, int problems)
    {
        using var site = new Server(status, $"<html><script>{script}</script></html>");
        using var client = new HttpClient(site, disposeHandler: false);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        Assert.Equal(problems, (await Portals.CheckAsync(web, CancellationToken.None)).Count);
        Assert.Equal("/town.html?istat=071020", Assert.Single(site.Requested, p => p != "/robots.txt"));
    }

    private sealed class Server(HttpStatusCode status, string html) : HttpMessageHandler
    {
        public List<string> Requested { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.PathAndQuery;
            Requested.Add(path);
            return Task.FromResult(path == "/robots.txt" ? new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request }
                : new HttpResponseMessage(status) { Content = new StringContent(html, Encoding.UTF8, "text/html"), RequestMessage = request });
        }
    }
}
