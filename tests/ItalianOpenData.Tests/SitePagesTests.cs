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
        var m = Municipality("071006", "Biccari <script>alert(1)</script>", Dataset("A01", "Budget"));
        var html = SitePages.Municipality(Inputs(municipalities: m), m);
        Assert.Contains("Biccari &lt;script&gt;", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>alert", html, StringComparison.Ordinal);
        Assert.Contains("href=\"../index.html\"", html, StringComparison.Ordinal); // navigation from a sub-folder
    }

    [Fact]
    public void The_file_of_a_municipality_has_every_dataset_and_the_page_points_to_it()
    {
        var m = Municipality("071006", "Biccari", Dataset("A01", "Budget"), Dataset("A02", "Statement"));
        var input = Inputs(municipalities: m);
        using var gzip = new System.IO.Compression.GZipStream(new MemoryStream(MunicipalityDetail.Compressed(input, m)), System.IO.Compression.CompressionMode.Decompress);
        using var json = System.Text.Json.JsonDocument.Parse(gzip);
        Assert.Equal("071006", json.RootElement.GetProperty("istat").GetString());
        Assert.Equal(["A01", "A02"], json.RootElement.GetProperty("datasets").EnumerateArray().Select(d => d.GetProperty("id").GetString()));

        var html = SitePages.Municipality(input, m);
        Assert.Contains("data-file=\"../data/municipalities/071006.json.gz\"", html, StringComparison.Ordinal);
        Assert.Contains($"detail.js?v={MunicipalityDetail.Version(input.DetailScript)}", html, StringComparison.Ordinal);
        Assert.Contains("\"A01\":\"Budget\"", input.DetailScript, StringComparison.Ordinal); // the titles once, in the script
    }

    [Theory]
    [InlineData("robots_txt")]
    [InlineData("anti_bot")]
    [InlineData("refused")]
    [InlineData("not_found")]
    [InlineData("unreachable")]
    public void What_would_open_a_closed_site_is_said_in_italian(string reason)
    {
        var action = Scorer.OpenAction(reason);
        L.Set("it");
        try
        {
            Assert.NotEqual(action, L.Action(action, Dataset("A01", "Budget")));
        }
        finally
        {
            L.Set("en");
        }
    }

    [Fact]
    public void Broken_links_are_listed_by_region_and_the_forbidden_ones_only_counted()
    {
        var broken = new LinkProblem("https://example.org/docs/bilancio%20%E02025.pdf", "broken_link", null, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));
        var forbidden = new LinkProblem("https://example.org/docs/secret.pdf", "blocked_by_robots", null, null);
        var input = Inputs(municipalities: Municipality("071006", "Biccari", Dataset("A01", "Budget", broken, forbidden)));

        Assert.Contains("href=\"links/puglia.html\"", RegionPages.Links(input), StringComparison.Ordinal);
        var html = RegionPages.Links(input, "Puglia");
        Assert.Contains("href=\"../municipalities/071006.html\"", html, StringComparison.Ordinal);
        Assert.Contains("bilancio à2025.pdf", System.Net.WebUtility.HtmlDecode(html), StringComparison.Ordinal); // Latin-1 escapes shown as letters
        Assert.Contains("2026-12-01", html, StringComparison.Ordinal);
        Assert.Contains("1 of 2", html, StringComparison.Ordinal);
        Assert.DoesNotContain("secret.pdf", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Biccari", RegionPages.Links(input, "Molise"), StringComparison.Ordinal);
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
    public void Discoveries_never_show_titles_of_withheld_editions()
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
        var m = Municipality("071006", "Biccari", Dataset("A05", "Grants"), Dataset("A07", "Absences"));
        var input = Inputs(null, discoveries, m);
        var json = System.Text.Encoding.UTF8.GetString(MunicipalityDetail.Json(input, m));
        Assert.Contains("{\"period\":\"2026\",\"withheld\":true,\"publications\":7}", json, StringComparison.Ordinal); // how many, and nothing else
        var region = RegionPages.Discoveries(input, "Puglia");
        Assert.Contains(">∅<", region, StringComparison.Ordinal);
        Assert.Contains("href=\"../municipalities/071006.html\"", region, StringComparison.Ordinal);
    }

    [Fact]
    public void Pages_without_survey_or_discoveries_say_how_to_produce_them()
    {
        Assert.Contains("iod survey", SitePages.Survey(Inputs()), StringComparison.Ordinal);
        Assert.Contains("iod discover", RegionPages.Discoveries(Inputs()), StringComparison.Ordinal);
    }
}
