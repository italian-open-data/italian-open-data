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

/// <summary>The national portals: what is read of their files, and the sources of a dataset, theirs among the others.</summary>
public class PortalTests
{
    private static readonly Portal Board = new("board", "Cruscotto", "AgID", "CC-BY-4.0", "https://board.example/", "https://board.example/town.html?istat={istat}#{topic}", "https://board.example/all/{istat}.json", "place.code");

    private static readonly PortalCatalog Portals = new()
    {
        Links = new Dictionary<string, PortalLink>
        {
            ["A03"] = new(Board, "A03", "payments", "MEF", "Payments, <only> totals", null, Name: "SIOPE", Json: "https://board.example/payments/{istat}.json", Date: "payments.year"),
            ["C15"] = new(Board, "C15", "incomes", "Finance", "Incomes", null, Has: "incomes"),
            ["C19"] = new(Board, "C19", "health", "Health", "Hospitals", null, Everywhere: false, Count: "health.beds.hospitals", Date: "health.days"),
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

    private static PortalFile Read(params PortalFigure[] figures) => new() { Portals = [new PortalState { Id = "board", AttemptedAt = DateTimeOffset.UnixEpoch, Municipalities = [new PortalPage("071020", DateTimeOffset.UnixEpoch, 1, [.. figures])] }] };

    private static string Page(SitePages.Inputs input) => SitePages.Municipality(input, input.Scores.Municipalities[0]);

    [Theory]
    [InlineData("nn", "full", 2)] // it does not matter who has them
    [InlineData("on", "full", 2)]
    [InlineData("oo", "full", 2)]
    [InlineData("/n", "full", 1)] // what does not apply has nothing to look up
    [InlineData("nnn", "part", 2)]
    [InlineData("---", "part", 2)]
    public void What_a_portal_has_counts_like_any_other_source(string states, string css, int open)
    {
        var theme = new Theme("budget", "Budget", null, false, Enumerable.Range(0, states.Length).ToList());
        string[] ids = ["A03", "C15", "A04"]; // the portal has the first two in every municipality
        var input = Inputs(states.Select((c, i) => Dataset(ids[i], c switch { 'n' => "missing", 'o' => "published", '/' => "not_applicable", _ => "to_verify" })).ToArray());
        var count = Themes.Count(theme, input.Readings["071020"].Seen);
        Assert.Equal((css, open), (count.Css, count.Open));
    }

    [Fact]
    public void The_page_has_a_label_for_each_source()
    {
        var input = Inputs(Dataset("A03", "missing"), Dataset("A04", "missing")) with { PortalFigures = Read(new PortalFigure("A03", null, "2026-12")) };
        var html = Page(input);
        Assert.Contains("<a class=\"chip p\" href=\"https://board.example/town.html?istat=071020#payments\" target=\"_blank\" rel=\"noopener noreferrer\"><b>SIOPE</b> 2026</a>", html, StringComparison.Ordinal);
        Assert.Contains("data-d=\"A03\" data-own=\"looked for, not there\"", html, StringComparison.Ordinal); // the gap of the municipality does not go away
        Assert.Contains("<b>Looked for, not there</b>: Payment times</p>", html, StringComparison.Ordinal);
        Assert.Contains("<b>1 of 2</b>", html, StringComparison.Ordinal);
        Assert.Contains("it does not mean that the municipality publishes them", html, StringComparison.Ordinal);

        Assert.DoesNotContain("board.example/town", Page(Inputs(Dataset("A03", "not_applicable"))), StringComparison.Ordinal);
        Assert.DoesNotContain("board.example", Page(input with { Portals = null }), StringComparison.Ordinal);
    }

    [Fact]
    public void Before_its_file_is_read_a_portal_promises_only_what_every_municipality_has()
    {
        SitePages.Inputs New() => Inputs(Dataset("A03", "missing"), Dataset("C15", "to_verify", "other"), Dataset("C19", "to_verify", "other"));
        var input = New();
        var html = Page(input);
        Assert.Contains("<b>SIOPE</b></a>", html, StringComparison.Ordinal);
        Assert.Contains("<b>Cruscotto</b> ?</a>", html, StringComparison.Ordinal); // a hospital is not everywhere
        Assert.Contains("<b>2 of 3</b>", html, StringComparison.Ordinal);

        // Once it is read, what is not there is said, and what is there has a number.
        html = Page(New() with { PortalFigures = Read(new PortalFigure("A03", null, "2026"), new PortalFigure("C19", 1234, "2023")) });
        Assert.Contains("<b>Cruscotto</b> 1,234</a>", html, StringComparison.Ordinal);
        Assert.Contains("<b>None in the national list</b>: Incomes</p>", html, StringComparison.Ordinal);

        // Outside the page of the municipality nobody is told which source it is: the filter and the counts work the same for all.
        var list = MunicipalitiesPage.Page(input);
        Assert.Contains("<option value=\"A03\">", list, StringComparison.Ordinal);
        Assert.Contains("<option value=\"C15\">", list, StringComparison.Ordinal);
        Assert.Contains("\"oo-\"", list, StringComparison.Ordinal);
        var overview = new StringBuilder();
        Overview.Write(overview, input);
        Assert.Contains("has=C15", overview.ToString(), StringComparison.Ordinal);
        Assert.All(new[] { list, overview.ToString() }, page => Assert.DoesNotContain("Cruscotto", page, StringComparison.Ordinal));
        Assert.All(new[] { list, overview.ToString() }, page => Assert.DoesNotContain("SIOPE", page, StringComparison.Ordinal));
    }

    [Fact]
    public void The_file_of_a_municipality_lists_the_sources_and_keeps_its_own_state()
    {
        var input = Inputs(Dataset("A03", "missing"), Dataset("A04", "missing")) with { PortalFigures = Read(new PortalFigure("A03", null, "2026")) };
        var datasets = JsonDocument.Parse(MunicipalityDetail.Json(input, input.Scores.Municipalities[0])).RootElement.GetProperty("datasets");
        Assert.Equal("missing", datasets[0].GetProperty("state").GetString());
        Assert.False(datasets[0].TryGetProperty("link", out _));
        Assert.Equal("""{"name":"Cruscotto","url":"https://board.example/town.html?istat=071020#payments","holds":"Payments, <only> totals","source":"MEF","license":"CC-BY-4.0"}""", datasets[0].GetProperty("portal").GetRawText());
        Assert.Equal("""[{"name":"SIOPE","kind":"portal","publisher":"MEF","via":"Cruscotto","state":"ok","period":"2026","license":"CC-BY-4.0","says":"Payments, <only> totals","links":[{"kind":"page","url":"https://board.example/town.html?istat=071020#payments"},{"kind":"json","url":"https://board.example/payments/071020.json"}]}]""", datasets[0].GetProperty("sources").GetRawText());
        Assert.Equal("[]", datasets[1].GetProperty("sources").GetRawText());
    }

    [Fact]
    public void Where_the_original_list_has_none_a_portal_leaves_no_question()
    {
        var empty = new NationalSourceState { Id = "hospitals", Dataset = "C19", Title = "Hospital care", Address = "https://health.example/f.csv", Publisher = "Health", LandingPage = "https://health.example/", AttemptedAt = DateTimeOffset.UnixEpoch, ReadAt = DateTimeOffset.UnixEpoch, Municipalities = [new NationalCount("001001", "hospital", 1)] };
        var html = Page(Inputs(Dataset("C19", "to_verify", "other")) with { National = new NationalFile { Sources = [empty] } });
        Assert.DoesNotContain("</b> ?</a>", html, StringComparison.Ordinal);
        Assert.Contains("<b>None in the national list</b>: Hospitals</p>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void What_was_not_looked_for_yet_in_a_file_is_not_said_to_be_missing()
    {
        // The file was read before we looked there for hospitals: as if it was still to read, but only for them.
        var later = new PortalCatalog { Links = Portals.Links.Values.ToDictionary(l => l.Dataset, l => l.Dataset == "C19" ? l with { Since = 2 } : l) };
        SitePages.Inputs New(NationalFile? national) => Inputs(Dataset("A03", "missing"), Dataset("C19", "to_verify", "other")) with { Portals = later, PortalFigures = Read(new PortalFigure("A03", null, "2026")), National = national };
        Assert.Contains("<b>Cruscotto</b> ?</a>", Page(New(null)), StringComparison.Ordinal);

        // With a list that has them there is no doubt, and the page of the portal is there to look them up.
        var list = new NationalSourceState { Id = "hospitals", Dataset = "C19", Title = "Hospital care", Address = "https://health.example/f.csv", Publisher = "Health", LandingPage = "https://health.example/", AttemptedAt = DateTimeOffset.UnixEpoch, ReadAt = DateTimeOffset.UnixEpoch, Municipalities = [new NationalCount("071020", "hospital", 1)] };
        var input = New(new NationalFile { Sources = [list] });
        Assert.DoesNotContain("</b> ?</a>", Page(input), StringComparison.Ordinal);
        var sources = JsonDocument.Parse(MunicipalityDetail.Json(input, input.Scores.Municipalities[0])).RootElement.GetProperty("datasets")[1].GetProperty("sources");
        Assert.Equal(["list", "portal"], sources.EnumerateArray().Select(s => s.GetProperty("kind").GetString()));
        Assert.Equal("https://board.example/town.html?istat=071020#health", sources[1].GetProperty("links")[0].GetProperty("url").GetString());
        Assert.False(sources[1].TryGetProperty("count", out _));
    }

    [Fact]
    public void A_source_reached_directly_has_one_label_and_both_links()
    {
        var list = new DataSource("SIOPE", "list", "MEF", "ok", null, [new SourceLink("list", "https://siope.example/")]);
        var portal = new DataSource("SIOPE", "portal", "MEF", "ok", null, [new SourceLink("page", "https://board.example/")]) { Via = "Cruscotto" };
        var b = new StringBuilder();
        Sources.Labels(b, [list, portal, portal with { Name = "ANAC" }]);
        Assert.Equal(2, b.ToString().Split("<b>").Length - 1);
        Assert.DoesNotContain("chip p\" href=\"https://board.example/\" target=\"_blank\" rel=\"noopener noreferrer\"><b>SIOPE", b.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_list_of_the_municipalities_carries_only_whether_the_data_are_there()
    {
        SitePages.Inputs New() => Inputs(Dataset("A03", "missing"), Dataset("C19", "to_verify", "other"));
        Assert.Contains("\"o-\"", MunicipalitiesPage.Page(New()), StringComparison.Ordinal); // a hospital: we do not know yet
        Assert.Contains("\"oo\"", MunicipalitiesPage.Page(New() with { PortalFigures = Read(new PortalFigure("A03", null, "2026"), new PortalFigure("C19", 1, null)) }), StringComparison.Ordinal);
        Assert.Contains("\"n-\"", MunicipalitiesPage.Page(New() with { Portals = null }), StringComparison.Ordinal);
    }

    private const string Town = """{"place":{"code":"071020"},"payments":{"year":2026},"incomes":{"y":1},"health":{"beds":{"hospitals":2},"days":["2022","30/09/2023"]},"names":["Mario Rossi"]}""";

    [Fact]
    public void Of_a_file_only_how_many_and_of_when_are_kept()
    {
        List<PortalFigure>? Of(string json, string istat = "071020") => PortalReader.Read(Board, Portals.Links.Values.ToList(), istat, Encoding.UTF8.GetBytes(json));
        Assert.Equal([new("A03", null, "2026"), new("C15", null, null), new("C19", 2, "2023-09-30")], Of(Town)!);
        Assert.Equal([new("A03", null, "2026")], Of("""{"place":{"code":"071020"},"payments":{"year":2026},"incomes":null,"health":{"beds":{"hospitals":0},"days":["2022"]}}""")!); // none is not a source
        Assert.Null(Of(Town, "071006")); // another municipality
        Assert.Null(Of("""{"place":{"code":"071020"}}""")); // it has changed shape
        Assert.Null(Of("<html>"));
    }

    [Theory]
    [InlineData("2026", "2026")]
    [InlineData("2026/12", "2026-12")]
    [InlineData("30/09/2026", "2026-09-30")]
    [InlineData("2026-12-26T07:05:28.03+00:00", "2026-12-26")]
    [InlineData("20261", null)]
    [InlineData("ieri", null)]
    [InlineData(null, null)]
    public void A_period_is_written_one_way(string? text, string? period) => Assert.Equal(period, PortalReader.Period(text));

    [Fact]
    public void A_file_read_before_we_looked_for_more_waits_for_its_month()
    {
        var now = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
        Assert.False(PortalReader.IsDue(new PortalPage("071020", now.AddDays(-5), 1, []), now)); // 7,900 files are not asked again at once
        Assert.True(PortalReader.IsDue(new PortalPage("071020", now.AddDays(-30), 1, []), now));
        Assert.True(PortalReader.IsDue(new PortalPage("071020", now.AddDays(-5), 0, []), now));
    }

    [Fact]
    public async Task The_files_are_read_once_a_month_and_a_refusal_keeps_what_was_known()
    {
        var now = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
        using var site = new Server(HttpStatusCode.OK, Town);
        using var client = new HttpClient(site, disposeHandler: false);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        Task<PortalState?> Run(PortalState? before, bool stop = false, params string[] towns) => new PortalReader(web, towns, () => now, TextWriter.Null).RunAsync(Board, Portals.Links.Values.ToList(), before, () => stop, CancellationToken.None);

        var state = await Run(null, false, "071020", "071006"); // the second gets the file of the first, and stays to read
        Assert.Equal(["/all/071006.json", "/all/071020.json"], site.Requested.Where(p => p != "/robots.txt").Order());
        Assert.Equal((null, "071020"), (state!.Reason, Assert.Single(state.Municipalities).IstatCode));
        Assert.Null(await Run(state, false, "071020"));
        Assert.Single((await Run(state, true, "071020", "071006"))!.Municipalities); // told to stop, it keeps what it had

        now = now.AddDays(31);
        site.Status = HttpStatusCode.Forbidden;
        site.Requested.Clear();
        var refused = await Run(state, false, "071020", "071006", "071001");
        Assert.Equal(("refused", 1, 1), (refused!.Reason, refused.Failures, refused.Municipalities.Count));
        Assert.Single(site.Requested, p => p.StartsWith("/all/", StringComparison.Ordinal)); // it does not insist
        Assert.Null(await Run(refused, false, "071020")); // nor does it come back at once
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
        Assert.Equal(["sanita", "scuole", "carburanti"], new[] { "C10", "C11", "C13" }.Select(id => portals.Links[id].Topic));
        Assert.DoesNotContain(portals.Links.Values, l => l.Topic == "runts" || l.Json?.Contains("dashboard", StringComparison.Ordinal) == true); // it names people, and so does the whole file
        Assert.All(portals.Links.Values, l => Assert.NotNull(l.Name));
        Assert.All(portals.Links.Keys, id => Assert.NotNull(catalog.Dataset(id)!.Theme)); // each has a place on the site

        const string Text = "version: '1'\nportals:\n  - id: a\n    name: A\n    publisher: A\n    landing_page: https://a.example/\n    municipality_page: https://a.example/?c={istat}#{topic}\n    datasets:\n      - { dataset: A03, topic: x, source: S, holds: H }\n";
        PortalCatalog? Read(string text) => PortalCatalog.Parse(YamlMap.Parse(new StringReader(text), "test", new Diagnostics())!, catalog);
        Assert.True(Read(Text)!.Links["A03"].Everywhere);
        Assert.Null(Read(Text.Replace("A03", "Z99", StringComparison.Ordinal)));
        Assert.Null(Read(Text.Replace("{istat}", "1", StringComparison.Ordinal)));
        Assert.Null(Read(Text.Replace("https://a.example/?", "javascript:a?", StringComparison.Ordinal)));
        Assert.Null(Read(Text.Replace("    datasets:", "    file: https://a.example/{istat}.json\n    datasets:", StringComparison.Ordinal))); // where in the file?
        Assert.Null(Read(Text.Replace("holds: H }", "holds: H, since: 99 }", StringComparison.Ordinal))); // a reader that does not exist
        Assert.Null(Read(Text + "      - { dataset: A03, topic: y, source: S, holds: H }\n")); // two portals for one dataset
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "[{ id: 'payments' }, { id: 'incomes' }, { id: \"health\" }]", Town, 0)]
    [InlineData(HttpStatusCode.OK, "[{ id: 'payments' }, { id: 'incomes' }]", Town, 1)] // a part has gone
    [InlineData(HttpStatusCode.OK, "[{ id: 'payments' }, { id: 'incomes' }, { id: 'health' }]", "{}", 1)]
    [InlineData(HttpStatusCode.NotFound, "", Town, 1)]
    public async Task The_check_opens_one_page_and_the_files_of_one_municipality(HttpStatusCode status, string script, string file, int problems)
    {
        using var site = new Server(status, file) { Page = $"<html><script>{script}</script></html>" };
        using var client = new HttpClient(site, disposeHandler: false);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        Assert.Equal(problems, (await Portals.CheckAsync(web, CancellationToken.None)).Count);
        Assert.Equal(status == HttpStatusCode.OK ? ["/town.html?istat=071020", "/all/071020.json", "/payments/071020.json"] : ["/town.html?istat=071020"], site.Requested.Where(p => p != "/robots.txt"));
    }

    private sealed class Server(HttpStatusCode status, string file) : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = status;

        public string Page { get; init; } = "";

        public List<string> Requested { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.PathAndQuery;
            Requested.Add(path);
            return Task.FromResult(path == "/robots.txt" ? new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request }
                : new HttpResponseMessage(Status) { Content = path.EndsWith(".json", StringComparison.Ordinal) ? new StringContent(file, Encoding.UTF8, "application/json") : new StringContent(Page, Encoding.UTF8, "text/html"), RequestMessage = request });
        }
    }
}
