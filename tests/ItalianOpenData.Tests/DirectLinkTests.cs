using ItalianOpenData.Checks;
using ItalianOpenData.Model;
using ItalianOpenData.Site;

namespace ItalianOpenData.Tests;

public class DirectLinkTests
{
    private static Edition Edition(string period, params string[] urls) => new()
    {
        Period = Period.TryParse(period, out var p) ? p : throw new ArgumentException(period),
        Distributions = urls.Select(u => new Distribution(u, "PDF")).ToList(),
    };

    private static DatasetRecord Record(string? landing, params Edition[] editions) => new()
    {
        Expected = "A01",
        Status = DatasetStatus.Published,
        LandingPage = landing,
        Editions = editions,
        File = "test",
    };

    private static StateFile State(params (string Url, string Outcome, string? Format)[] urls)
    {
        var state = new StateFile();
        foreach (var (url, outcome, format) in urls)
        {
            state.Urls[url] = new UrlState { Url = url, Outcome = outcome, DetectedFormat = format };
        }

        return state;
    }

    [Fact]
    public void Leads_to_the_best_file_of_the_latest_period_that_opens()
    {
        var record = Record("https://e.org/page", Edition("2023", "https://e.org/23.csv"), Edition("2025", "https://e.org/25.pdf"), Edition("2024", "https://e.org/24.pdf", "https://e.org/24.csv"));
        var state = State(("https://e.org/23.csv", "ok", "CSV"), ("https://e.org/25.pdf", "broken_link", null), ("https://e.org/24.pdf", "ok", "PDF-TEXT"), ("https://e.org/24.csv", "not_modified", "CSV"));
        Assert.Equal(new DirectLink("https://e.org/24.csv", "2024", "CSV"), DirectLink.Of(record, state));
    }

    [Fact]
    public void A_file_closed_to_programs_is_still_a_link_for_a_person_but_a_broken_one_is_not()
    {
        var record = Record("https://e.org/page", Edition("2025", "https://e.org/25.pdf"));
        Assert.Equal("https://e.org/25.pdf", DirectLink.Of(record, State(("https://e.org/25.pdf", "blocked_by_robots", null)))!.Url);
        Assert.Equal("https://e.org/25.pdf", DirectLink.Of(record, State())!.Url); // not checked yet
        Assert.Equal(new DirectLink("https://e.org/page", null, null), DirectLink.Of(record, State(("https://e.org/25.pdf", "broken_link", null))));
    }

    [Fact]
    public void Only_web_addresses_become_links()
    {
        Assert.Null(DirectLink.Of(Record("javascript:alert(1)", Edition("2025", "javascript:alert(2)")), State()));
        Assert.Null(DirectLink.Of(null, State()));
    }
}
