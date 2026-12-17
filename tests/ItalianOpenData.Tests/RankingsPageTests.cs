using System.Net;
using ItalianOpenData.Checks;
using ItalianOpenData.Scoring;
using ItalianOpenData.Site;
using ItalianOpenData.Survey;

namespace ItalianOpenData.Tests;

public class RankingsPageTests
{
    private static DatasetScore Dataset(string id, string status, string category = "A", string? format = "document") => new()
    {
        Id = id,
        Category = category,
        Title = id,
        Priority = "high",
        Frequency = "annual",
        Holder = "municipality",
        Status = status,
        FormatClass = status == "published" ? format : null,
        Availability = status == "published" ? new ScoreComponent(30, 30) : null,
        Format = status == "published" ? new ScoreComponent(8, 25) : null,
    };

    private static MunicipalityScore Municipality(string istat, string name, string size, double? a, params DatasetScore[] datasets)
    {
        var m = new MunicipalityScore
        {
            IstatCode = istat,
            Name = name,
            Province = "Foggia",
            Region = "Puglia",
            SizeClass = size,
            Directory = $"territories/x/{istat}",
            Datasets = datasets.ToList(),
        };
        m.Categories["A"] = a;
        return m;
    }

    private static SitePages.Inputs Inputs(SurveyFile? survey, params MunicipalityScore[] municipalities) => new(
        new ScoresFile
        {
            MethodVersion = "0.1",
            CatalogVersion = "0.1",
            GeneratedAt = DateTimeOffset.UnixEpoch,
            ReferenceDate = new DateOnly(2026, 12, 16),
            Municipalities = municipalities.ToList(),
        },
        Repository: null,
        new StateFile(),
        survey,
        Discoveries: null,
        Platforms: null,
        RepositoryUrl: null);

    private static string Text(string html) => WebUtility.HtmlDecode(html);

    [Fact]
    public void Only_fully_researched_category_A_is_comparable()
    {
        var full = Municipality("071001", "Full", "small", 50, Dataset("A01", "published"), Dataset("A02", "missing"), Dataset("A03", "not_applicable"), Dataset("B01", "to_verify", "B"));
        var partial = Municipality("071002", "Partial", "small", 90, Dataset("A01", "published"), Dataset("A02", "to_verify"));
        var entries = RankingsPage.Entries(Inputs(null, full, partial));

        var e = entries.Single(x => x.Score.Name == "Full");
        Assert.True(e.Comparable); // not_applicable and other categories do not hold it back
        Assert.Equal((2, 2, 1, 1), (e.Researched, e.Total, e.Published, e.Missing));
        Assert.False(entries.Single(x => x.Score.Name == "Partial").Comparable);
    }

    [Fact]
    public void Ranks_within_a_size_class_and_ties_share_a_position()
    {
        var ms = new[]
        {
            Municipality("071001", "Alpha", "small", 60, Dataset("A01", "published")),
            Municipality("071002", "Bravo", "small", 70, Dataset("A01", "published")),
            Municipality("071003", "Charlie", "small", 60, Dataset("A01", "published")),
            Municipality("071004", "Delta", "large", 99, Dataset("A01", "published")),
        };
        var html = Text(RankingsPage.Page(Inputs(null, ms)));

        // Bravo first, Alpha and Charlie share position 2 (ties by name).
        var small = html[html.IndexOf("<h2>Small municipalities", StringComparison.Ordinal)..html.IndexOf("<h2>Large municipalities", StringComparison.Ordinal)];
        Assert.True(small.IndexOf("Bravo", StringComparison.Ordinal) < small.IndexOf("Alpha", StringComparison.Ordinal));
        Assert.True(small.IndexOf("Alpha", StringComparison.Ordinal) < small.IndexOf("Charlie", StringComparison.Ordinal));
        Assert.Equal(2, CountOf(small, "<span class=\"pos top\">2</span>"));
        Assert.DoesNotContain("Delta", small, StringComparison.Ordinal); // a large city is not ranked with small towns

        // One large municipality only: shown without a rank.
        var large = html[html.IndexOf("<h2>Large municipalities", StringComparison.Ordinal)..];
        Assert.Contains("<span class=\"pos\"></span>", large, StringComparison.Ordinal);
    }

    [Fact]
    public void Explains_why_a_municipality_is_not_comparable()
    {
        var waiting = Municipality("071001", "Waiting", "small", null, Dataset("A01", "to_verify"));
        var input = Inputs(null, waiting);
        Assert.Equal("1 of 1 datasets still to research by hand", RankingsPage.Why(input, RankingsPage.Entries(input)[0]));
        Assert.Contains("Not yet comparable", RankingsPage.Page(input), StringComparison.Ordinal);
    }

    [Fact]
    public void A_municipality_closed_to_robots_is_ranked_at_zero_with_the_reason_in_both_languages()
    {
        var open = Municipality("071001", "Aperto", "small", 50, Dataset("A01", "published"));
        var closed = Municipality("071002", "Chiuso", "small", 0, Dataset("A01", Scorer.Unreadable));
        closed.Access = new AccessScore("website", "robots_txt", "website: robots.txt forbids automated access", DateTimeOffset.UnixEpoch);
        var input = Inputs(null, open, closed, Municipality("071003", "Terzo", "small", 20, Dataset("A01", "published")));
        try
        {
            L.Set("en");
            var english = Text(RankingsPage.Page(input));
            Assert.Contains("closed to robots: robots.txt forbids it", english, StringComparison.Ordinal);
            Assert.True(english.IndexOf("Aperto", StringComparison.Ordinal) < english.IndexOf("Chiuso", StringComparison.Ordinal));

            L.Set("it");
            var italian = Text(RankingsPage.Page(input));
            Assert.Contains("<html lang=\"it\">", italian, StringComparison.Ordinal);
            Assert.Contains("<h2>Comuni piccoli</h2>", italian, StringComparison.Ordinal);
            Assert.Contains("chiuso ai robot: lo vieta il robots.txt", italian, StringComparison.Ordinal);
            Assert.Contains(">50,0<", italian, StringComparison.Ordinal); // decimal comma for people
            Assert.Contains("width:50%", italian, StringComparison.Ordinal); // but never in CSS
            Assert.Contains("href=\"../rankings.html\"", italian, StringComparison.Ordinal); // the way back to English
        }
        finally
        {
            L.Set("en");
        }
    }

    [Fact]
    public void Format_mix_and_good_examples_count_published_category_A_only()
    {
        var m = Municipality("071001", "Alpha", "small", 60,
            Dataset("A01", "published", format: "machine_readable"),
            Dataset("A02", "published", format: "spreadsheet"),
            Dataset("A03", "published"),
            Dataset("B01", "published", "B", "machine_readable"));
        var html = Text(RankingsPage.Page(Inputs(null, m)));
        Assert.Contains("Machine-readable: 1 of 3", html, StringComparison.Ordinal);
        Assert.Contains("Document (PDF, Word, page) 1 (33%)", html, StringComparison.Ordinal);
        Assert.Contains("Good examples", html, StringComparison.Ordinal);
        Assert.Contains("Format: 32% of the available points", html, StringComparison.Ordinal); // 24 of 75
    }

    private static int CountOf(string text, string value)
    {
        var count = 0;
        for (var i = text.IndexOf(value, StringComparison.Ordinal); i >= 0; i = text.IndexOf(value, i + 1, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
