using ItalianOpenData.Model;
using ItalianOpenData.Scoring;

namespace ItalianOpenData.Tests;

public class ScorerTests
{
    private static readonly DateOnly Today = new(2026, 12, 16);

    private static DatasetScore Score(string id, Municipality municipality, ItalianOpenData.Checks.StateFile state, params DatasetRecord[] records)
    {
        var entry = Fixtures.Entry(municipality, records);
        var catalog = Fixtures.Catalog();
        return Scorer.ScoreDataset(catalog, catalog.Dataset(id)!, entry, state, Today);
    }

    [Fact]
    public void Perfect_dataset_gets_full_marks()
    {
        var record = Fixtures.Published("A02", "CC-BY-4.0", true,
            ("2023", "https://e.org/23.csv", "CSV"), ("2024", "https://e.org/24.csv", "CSV"), ("2025", "https://e.org/25.csv", "CSV"));
        var state = Fixtures.State(("https://e.org/23.csv", "ok", "CSV"), ("https://e.org/24.csv", "ok", "CSV"), ("https://e.org/25.csv", "not_modified", "CSV"));

        var score = Score("A02", Fixtures.Municipality(), state, record);

        Assert.Equal(100, score.Score);
        Assert.Equal("2025", score.ExpectedLatestPeriod);
        Assert.Empty(score.Actions);
    }

    [Fact]
    public void Late_scanned_pdf_without_license_scores_low_and_says_why()
    {
        var record = Fixtures.Published("A02", null, false, ("2023", "https://e.org/23.pdf", "PDF"));
        var state = Fixtures.State(("https://e.org/23.pdf", "ok", "PDF-IMAGE"));

        var score = Score("A02", Fixtures.Municipality(), state, record);

        // availability 30 + format 2 + timeliness 0 (two years late) + completeness 10/3 + license 2 = 37.3 of 100
        Assert.Equal(37.3, score.Score);
        Assert.Equal(2, score.Format!.Points);
        Assert.Equal(0, score.Timeliness!.Points);
        Assert.Contains(score.Actions, a => a.StartsWith("Publish the 2025 edition", StringComparison.Ordinal));
        Assert.Contains(score.Actions, a => a.Contains("machine-readable", StringComparison.Ordinal));
        Assert.Contains(score.Actions, a => a.Contains("open license", StringComparison.Ordinal));
    }

    [Fact]
    public void One_period_late_gets_half_timeliness()
    {
        var record = Fixtures.Published("A02", "CC-BY-4.0", true, ("2024", "https://e.org/24.csv", "CSV"));
        var state = Fixtures.State(("https://e.org/24.csv", "ok", "CSV"));
        Assert.Equal(12, Score("A02", Fixtures.Municipality(), state, record).Timeliness!.Points);
    }

    [Fact]
    public void Broken_latest_edition_halves_availability_and_falls_back_to_the_previous_one()
    {
        var record = Fixtures.Published("A02", "CC-BY-4.0", true, ("2024", "https://e.org/24.csv", "CSV"), ("2025", "https://e.org/25.csv", "CSV"));
        var state = Fixtures.State(("https://e.org/24.csv", "ok", "CSV"), ("https://e.org/25.csv", "broken_link", null));

        var score = Score("A02", Fixtures.Municipality(), state, record);

        Assert.Equal(15, score.Availability!.Points);
        Assert.Equal("2024", score.LatestAvailablePeriod);
        Assert.Single(score.LinkProblems);
        Assert.Equal(1, score.LinksWorking);
    }

    [Fact]
    public void Non_periodic_datasets_are_rescaled_without_timeliness()
    {
        var record = Fixtures.Published("B01", "CC-BY-4.0", true, ("current", "https://e.org/gtfs.zip", "GTFS"));
        var state = Fixtures.State(("https://e.org/gtfs.zip", "ok", "GTFS"));

        var score = Score("B01", Fixtures.Municipality(), state, record);

        Assert.Null(score.Timeliness);
        Assert.Null(score.Completeness);
        Assert.Equal(100, score.Score);
    }

    [Fact]
    public void Missing_scores_zero_but_counts_as_available_if_someone_else_publishes_it()
    {
        var record = Fixtures.WithStatus("A01", DatasetStatus.Missing, new OtherSource("MEF - BDAP", "https://bdap.example/x.csv", "CSV"));
        var state = Fixtures.State(("https://bdap.example/x.csv", "ok", "CSV"));

        var score = Score("A01", Fixtures.Municipality(), state, record);

        Assert.Equal(0, score.Score);
        Assert.True(score.AvailableAnywhere);
        Assert.Equal("Publish \"Budget forecast\" as CSV.", Assert.Single(score.Actions));
    }

    [Fact]
    public void Service_flag_false_makes_a_dataset_not_applicable()
    {
        var record = Fixtures.WithStatus("B01", DatasetStatus.Missing);
        var score = Score("B01", Fixtures.Municipality(transport: false), Fixtures.State(), record);
        Assert.Equal("not_applicable", score.Status);
        Assert.Null(score.Score);
    }

    [Fact]
    public void Unresearched_datasets_do_not_count()
    {
        var score = Score("A01", Fixtures.Municipality(), Fixtures.State());
        Assert.Equal("to_verify", score.Status);
        Assert.Null(score.Score);
    }

    [Fact]
    public void Municipality_indexes_weight_by_priority_and_exclude_other_holders()
    {
        var a02 = Fixtures.Published("A02", "CC-BY-4.0", true,
            ("2023", "https://e.org/23.csv", "CSV"), ("2024", "https://e.org/24.csv", "CSV"), ("2025", "https://e.org/25.csv", "CSV"));
        var a07 = Fixtures.WithStatus("A07", DatasetStatus.Missing);
        var c01 = Fixtures.WithStatus("C01", DatasetStatus.Missing);
        var state = Fixtures.State(("https://e.org/23.csv", "ok", "CSV"), ("https://e.org/24.csv", "ok", "CSV"), ("https://e.org/25.csv", "ok", "CSV"));
        var entry = Fixtures.Entry(Fixtures.Municipality(), a02, a07, c01);

        var result = Scorer.ScoreMunicipality(Fixtures.Catalog(), entry, state, Today);

        // A02 (high, weight 3) = 100, A07 (low, weight 1) = 0 → 75. C01 is held by others: excluded.
        Assert.Equal(75, result.PublicationIndex);
        // A02 available; A07 and C01 not → 1 of 3.
        Assert.Equal(33.3, result.CoverageIndex);
        // 3 of 5 catalog entries researched.
        Assert.Equal(60, result.CensusProgress);
        Assert.Equal(2, result.ToVerify);
    }
}
