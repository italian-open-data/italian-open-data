using System.Net;
using System.Text;
using System.Text.Json;
using ItalianOpenData.Checks;
using ItalianOpenData.Discovery;
using ItalianOpenData.Yaml;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.Scoring;
using ItalianOpenData.Site;
using ItalianOpenData.Survey;
using ItalianOpenData.Util;

namespace ItalianOpenData.Tests;

public class ReadingTests
{
    private const string Istat = "071001";

    private static DatasetScore Dataset(string id, string status, int links = 0, int working = 0, string? problem = null, string? format = null, string holder = "municipality") => new()
    {
        Id = id,
        Category = id[..1],
        Title = id,
        Priority = "high",
        Frequency = "annual",
        Holder = holder,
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

    /// <summary>A municipality without companies has an empty section: it must not look as if it hid something.</summary>
    [Theory]
    [InlineData("missing", "section_empty", DatasetState.MayBeNone)]
    [InlineData("missing", "nothing_recent", DatasetState.NothingRecent)]
    [InlineData("missing", null, DatasetState.Missing)]
    [InlineData("to_verify", "section_not_found", DatasetState.SectionNotFound)]
    public void An_empty_section_is_not_a_gap_where_there_may_be_nothing(string status, string? outcome, DatasetState expected)
    {
        var town = Town(Dataset("A01", "published", 1, 1), Dataset("A17", status));
        var discovery = outcome is null ? null : Discovery("ok", ("A01", "found"), ("A17", outcome));
        var reading = Reading.Of(town, null, discovery, new StateFile(), onlyIfAny: new HashSet<string> { "A17" });
        Assert.Equal(expected, reading.States[1]);
        Assert.Equal(expected is DatasetState.MayBeNone or DatasetState.NothingRecent ? 1 : 2, reading.MandatoryTotal);

        // For any other dataset an empty section is still a gap.
        if (outcome is "section_empty")
        {
            Assert.Equal(DatasetState.Missing, Read(town, null, discovery).States[1]);
        }
    }

    /// <summary>Who uses the file must not take a closed door, or something still in the queue, for a gap.</summary>
    [Fact]
    public void The_file_of_a_municipality_says_why_a_dataset_is_not_there()
    {
        var town = Town(Dataset("A01", "published", 1, 1), Dataset("A02", "missing"), Dataset("A03", "to_verify"), Dataset("B03", "to_verify"));
        var root = Json(Inputs(null, town));
        Assert.Equal(MunicipalityDetail.SchemaVersion, root.GetProperty("schema_version").GetInt32());
        Assert.Equal(["available", "missing", "not_searched", "not_searched"], root.GetProperty("datasets").EnumerateArray().Select(d => d.GetProperty("state").GetString()));
        Assert.Equal([null, null, "queue", null], root.GetProperty("datasets").EnumerateArray().Select(d => d.TryGetProperty("reason", out var r) ? r.GetString() : null)); // B03 is not looked for on the site

        var closed = Read(Town(Dataset("A01", "to_verify"), Dataset("A02", "missing")), Survey("robots_txt"));
        Assert.Equal(("robots_txt", null), (closed.WhyNotSearched(0), closed.WhyNotSearched(1)));

        // Read once, and closed since: what was not looked for then waits for the door to open.
        var since = Read(Town(Dataset("A01", "published", 1, 1), Dataset("A02", "to_verify")), null, Discovery("unreachable", ("A01", "found")));
        Assert.Equal("unreachable", since.WhyNotSearched(1));
    }

    [Fact]
    public void The_file_of_a_municipality_tells_the_last_attempt_and_who_must_act()
    {
        var survey = Survey("robots_txt");
        survey.SurveyedAt = new DateTimeOffset(2026, 12, 26, 10, 30, 0, TimeSpan.FromHours(1));
        var input = Inputs(null, Town(Dataset("A01", "to_verify"))) with { Survey = new SurveyFile { Municipalities = [survey] } };
        Assert.Equal("""{"result":"blocked","last_attempt":"2026-12-26T09:30:00Z","reasons":[{"reason":"robots_txt","remedy":"ask_permission"}]}""", Json(input).GetProperty("reading").GetRawText());
    }

    /// <summary>The words of the file are a contract with the applications that read it.</summary>
    [Theory]
    [InlineData("docs/MUNICIPALITY-FILE.md")]
    [InlineData("docs/it/FILE-DEL-COMUNE.md")]
    public void Every_word_of_the_file_is_documented(string page)
    {
        var text = File.ReadAllText(Path.Combine(RepoPaths.FindRoot(AppContext.BaseDirectory)!, page));
        var words = Enum.GetValues<DatasetState>().Select(EnumText.ToSnake).Concat(Enum.GetValues<ReadingGroup>().Select(EnumText.ToSnake))
            .Concat(Enum.GetValues<Reason>().Where(r => r != Reason.Ok).Select(Reasons.ToText)).Concat(Enum.GetValues<Remedy>().Where(r => r != Remedy.None).Select(EnumText.ToSnake))
            .Concat(["queue", "unclear", "new", "unchecked", "portal", "holds"]);
        Assert.All(words, w => Assert.Contains($"`{w}`", text, StringComparison.Ordinal));
    }

    private static JsonElement Json(SitePages.Inputs input) => JsonDocument.Parse(MunicipalityDetail.Json(input, input.Scores.Municipalities[0])).RootElement;

    [Fact]
    public void A_municipality_read_is_full_partial_or_almost_nothing()
    {
        DatasetScore[] three = [Dataset("A01", "published", 1, 1), Dataset("A02", "published", 1, 1), Dataset("A03", "published", 1, 1)];
        Assert.Equal(ReadingGroup.Full, Read(Town([.. three, Dataset("A04", "missing"), Dataset("B01", "to_verify")])).Group);

        var partial = Read(Town([.. three, Dataset("A04", "to_verify")]), null, Discovery("ok", ("A04", "section_not_found")));
        Assert.Equal(ReadingGroup.Partial, partial.Group);
        Assert.Equal("unclear", Assert.Single(partial.Reasons).Key);
        Assert.Equal(DatasetState.SectionNotFound, partial.States[3]);

        // A dataset that entered the catalog after the last reading is not missing, but the municipality is not read in full.
        var before = Read(Town([.. three, Dataset("A04", "missing"), Dataset("A05", "to_verify")]), null, Discovery("ok", ("A01", "found"), ("A02", "found"), ("A03", "found"), ("A04", "section_empty")));
        Assert.Equal((ReadingGroup.Partial, 3, 1, 5), (before.Group, before.OnItsSite, before.Waiting, before.MandatoryTotal));
        Assert.Equal(DatasetState.NotSearched, before.States[4]);
        Assert.Equal("new", Assert.Single(before.Reasons).Key);

        // All found among those looked for is not all of them.
        var all = Read(Town([.. three, Dataset("A05", "to_verify")]), null, Discovery("ok", ("A01", "found"), ("A02", "found"), ("A03", "found")));
        Assert.False(all.IsComplete);
        Assert.True(Read(Town(three), null, Discovery("ok", ("A01", "found"), ("A02", "found"), ("A03", "found"))).IsComplete);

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
        var reading = Read(Town(Dataset("A01", "published", 2, 1), Dataset("A02", "published", 2), Dataset("A03", "published", 2, 0, "not_checked"), Dataset("A04", "missing"), Dataset("A05", "to_verify")));
        var states = reading.States;
        Assert.Equal((3, 1, 5), (reading.OnItsSite, reading.MandatoryOpen, reading.MandatoryTotal));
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
    public void Every_dataset_of_the_municipalities_has_a_theme_in_the_catalog()
    {
        var catalog = RepositoryLoader.LoadCatalog(RepoPaths.FindRoot(AppContext.BaseDirectory)!, new Diagnostics())!;
        var datasets = catalog.Datasets.Select(d => Dataset(d.Id, "to_verify", holder: d.Holder == Holder.Municipality ? "municipality" : "other")).ToList();
        var themes = Themes.Of(catalog, datasets);
        Assert.DoesNotContain(themes, t => t.Id.Length == 0);
        Assert.Equal(catalog.Datasets.Count(d => d.Theme is not null), themes.Sum(t => t.Places.Count) + 1); // each once, and receipts and payments (C03) in the line of the payments (A03)
        Assert.Equal(["C01", "C03", "C04", "C05", "C06", "C08", "C09", "C10", "C11", "C12", "C13", "C14", "C15", "C16", "C17", "C18", "C19"], catalog.Datasets.Where(d => d.Holder != Holder.Municipality && d.Theme is not null).Select(d => d.Id)); // of what others hold, only what we look for or lead to
        Assert.Equal(["residents", "services"], themes.Where(t => t.Optional).Select(t => t.Id));
        Assert.All(catalog.Themes, t => Assert.Contains($"i.i-{t.Id}{{", SiteLayout.Styles, StringComparison.Ordinal));
        Assert.Equal(themes.Select(t => t.Id), catalog.Themes.Select(t => t.Id).Where(id => catalog.Datasets.Any(d => d.Theme == id))); // the order of the catalog, without the empty ones
    }

    [Fact]
    public void A_new_dataset_adds_a_line_to_its_theme_and_no_tile()
    {
        ExpectedDataset In(string id, string theme) => new() { Id = id, Category = "A", Theme = theme, Title = id, Frequency = Frequency.Annual, Priority = Priority.High, Holder = Holder.Municipality };
        var before = new Catalog { Version = "1", Categories = [], Themes = [new("budget", "Budget", null, null, null), new("controls", "Controls", null, null, null)], Datasets = [In("A01", "budget")] };
        var after = new Catalog { Version = "2", Categories = [], Themes = before.Themes, Datasets = [In("A01", "budget"), In("A13", "budget")] };
        Assert.Equal([0], Assert.Single(Themes.Of(before, [Dataset("A01", "missing")])).Places);
        Assert.Equal([0, 1], Assert.Single(Themes.Of(after, [Dataset("A01", "missing"), Dataset("A13", "missing")])).Places);
        Assert.Equal("", Assert.Single(Themes.Of(null, [Dataset("A99", "missing")])).Id); // no theme: shown all the same
    }

    [Fact]
    public void A_theme_counts_what_can_be_looked_up_whoever_publishes_it()
    {
        ExpectedDataset In(string id, string category, Holder holder) => new() { Id = id, Category = category, Theme = "staff", Title = id, Frequency = Frequency.Annual, Priority = Priority.High, Holder = holder };
        var catalog = new Catalog { Version = "1", Categories = [], Themes = [new("staff", "Staff", null, null, null)], Datasets = [In("A06", "A", Holder.Municipality), In("C12", "C", Holder.Other)] };
        var theme = Assert.Single(Themes.Of(catalog, [Dataset("A06", "missing"), Dataset("C12", "to_verify", holder: "other")]));
        Assert.Equal([0, 1], theme.Places);
        Assert.False(theme.Optional);
        var count = Themes.Count(theme, [DatasetState.Missing, DatasetState.Available]);
        Assert.Equal((1, 2, "part"), (count.Open, count.Total, count.Css)); // what the municipality publishes is in the line above (Reading.Found)
    }

    [Theory]
    [InlineData("oo", "full", 2, 2, false)]
    [InlineData("on", "part", 1, 2, false)]
    [InlineData("xw", "closed", 0, 2, false)]
    [InlineData("n-", "none", 0, 2, false)]
    [InlineData("o-", "part", 1, 2, false)] // what is new in the catalog and was not looked for yet: not all there
    [InlineData("--", "none", 0, 2, true)]
    [InlineData("cs", "none", 0, 2, true)] // a site that blocks us: nobody can say they are missing
    [InlineData("o/", "full", 1, 1, false)] // what does not apply does not count
    [InlineData("o0", "full", 1, 1, false)] // nor what a national list has none of
    public void A_theme_counts_what_opens_and_says_when_nothing_is_known(string states, string css, int open, int total, bool nothingKnown)
    {
        var count = Themes.Count(new Theme("budget", "Budget", null, false, [0, 1]), states.Select(c => (DatasetState)c).ToList());
        Assert.Equal((css, open, total, nothingKnown), (count.Css, count.Open, count.Total, count.NothingKnown));
    }

    [Fact]
    public void Every_municipality_shows_a_line_for_every_dataset_it_could_have()
    {
        var national = new DatasetScore { Id = "C02", Category = "C", Title = "Harmonised budgets", Priority = "low", Frequency = "annual", Holder = "other", Status = "to_verify" };
        var m = Municipality(Istat, "Accadia", 50, Dataset("A01", "missing"), Dataset("B01", "to_verify"), Dataset("B03", "to_verify"), national);
        var html = SitePages.Municipality(Inputs(null, m), m);
        Assert.Contains("</b>: Budget</p>", html, StringComparison.Ordinal);
        Assert.Contains("Buses", html, StringComparison.Ordinal);
        Assert.Contains("Waste calendar", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Harmonised", html, StringComparison.Ordinal); // nobody looks for it yet
        Assert.DoesNotContain("<svg", html, StringComparison.Ordinal); // the drawings are in the style sheet, once for all the pages
    }

    [Theory]
    [InlineData("A05", "to_verify", "to look for at the next reading")] // the next reading will tell
    [InlineData("B04", "to_verify", "to look for at the next reading")]
    [InlineData("B08", "to_verify", "no source for this area so far")] // no reading looks for the Wi-Fi: it takes a list
    [InlineData("B08", Scorer.Unreadable, "no source for this area so far")] // and a closed site has nothing to do with it
    [InlineData("A05", Scorer.Unreadable, "not readable: the site is closed")]
    public void What_the_next_reading_will_find_is_not_said_like_what_has_no_source(string id, string status, string expected) =>
        Assert.Equal(expected, Read(Town(Dataset(id, status))).LabelOf(0));

    [Fact]
    public void The_list_of_the_municipalities_does_not_count_files()
    {
        var m = Town(Dataset("A01", "published", 2, 2), Dataset("A02", "missing"));
        m.LinksTotal = m.LinksWorking = 2;
        var input = Inputs(null, m);
        Assert.DoesNotContain("Files that open", MunicipalitiesPage.Page(input), StringComparison.Ordinal);
        var html = SitePages.Municipality(input, m);
        Assert.Contains("2 of 2", html, StringComparison.Ordinal);
        Assert.Contains("it says nothing of the data that are missing", html, StringComparison.Ordinal); // 2 of 2, and one dataset is not there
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
