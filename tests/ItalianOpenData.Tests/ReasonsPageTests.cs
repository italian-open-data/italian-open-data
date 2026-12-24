using ItalianOpenData.Checks;
using ItalianOpenData.Discovery;
using ItalianOpenData.Scoring;
using ItalianOpenData.Site;
using ItalianOpenData.Survey;
using ItalianOpenData.Util;

namespace ItalianOpenData.Tests;

public class ReasonsPageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    private static SitePages.Inputs Inputs()
    {
        var broken = new LinkProblem("https://example.org/a.csv", "broken_link", "HTTP 404", Now.AddDays(-3));
        var robots = new LinkProblem("https://example.org/b.csv", "blocked_by_robots", null, Now.AddDays(-9));
        var state = new StateFile();
        state.Urls["https://example.org/a.csv"] = new UrlState { Url = "https://example.org/a.csv", Outcome = "broken_link", HttpStatus = 404, LastCheckedAt = Now, FailingSince = Now.AddDays(-3), Failures = 2, Reason = "not_found", Problem = "HTTP 404" };
        state.Urls["https://example.org/b.csv"] = new UrlState { Url = "https://example.org/b.csv", Outcome = "blocked_by_robots", LastCheckedAt = Now, FailingSince = Now.AddDays(-9), Failures = 4 };
        var scores = new ScoresFile
        {
            MethodVersion = "0.2",
            CatalogVersion = "0.1",
            GeneratedAt = Now,
            ReferenceDate = new DateOnly(2026, 12, 17),
            Municipalities =
            [
                new MunicipalityScore
                {
                    IstatCode = "071006", Name = "Biccari", Province = "Foggia", Region = "Puglia", SizeClass = "small",
                    Datasets = [new DatasetScore { Id = "A01", Category = "A", Title = "Budget", Priority = "high", Frequency = "annual", Holder = "municipality", Status = "published", LinkProblems = [broken, robots] }],
                },
            ],
        };
        var survey = new SurveyFile
        {
            Municipalities =
            [
                new SurveyEntry { IstatCode = "071001", Name = "Accadia", Result = "transparency_unreachable", SurveyedAt = Now, Reason = "anti_bot", Failures = 1, Problem = "transparency page: anti-bot page" },
                new SurveyEntry { IstatCode = "071002", Name = "Alberona", Result = "transparency_unreachable", SurveyedAt = Now, Reason = "unreachable", Failures = 6 },
                new SurveyEntry { IstatCode = "071003", Name = "Anzano", Result = "transparency_unreachable", SurveyedAt = Now, Reason = "server_error", Failures = 2 },
                new SurveyEntry { IstatCode = "071004", Name = "Apricena", Result = "identified", SurveyedAt = Now, Reason = "no_adapter", TransparencyPlatform = "halley" },
                new SurveyEntry { IstatCode = "071006", Name = "Biccari", Result = "identified", SurveyedAt = Now, Reason = "ok", Adapter = "available" },
            ],
        };
        var discoveries = new DiscoveryFile
        {
            Municipalities = [new MunicipalityDiscovery { IstatCode = "071006", Name = "Biccari", Platform = "parsec", DiscoveredAt = Now, Problem = "none of the sections answered" }],
        };
        return new SitePages.Inputs(scores, null, state, survey, discoveries, null, null);
    }

    [Fact]
    public void Every_failure_is_listed_under_who_must_act()
    {
        var issues = ReasonsPage.Collect(Inputs());
        Remedy RemedyOf(string istat, ReasonsPage.Scope scope, Reason reason) => issues.Single(i => i.IstatCode == istat && i.Scope == scope && i.Reason == reason).Remedy;

        Assert.Equal(Remedy.AskPermission, RemedyOf("071001", ReasonsPage.Scope.Site, Reason.AntiBot));
        Assert.Equal(Remedy.AskPermission, RemedyOf("071002", ReasonsPage.Scope.Site, Reason.Unreachable)); // silent for 6 tries in a row
        Assert.Equal(Remedy.Wait, RemedyOf("071003", ReasonsPage.Scope.Site, Reason.ServerError));
        Assert.Equal(Remedy.OurWork, RemedyOf("071004", ReasonsPage.Scope.Site, Reason.NoAdapter));
        Assert.Equal(Remedy.Wait, RemedyOf("071006", ReasonsPage.Scope.Search, Reason.Incomplete));
        Assert.Equal(Remedy.FixSite, RemedyOf("071006", ReasonsPage.Scope.Files, Reason.NotFound));
        Assert.Equal(Remedy.AskPermission, RemedyOf("071006", ReasonsPage.Scope.Files, Reason.RobotsTxt)); // reason from the outcome when none is stored
        Assert.DoesNotContain(issues, i => i.Reason == Reason.Ok);
        Assert.Equal(7, issues.Count);
    }

    [Fact]
    public void The_site_is_in_one_language_and_old_italian_addresses_still_lead_to_their_page()
    {
        Assert.Equal("it", L.Languages[0]);
        Assert.DoesNotContain("hreflang", ReasonsPage.Page(Inputs()), StringComparison.Ordinal);
        var missing = SiteGenerator.NotFoundPage("https://example.github.io/iod/");
        Assert.Contains("replace('/it/','/')", missing, StringComparison.Ordinal);
        Assert.Contains("href=\"https://example.github.io/iod/\"", missing, StringComparison.Ordinal);
    }

    [Fact]
    public void Page_is_bilingual_and_shows_the_next_try_of_temporary_failures()
    {
        L.Set("it");
        try
        {
            var html = System.Net.WebUtility.HtmlDecode(ReasonsPage.Page(Inputs()));
            Assert.Contains("Chiedere l'accesso", html, StringComparison.Ordinal);
            Assert.Contains("pagina anti-bot", html, StringComparison.Ordinal);
            Assert.Contains("2026-12-17 14:00", html, StringComparison.Ordinal); // server error, 2nd failure: 2 hours
            Assert.Contains("non funziona dal 2026-12-08", html, StringComparison.Ordinal);
        }
        finally
        {
            L.Set("en");
        }

        var english = System.Net.WebUtility.HtmlDecode(ReasonsPage.Page(Inputs()));
        Assert.Contains("Ask for access", english, StringComparison.Ordinal);
        Assert.Contains("href=\"municipalities/071006.html\"", english, StringComparison.Ordinal);
    }
}
