using System.Net;
using System.Text;
using System.Text.Json;
using ItalianOpenData.Checks;
using ItalianOpenData.Discovery;
using ItalianOpenData.Scoring;
using ItalianOpenData.Site;
using ItalianOpenData.Survey;

namespace ItalianOpenData.Tests;

public class ReadingTests
{
    private const string Istat = "071001";

    private static DatasetScore Dataset(string id, string status, int links = 0, int working = 0, string? problem = null, string? format = null) => new()
    {
        Id = id,
        Category = id[..1],
        Title = id,
        Priority = "high",
        Frequency = "annual",
        Holder = "municipality",
        Status = status,
        LinksTotal = links,
        LinksWorking = working,
        AvailableAnywhere = working > 0,
        BestFormat = format,
        LinkProblems = Enumerable.Range(0, links - working).Select(i => new LinkProblem($"https://example.org/{id}/{i}", problem ?? "blocked_by_robots", null, null)).ToList(),
    };

    private static MunicipalityScore Municipality(string istat, string name, double? a, params DatasetScore[] datasets)
    {
        var m = new MunicipalityScore { IstatCode = istat, Name = name, Province = "Foggia", Region = "Puglia", SizeClass = "small", Datasets = datasets.ToList() };
        m.Categories["A"] = a;
        return m;
    }

    private static MunicipalityScore Town(params DatasetScore[] datasets) => Municipality(Istat, "Accadia", 50, datasets);

    private static Reading Read(MunicipalityScore m, SurveyEntry? survey = null, MunicipalityDiscovery? discovery = null) => Reading.Of(m, survey, discovery, new StateFile());

    private static SurveyEntry Survey(string reason, int failures = 1) => new() { IstatCode = Istat, Name = "Accadia", Result = "known_platform", Reason = reason, Failures = failures };

    private static MunicipalityDiscovery Discovery(string reason, params (string Id, string Outcome)[] datasets) => new()
    {
        IstatCode = Istat,
        Name = "Accadia",
        Platform = "halley",
        Reason = reason,
        Failures = 1,
        Datasets = datasets.Select(d => new DatasetDiscovery { Dataset = d.Id, Outcome = d.Outcome }).ToList(),
    };

    private static SitePages.Inputs Inputs(IReadOnlySet<string>? confirmed, params MunicipalityScore[] municipalities) => new(
        new ScoresFile
        {
            MethodVersion = "0.2",
            CatalogVersion = "0.1",
            GeneratedAt = DateTimeOffset.UnixEpoch,
            ReferenceDate = new DateOnly(2026, 12, 23),
            Municipalities = municipalities.ToList(),
        },
        Repository: null, new StateFile(), Survey: null, Discoveries: null, Platforms: null, RepositoryUrl: null, confirmed);

    [Theory]
    [InlineData("robots_txt", ReadingGroup.Blocked)]
    [InlineData("anti_bot", ReadingGroup.Blocked)]
    [InlineData("refused", ReadingGroup.Blocked)]
    [InlineData("rate_limited", ReadingGroup.Blocked)]
    [InlineData("unreachable", ReadingGroup.NoAnswer)]
    [InlineData("server_error", ReadingGroup.NoAnswer)]
    [InlineData("not_found", ReadingGroup.NoAnswer)]
    [InlineData("no_transparency_link", ReadingGroup.NoAnswer)]
    [InlineData("no_adapter", ReadingGroup.NotYetRead)]
    [InlineData("unknown_platform", ReadingGroup.NotYetRead)]
    [InlineData("ok", ReadingGroup.NotYetRead)]
    public void A_municipality_never_read_is_grouped_by_what_stopped_us(string reason, ReadingGroup expected)
    {
        var reading = Read(Town(Dataset("A01", "to_verify")), Survey(reason));
        Assert.Equal(expected, reading.Group);
        Assert.Single(reading.Reasons);
        Assert.False(reading.InRankings);
    }

    [Fact]
    public void The_transparency_section_speaks_before_the_survey()
    {
        var reading = Read(Town(Dataset("A01", "to_verify")), Survey("no_adapter"), Discovery("refused"));
        Assert.Equal(ReadingGroup.Blocked, reading.Group);
        Assert.Equal("refused", reading.Reasons[0].Key);
    }

    [Fact]
    public void A_municipality_read_is_full_partial_or_almost_nothing()
    {
        DatasetScore[] three = [Dataset("A01", "published", 1, 1), Dataset("A02", "published", 1, 1), Dataset("A03", "published", 1, 1)];
        Assert.Equal(ReadingGroup.Full, Read(Town([.. three, Dataset("A04", "missing"), Dataset("B01", "to_verify")])).Group);

        var partial = Read(Town([.. three, Dataset("A04", "to_verify")]), null, Discovery("ok", ("A04", "section_not_found")));
        Assert.Equal(ReadingGroup.Partial, partial.Group);
        Assert.Equal("unclear", Assert.Single(partial.Reasons).Key);
        Assert.Equal(DatasetState.SectionNotFound, partial.States[3]);

        // Read, with nothing found: it is not the same as never read.
        Assert.Equal(ReadingGroup.AlmostNothing, Read(Town(Dataset("A01", "missing")), null, Discovery("ok", ("A01", "section_empty"))).Group);
    }

    [Fact]
    public void Rankings_ask_for_sure_answers_checked_files_and_half_of_them_open()
    {
        Assert.True(Read(Town(Dataset("A01", "published", 2, 1), Dataset("A02", "missing"))).InRankings);
        Assert.False(Read(Town(Dataset("A01", "published", 3, 1), Dataset("A02", "missing"))).InRankings); // mostly closed
        Assert.False(Read(Town(Dataset("A01", "published", 4, 3, "not_checked"))).InRankings);
        Assert.False(Read(Town(Dataset("A01", "published", 2, 2), Dataset("A02", "to_verify"))).InRankings);
        Assert.False(Read(Town(Dataset("A01", "missing"))).InRankings); // no file at all
    }

    [Fact]
    public void The_state_of_a_dataset_tells_open_closed_and_unchecked_files_apart()
    {
        var states = Read(Town(Dataset("A01", "published", 2, 1), Dataset("A02", "published", 2), Dataset("A03", "published", 2, 0, "not_checked"), Dataset("A04", "missing"), Dataset("A05", "to_verify"))).States;
        Assert.Equal([DatasetState.Available, DatasetState.Closed, DatasetState.Unchecked, DatasetState.Missing, DatasetState.NotSearched], states);
    }

    [Fact]
    public void The_lowest_are_named_only_when_a_person_checked_all_of_them()
    {
        var towns = Enumerable.Range(1, 6).Select(i => Municipality($"07100{i}", $"Town{i}", i * 10, Dataset("A01", "published", 1, 1))).ToArray();
        string Home(params string[] confirmed)
        {
            var b = new StringBuilder();
            ScoreDisplay.Set(true);
            try
            {
                Overview.Write(b, Inputs(confirmed.ToHashSet(StringComparer.Ordinal), towns));
            }
            finally
            {
                ScoreDisplay.Set(false);
            }

            return b.ToString();
        }

        var two = Home("071001", "071002");
        Assert.Contains("Town6", two, StringComparison.Ordinal);
        Assert.Contains("Being verified", two, StringComparison.Ordinal);
        Assert.DoesNotContain("Town1", two, StringComparison.Ordinal);

        var all = Home("071001", "071002", "071003");
        Assert.DoesNotContain("Being verified", all, StringComparison.Ordinal);
        Assert.True(all.IndexOf("Town1", StringComparison.Ordinal) < all.IndexOf("Town2", StringComparison.Ordinal)); // the lowest first
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Scores_are_on_the_pages_only_when_they_are_turned_on(bool shown)
    {
        var towns = Enumerable.Range(1, 6).Select(i => Municipality($"07100{i}", $"Town{i}", 70 + i + 0.7, Dataset("A01", "published", 1, 1))).ToArray();
        towns[5].PublicationIndex = 76.7;
        towns[5].Datasets[0].Score = 76.7;
        var input = Inputs(null, towns);
        ScoreDisplay.Set(shown);
        try
        {
            var aggregates = Aggregates.Compute(input.Scores, input.State);
            string[] pages = [SiteGenerator.Page(aggregates, input), MunicipalitiesPage.Page(input), SitePages.Municipality(input, towns[5]), JsonSerializer.Serialize(aggregates.MunicipalityScores.Select(m => m.PublicationIndex))];
            Assert.All(pages, page => Assert.Equal(shown, page.Contains("76.7", StringComparison.Ordinal)));
            Assert.All(pages[..3], page => Assert.Equal(shown, page.Contains("rankings.html", StringComparison.Ordinal)));
        }
        finally
        {
            ScoreDisplay.Set(false);
        }
    }

    [Fact]
    public void The_address_of_the_rankings_explains_why_they_are_set_aside() =>
        Assert.Contains("municipalities/index.html", ScoreDisplay.SuspendedPage(), StringComparison.Ordinal);

    [Fact]
    public void The_summary_of_a_region_counts_only_its_municipalities_and_leads_to_the_filtered_list()
    {
        var elsewhere = new MunicipalityScore { IstatCode = "001001", Name = "Agliè", Province = "Torino", Region = "Piemonte", SizeClass = "small", Datasets = [Dataset("A01", "published", 1, 1)] };
        var input = Inputs(null, Municipality("071001", "Accadia", 50, Dataset("A01", "published", 1, 1)), Municipality("071002", "Alberona", 0, Dataset("A01", "missing")), elsewhere);

        var index = RegionSummary.Page(input);
        Assert.Contains("href=\"regions/puglia.html\"", index, StringComparison.Ordinal);
        Assert.Contains("href=\"regions/piemonte.html\"", index, StringComparison.Ordinal);

        var html = WebUtility.HtmlDecode(RegionSummary.Page(input, "Puglia"));
        Assert.Contains("<b>2</b> municipalities", html, StringComparison.Ordinal);
        Assert.Contains("href=\"../municipalities/index.html#region=Puglia&province=Foggia\"", html, StringComparison.Ordinal);
        Assert.Contains("1 municipality, missing in 1", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Torino", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_municipality_shows_a_place_for_every_dataset_it_could_have()
    {
        var national = new DatasetScore { Id = "C01", Category = "C", Title = "C01", Priority = "low", Frequency = "annual", Holder = "other", Status = "to_verify" };
        var m = Municipality(Istat, "Accadia", 50, Dataset("A01", "missing"), Dataset("B01", "to_verify"), Dataset("B03", "to_verify"), national);
        var html = SitePages.Municipality(Inputs(null, m), m);
        Assert.Contains("class=\"i i-A01\"", html, StringComparison.Ordinal);
        Assert.Contains("class=\"i i-B01\"", html, StringComparison.Ordinal);
        Assert.Contains("class=\"i i-B03\"", html, StringComparison.Ordinal);
        Assert.True(html.IndexOf("Mandatory by law", StringComparison.Ordinal) < html.IndexOf("i-A01\"", StringComparison.Ordinal));
        Assert.True(html.IndexOf("i-A01\"", StringComparison.Ordinal) < html.IndexOf("Optional: local services", StringComparison.Ordinal));
        Assert.True(html.IndexOf("Optional: local services", StringComparison.Ordinal) < html.IndexOf("i-B01\"", StringComparison.Ordinal));
        Assert.DoesNotContain("class=\"i i-C01\"", html, StringComparison.Ordinal); // nobody looks for it yet
        Assert.DoesNotContain("<svg", html, StringComparison.Ordinal); // the drawings are in the style sheet, once for all the pages
        Assert.All(new[] { "A01", "A12", "B01", "B09" }, id => Assert.Contains($"i.i-{id}{{", SiteLayout.Styles, StringComparison.Ordinal));
    }

    [Fact]
    public void A_region_needs_enough_municipalities()
    {
        List<Reading> Towns(int count) => Enumerable.Range(0, count).Select(i => Read(Municipality($"{i:000000}", "T", i % 2 == 0 ? 40 : 60, Dataset("A01", "published", 1, 1)))).ToList();
        Assert.Empty(Overview.Regions(Towns(Overview.MinimumPerRegion - 1)));
        var region = Assert.Single(Overview.Regions(Towns(Overview.MinimumPerRegion)));
        Assert.Equal((50, Overview.MinimumPerRegion), (region.Average, region.Municipalities));
    }

    [Fact]
    public void The_list_carries_every_municipality_and_names_cannot_close_the_script()
    {
        var m = Municipality(Istat, "</script><b>x", 50, Dataset("A01", "published", 1, 1), Dataset("B01", "published", 1, 1, format: "GTFS"));
        var html = MunicipalitiesPage.Page(Inputs(null, m));
        Assert.DoesNotContain("</script><b>x", html, StringComparison.Ordinal);
        const string open = "id=\"data\">";
        var start = html.IndexOf(open, StringComparison.Ordinal) + open.Length;
        using var data = JsonDocument.Parse(html[start..html.IndexOf("</script>", start, StringComparison.Ordinal)]);
        var row = Assert.Single(data.RootElement.GetProperty("rows").EnumerateArray());
        Assert.Equal("</script><b>x", row[1].GetString());
        Assert.Equal("oo", row[5].GetString());
        Assert.Contains("Buses", WebUtility.HtmlDecode(html), StringComparison.Ordinal);
    }
}
