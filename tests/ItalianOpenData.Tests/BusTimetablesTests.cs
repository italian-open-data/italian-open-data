using System.Net;
using ItalianOpenData.Checks;
using ItalianOpenData.Scoring;
using ItalianOpenData.Site;
using ItalianOpenData.Transit;

namespace ItalianOpenData.Tests;

public class BusTimetablesTests
{
    private static readonly DateOnly Today = new(2026, 12, 24);

    private static TransitFeedState Feed(string id, string? validUntil, int stops, int lines, int local, string? problem = null, string istat = "071001") => new()
    {
        Id = id,
        Address = $"https://example.org/{id}.zip",
        Publisher = $"Publisher <{id}>",
        PublisherType = "operator",
        AttemptedAt = DateTimeOffset.UnixEpoch,
        ReadAt = DateTimeOffset.UnixEpoch,
        ValidUntil = validUntil is null ? null : DateOnly.Parse(validUntil, System.Globalization.CultureInfo.InvariantCulture),
        Problem = problem,
        Reason = problem is null ? null : "unreachable",
        Municipalities = [new TransitService(istat, stops, lines, local)],
    };

    private static SitePages.Inputs Inputs(params TransitFeedState[] feeds) => Inputs("B01", feeds);

    private static SitePages.Inputs Inputs(string dataset, params TransitFeedState[] feeds)
    {
        var buses = new DatasetScore { Id = dataset, Category = "B", Title = "Buses", Priority = "high", Frequency = "current", Holder = "municipality", Status = "to_verify" };
        var m = new MunicipalityScore { IstatCode = "071001", Name = "Accadia", Province = "Foggia", Region = "Puglia", SizeClass = "small", Datasets = [buses] };
        return new SitePages.Inputs(
            new ScoresFile { MethodVersion = "0.2", CatalogVersion = "0.1", GeneratedAt = DateTimeOffset.UnixEpoch, ReferenceDate = Today, Municipalities = [m] },
            Repository: null, new StateFile(), Survey: null, Discoveries: null, Platforms: null, RepositoryUrl: null, LowestChecked: null, new TransitFile { Feeds = [.. feeds] });
    }

    private static string Page(SitePages.Inputs input) => WebUtility.HtmlDecode(SitePages.Municipality(input, input.Scores.Municipalities[0]));

    [Fact]
    public void Sources_are_listed_one_by_one_with_the_valid_ones_first_and_never_added_up()
    {
        var html = SitePages.Municipality(Inputs(Feed("old", "2025-12-31", 90, 5, 0), Feed("new", "2027-06-30", 40, 3, 1)), Inputs().Scores.Municipalities[0]);
        Assert.True(html.IndexOf("Publisher &lt;new&gt;", StringComparison.Ordinal) < html.IndexOf("Publisher &lt;old&gt;", StringComparison.Ordinal));
        Assert.Contains("valid until 2027-06-30", html, StringComparison.Ordinal);
        Assert.Contains("expired on 2025-12-31", html, StringComparison.Ordinal);
        Assert.Contains("1 inside the municipality, 2 passing through", html, StringComparison.Ordinal);
        Assert.Contains("do not add them up", html, StringComparison.Ordinal);
        Assert.DoesNotContain("130", html, StringComparison.Ordinal);
    }

    [Fact]
    public void The_icon_is_full_only_when_a_timetable_is_still_valid()
    {
        DatasetState State(params TransitFeedState[] feeds) => Inputs(feeds).Readings["071001"].States[0];
        Assert.Equal(DatasetState.Available, State(Feed("a", "2026-12-24", 1, 1, 1))); // its last day is still good
        Assert.Equal(DatasetState.Expired, State(Feed("a", "2026-12-23", 1, 1, 1)));
        Assert.Equal(DatasetState.Available, State(Feed("a", null, 1, 1, 1)));
        Assert.Equal(DatasetState.NotInTimetables, State(Feed("a", "2027-01-01", 1, 1, 1, istat: "071002")));
        Assert.Equal(DatasetState.NotSearched, State()); // no timetable was read yet
    }

    [Fact]
    public void The_dataset_leads_to_the_official_file()
    {
        var input = Inputs(Feed("old", "2025-12-31", 90, 5, 0), Feed("new", "2027-06-30", 40, 3, 1));
        var json = System.Text.Encoding.UTF8.GetString(MunicipalityDetail.Json(input, input.Scores.Municipalities[0]));
        Assert.Contains("\"link\":{\"url\":\"https://example.org/new.zip\",\"period\":\"current\",\"format\":\"GTFS\"}", json, StringComparison.Ordinal);
        Assert.Contains("\"stops\":40,\"lines\":3,\"valid_until\":\"2027-06-30\"", json, StringComparison.Ordinal); // numbers, for who does not want to read the words
        Assert.Contains("<a href=\"https://example.org/new.zip\"", SitePages.Municipality(input, input.Scores.Municipalities[0]), StringComparison.Ordinal);
    }

    [Fact]
    public void A_person_is_led_to_the_page_and_a_program_to_the_file()
    {
        var feed = Feed("new", "2027-06-30", 40, 3, 1);
        var input = Inputs(feed) with { TimetablePages = new Dictionary<string, string> { ["new"] = "https://example.org/timetables?a=1&b=2" } };
        var html = SitePages.Municipality(input, input.Scores.Municipalities[0]);
        Assert.Contains("<a class=\"chip\" href=\"https://example.org/timetables?a=1&amp;b=2\" target=\"_blank\" rel=\"noopener noreferrer\"><b>Timetable</b> 3 lines</a>", html, StringComparison.Ordinal);
        Assert.Contains(">Timetables to read</a>", html, StringComparison.Ordinal);
        var json = System.Text.Encoding.UTF8.GetString(MunicipalityDetail.Json(input, input.Scores.Municipalities[0]));
        Assert.Contains("\"links\":[{\"kind\":\"timetable\",\"url\":\"https://example.org/timetables?a=1\\u0026b=2\"},{\"kind\":\"file\",\"url\":\"https://example.org/new.zip\"}]", json.Replace("a=1&b", "a=1\\u0026b", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain("Timetables to read", Page(Inputs(feed)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "https://www.example.org/orari", false)]
    [InlineData(HttpStatusCode.OK, "https://bus.example.org/", false)] // the same operator
    [InlineData(HttpStatusCode.OK, "https://www.google.example/", true)]
    [InlineData(HttpStatusCode.NotFound, "https://www.example.org/orari", true)]
    [InlineData(HttpStatusCode.Forbidden, "https://www.example.org/orari", false)] // it refuses programs, not people
    [InlineData(HttpStatusCode.ServiceUnavailable, "https://www.example.org/orari", false)]
    public async Task The_weekly_check_tells_a_page_that_is_gone_from_one_that_refuses_us(HttpStatusCode status, string final, bool problem)
    {
        var catalog = new TransitCatalog { Version = "0", Feeds = [.. new[] { "a", "b" }.Select(id => new TransitFeed(id, "https://e.org/a.zip", "X", PublisherType.Operator) { TimetablePage = "https://www.example.org/orari" })] };
        using var site = new Site(status, new Uri(final));
        using var client = new HttpClient(site, disposeHandler: false);
        var web = new Web.PoliteFetcher(client, new Web.FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        Assert.Equal(problem, Assert.Single(await TimetablePages.CheckAsync(catalog, web, CancellationToken.None)).IsProblem); // two timetables, one page
    }

    private sealed class Site(HttpStatusCode status, Uri final) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/robots.txt")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request });
            }

            var answer = new HttpResponseMessage(request.RequestUri == final ? status : HttpStatusCode.Found) { RequestMessage = request, Content = new StringContent("<html></html>", System.Text.Encoding.UTF8, "text/html") };
            answer.Headers.Location = request.RequestUri == final ? null : final;
            return Task.FromResult(answer);
        }
    }

    [Fact]
    public void No_timetable_is_not_no_buses_and_an_empty_index_says_nothing()
    {
        Assert.Contains("It does not mean that there are no buses", Page(Inputs(Feed("a", "2027-01-01", 1, 1, 1, istat: "071002"))), StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"buses\"", Page(Inputs()), StringComparison.Ordinal);
    }

    private static readonly DateTimeOffset Checked = new(2026, 12, 24, 8, 25, 0, TimeSpan.Zero);

    private static RealtimeState Live(string kind = "vehicle_positions", DateTimeOffset? answered = null, DateTimeOffset? data = null, int items = 219) => new()
    {
        FeedId = "a", Kind = kind, Address = $"https://example.org/live/{kind}", AttemptedAt = Checked, AnsweredAt = answered, DataAt = data, ItemCount = items, Format = answered is null ? null : "JSON", OpenToPages = true,
    };

    private static SitePages.Inputs WithLive(params RealtimeState[] live)
    {
        var input = Inputs("B02", Feed("a", "2027-01-01", 40, 3, 1));
        input.Transit!.Realtime.AddRange(live);
        return input;
    }

    [Fact]
    public void Live_data_are_an_address_with_its_last_check()
    {
        var input = WithLive(Live("trip_updates"), Live(answered: Checked, data: Checked.AddMinutes(-2)));
        var html = Page(input);
        Assert.Contains("href=\"https://example.org/live/vehicle_positions\"", html, StringComparison.Ordinal);
        Assert.Contains("In real time</b>, for the whole network and not only here:", html, StringComparison.Ordinal); // 219 buses are not all in Accadia
        Assert.Contains("(219 buses, data 2 min old)", html, StringComparison.Ordinal);
        Assert.Contains("does not answer", html, StringComparison.Ordinal);
        Assert.Contains("checked on 2026-12-24 08:25 UTC", html, StringComparison.Ordinal);
        Assert.Contains("any web page can read these data directly", html, StringComparison.Ordinal);
        Assert.Equal(DatasetState.Available, input.Readings["071001"].States[0]);

        var json = System.Text.Encoding.UTF8.GetString(MunicipalityDetail.Json(input, input.Scores.Municipalities[0]));
        Assert.Contains("\"link\":{\"url\":\"https://example.org/live/vehicle_positions\",\"period\":\"current\",\"format\":\"JSON\"}", json, StringComparison.Ordinal);
        Assert.Contains("\"data_time\":\"2026-12-24T08:23:00Z\",\"items\":219,\"open_to_pages\":true", json, StringComparison.Ordinal);
    }

    [Fact]
    public void A_night_without_buses_is_no_fault_and_data_still_for_days_are()
    {
        DatasetState State(params RealtimeState[] live) => WithLive(live).Readings["071001"].States[0];
        Assert.Equal(DatasetState.Available, State(Live(answered: Checked, items: 0)));
        Assert.Equal(DatasetState.Available, State(Live(answered: Checked, data: Checked.AddHours(-8))));
        Assert.Equal(DatasetState.Available, State(Live(answered: Checked.AddHours(-5), data: Checked.AddHours(-5)))); // one bad check says little
        Assert.Equal(DatasetState.Expired, State(Live(answered: Checked, data: Checked.AddDays(-3))));
        Assert.Equal(DatasetState.Closed, State(Live()));
        Assert.Equal(DatasetState.Closed, State(Live(), Live("service_alerts", Checked))); // the notices do not say where a bus is
        Assert.Equal(DatasetState.NotSearched, State());
        Assert.Equal(DatasetState.NotInTimetables, State(Live() with { FeedId = "b" }));
    }

    [Fact]
    public void A_failed_reading_is_told_beside_the_figures_it_left() =>
        Assert.Contains("The last attempt to read it failed (no answer)", Page(Inputs(Feed("a", "2027-01-01", 1, 1, 1, "timeout"))), StringComparison.Ordinal);
}
