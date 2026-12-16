using ItalianOpenData.Checks;
using ItalianOpenData.Discovery;
using ItalianOpenData.Scoring;
using ItalianOpenData.Site;
using ItalianOpenData.Survey;

namespace ItalianOpenData.Tests;

public class SitePagesTests
{
    private static MunicipalityScore Municipality(string istat, string name, params DatasetScore[] datasets) => new()
    {
        IstatCode = istat,
        Name = name,
        Province = "Foggia",
        Region = "Puglia",
        SizeClass = "small",
        Directory = $"territories/16-puglia/071-foggia/{istat}-x",
        Datasets = datasets.ToList(),
        LinksTotal = 2,
        LinksWorking = 1,
    };

    private static DatasetScore Dataset(string id, string title, params LinkProblem[] problems) => new()
    {
        Id = id,
        Category = "A",
        Title = title,
        Priority = "high",
        Frequency = "annual",
        Holder = "municipality",
        Status = "published",
        LinkProblems = problems.ToList(),
    };

    private static SitePages.Inputs Inputs(SurveyFile? survey = null, DiscoveryFile? discoveries = null, params MunicipalityScore[] municipalities) => new(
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
        discoveries,
        Platforms: null,
        RepositoryUrl: null);

    [Fact]
    public void Municipality_page_escapes_what_comes_from_records()
    {
        var m = Municipality("071006", "Biccari", Dataset("A01", "Budget <script>alert(1)</script>"));
        var html = SitePages.Municipality(Inputs(municipalities: m), m);
        Assert.Contains("Budget &lt;script&gt;", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>alert", html, StringComparison.Ordinal);
        Assert.Contains("href=\"../index.html\"", html, StringComparison.Ordinal); // navigation from a sub-folder
    }

    [Fact]
    public void Broken_links_page_lists_every_problem_with_its_municipality()
    {
        var problem = new LinkProblem("https://example.org/docs/bilancio%20%E02025.pdf", "broken_link", null, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));
        var m = Municipality("071006", "Biccari", Dataset("A01", "Budget", problem));
        var html = SitePages.Links(Inputs(municipalities: m));
        Assert.Contains("1 of 2 links", html, StringComparison.Ordinal);
        Assert.Contains("href=\"municipalities/071006.html\"", html, StringComparison.Ordinal);
        Assert.Contains("bilancio à2025.pdf", System.Net.WebUtility.HtmlDecode(html), StringComparison.Ordinal); // Latin-1 escapes shown as letters
        Assert.Contains("2026-12-01", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Survey_page_links_municipalities_in_the_archive_only()
    {
        var survey = new SurveyFile
        {
            Municipalities =
            [
                new SurveyEntry { IstatCode = "071006", Name = "Biccari", Result = "known_platform", TransparencyPlatform = "parsec326", Adapter = "available" },
                new SurveyEntry { IstatCode = "071001", Name = "Accadia", Result = "robots_blocked" },
            ],
        };
        var html = SitePages.Survey(Inputs(survey, null, Municipality("071006", "Biccari")));
        Assert.Contains("<a href=\"municipalities/071006.html\">Biccari</a>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("municipalities/071001.html", html, StringComparison.Ordinal);
        Assert.Contains("robots.txt forbids", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Discoveries_page_never_shows_titles_of_withheld_editions()
    {
        var discoveries = new DiscoveryFile
        {
            Municipalities =
            [
                new MunicipalityDiscovery
                {
                    IstatCode = "071006",
                    Name = "Biccari",
                    Platform = "parsec326",
                    Datasets =
                    [
                        new DatasetDiscovery
                        {
                            Dataset = "A05",
                            Outcome = "found",
                            Editions = [new DiscoveredEdition { Period = "2026", Withheld = true, ItemCount = 7 }],
                            WithheldFormats = ["PDF"],
                        },
                        new DatasetDiscovery { Dataset = "A07", Outcome = "section_empty" },
                    ],
                },
            ],
        };
        var html = SitePages.Discoveries(Inputs(null, discoveries), catalog: null);
        Assert.Contains("7 publications", html, StringComparison.Ordinal);
        Assert.Contains("titles withheld", html, StringComparison.Ordinal);
        Assert.Contains(">∅<", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Pages_without_survey_or_discoveries_say_how_to_produce_them()
    {
        Assert.Contains("iod survey", SitePages.Survey(Inputs()), StringComparison.Ordinal);
        Assert.Contains("iod discover", SitePages.Discoveries(Inputs(), null), StringComparison.Ordinal);
    }
}
