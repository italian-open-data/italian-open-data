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

    private static SitePages.Inputs Inputs(params TransitFeedState[] feeds)
    {
        var buses = new DatasetScore { Id = "B01", Category = "B", Title = "Buses", Priority = "high", Frequency = "current", Holder = "municipality", Status = "to_verify" };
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
        Assert.Contains("<a href=\"https://example.org/new.zip\"", SitePages.Municipality(input, input.Scores.Municipalities[0]), StringComparison.Ordinal);
    }

    [Fact]
    public void No_timetable_is_not_no_buses_and_an_empty_index_says_nothing()
    {
        Assert.Contains("It does not mean that there are no buses", Page(Inputs(Feed("a", "2027-01-01", 1, 1, 1, istat: "071002"))), StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"buses\"", Page(Inputs()), StringComparison.Ordinal);
    }

    [Fact]
    public void A_failed_reading_is_told_beside_the_figures_it_left() =>
        Assert.Contains("The last attempt to read it failed (no answer)", Page(Inputs(Feed("a", "2027-01-01", 1, 1, 1, "timeout"))), StringComparison.Ordinal);
}
