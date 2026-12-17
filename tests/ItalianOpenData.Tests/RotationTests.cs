using System.Net;
using System.Text;
using ItalianOpenData.Checks;
using ItalianOpenData.Util;

namespace ItalianOpenData.Tests;

public class RotationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 3, 17, 0, TimeSpan.Zero);

    private static readonly TimeSpan Month = TimeSpan.FromDays(30);

    [Fact]
    public void Never_read_first_then_the_longest_overdue_and_what_was_read_recently_waits()
    {
        var items = new (string Id, Attempt? Last)[]
        {
            ("fresh", new Attempt(Now.AddDays(-1))),
            ("old", new Attempt(Now.AddDays(-40))),
            ("new", null),
            ("older", new Attempt(Now.AddDays(-60))),
            ("fresh2", new Attempt(Now.AddDays(-2))),
        };

        var selected = Rotation.Select(items, i => i.Last, i => i.Id, Month, Now);

        Assert.Equal(["new", "older", "old"], selected.Select(i => i.Id));
    }

    [Fact]
    public void Nothing_is_read_when_nothing_is_due()
    {
        var items = Enumerable.Range(0, 61).Select(i => (Id: $"0710{i:00}", Last: new Attempt(Now.AddDays(-1)))).ToList();
        Assert.Empty(Rotation.Select(items, i => i.Last, i => i.Id, Month, Now));
    }

    [Fact]
    public void Municipalities_read_on_the_same_day_fall_due_on_different_days()
    {
        var read = Now.AddDays(-40);
        var due = Enumerable.Range(1, 61).Select(i => Rotation.DueAt(new Attempt(read), $"0710{i:00}", Month)).ToList();

        Assert.All(due, d => Assert.InRange(d, read + (Month * 0.85), read + (Month * 1.15)));
        Assert.True(due.Select(d => d.Date).Distinct().Count() >= 6, "the due dates spread over several days");
        Assert.Equal(due[0], Rotation.DueAt(new Attempt(read), "071001", Month)); // the same every run
    }

    [Fact]
    public void A_temporary_failure_is_retried_after_an_hour_then_less_and_less_often()
    {
        Assert.Equal(TimeSpan.FromHours(1), Reasons.RetryAfter(Reason.Unreachable, 1, Month));
        Assert.Equal(TimeSpan.FromHours(2), Reasons.RetryAfter(Reason.Unreachable, 2, Month));
        Assert.Equal(TimeSpan.FromHours(8), Reasons.RetryAfter(Reason.RateLimited, 4, Month));
        Assert.Equal(Month, Reasons.RetryAfter(Reason.ServerError, 15, Month)); // never longer than the normal interval
    }

    [Fact]
    public void Refusals_start_from_six_hours_broken_links_from_a_day_and_robots_txt_waits_the_normal_interval()
    {
        Assert.Equal(TimeSpan.FromHours(6), Reasons.RetryAfter(Reason.AntiBot, 1, Month));
        Assert.Equal(TimeSpan.FromHours(12), Reasons.RetryAfter(Reason.Refused, 2, Month));
        Assert.Equal(TimeSpan.FromDays(1), Reasons.RetryAfter(Reason.NotFound, 1, TimeSpan.FromDays(7)));
        Assert.Equal(Month, Reasons.RetryAfter(Reason.RobotsTxt, 1, Month));
        Assert.Equal(Month, Reasons.RetryAfter(Reason.NoAdapter, 3, Month));
    }

    [Fact]
    public void A_municipality_that_refused_an_hour_ago_waits_one_that_failed_two_hours_ago_is_retried()
    {
        var items = new (string Id, Attempt Last)[]
        {
            ("antibot", new Attempt(Now.AddHours(-1), Reason.AntiBot, 1)),
            ("timeout", new Attempt(Now.AddHours(-2), Reason.Unreachable, 1)),
            ("robots", new Attempt(Now.AddDays(-2), Reason.RobotsTxt, 1)),
        };

        Assert.Equal(["timeout"], Rotation.Select(items, i => i.Last, i => i.Id, Month, Now).Select(i => i.Id));
    }

    [Fact]
    public void Reasons_from_requests_and_who_must_act()
    {
        Assert.Equal(Reason.RobotsTxt, Reasons.OfRequest(null, "transparency page: robots.txt forbids automated access"));
        Assert.Equal(Reason.AntiBot, Reasons.OfRequest(200, "website: anti-bot challenge page instead of content (retry later)"));
        Assert.Equal(Reason.Refused, Reasons.OfRequest(null, "website: HTTP 403 (platform recognised from DNS)"));
        Assert.Equal(Reason.NotFound, Reasons.OfRequest(404, null));
        Assert.Equal(Reason.RateLimited, Reasons.OfRequest(429, null));
        Assert.Equal(Reason.ServerError, Reasons.OfRequest(null, "transparency root: HTTP 502"));
        Assert.Equal(Reason.Unreachable, Reasons.OfRequest(null, "website: no answer within 25 s"));

        Assert.Equal(Remedy.AskPermission, Reasons.RemedyOf(Reason.AntiBot, 1));
        Assert.Equal(Remedy.FixSite, Reasons.RemedyOf(Reason.NotFound, 1));
        Assert.Equal(Remedy.OurWork, Reasons.RemedyOf(Reason.UnknownPlatform, 1));
        Assert.Equal(Remedy.Wait, Reasons.RemedyOf(Reason.Unreachable, 2));
        Assert.Equal(Remedy.AskPermission, Reasons.RemedyOf(Reason.Unreachable, Reasons.PersistentAfter)); // it has been closed for days
        Assert.Equal(Reason.AntiBot, Reasons.Parse("anti_bot"));
        Assert.Equal("robots_txt", Reasons.ToText(Reason.RobotsTxt));
    }

    [Fact]
    public void Without_a_deadline_nothing_stops()
    {
        Assert.False(Rotation.Stop(null, () => Now)());
        Assert.True(Rotation.Stop(Now, () => Now)());
        Assert.False(Rotation.Stop(Now.AddMinutes(1), () => Now)());
    }

    [Fact]
    public async Task The_check_takes_the_links_checked_longest_ago_and_keeps_the_others_as_they_were()
    {
        var previous = new StateFile();
        previous.Urls["https://e.org/recent.csv"] = new UrlState { Url = "https://e.org/recent.csv", Outcome = "ok", Sha256 = "r", LastCheckedAt = Now.AddDays(-1) };
        previous.Urls["https://e.org/broken.csv"] = new UrlState { Url = "https://e.org/broken.csv", Outcome = "broken_link", HttpStatus = 404, LastCheckedAt = Now.AddHours(-3), Failures = 1 };
        previous.Urls["https://e.org/old.csv"] = new UrlState { Url = "https://e.org/old.csv", Outcome = "ok", Sha256 = "o", LastCheckedAt = Now.AddDays(-9) };
        previous.Urls["https://e.org/gone.csv"] = new UrlState { Url = "https://e.org/gone.csv", Outcome = "ok", LastCheckedAt = Now.AddDays(-30) };
        var requested = new List<string>();
        var server = new Server(r =>
        {
            requested.Add(r.RequestUri!.AbsolutePath);
            return r.RequestUri.AbsolutePath == "/robots.txt"
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("a;b\n1;2\n", Encoding.UTF8, "text/csv") };
        });
        var record = Fixtures.Published("A02", "CC-BY-4.0", true, ("2023", "https://e.org/broken.csv", "CSV"), ("2024", "https://e.org/recent.csv", "CSV"), ("2025", "https://e.org/old.csv", "CSV"), ("2026", "https://e.org/new.csv", "CSV"));
        var repository = Fixtures.Repository(Fixtures.Entry(Fixtures.Municipality(), record));
        var options = new CheckOptions { DelayPerHost = TimeSpan.Zero, RetryDelays = [TimeSpan.Zero], MaxAge = TimeSpan.FromDays(7) };

        var result = await new Checker(server, options, () => Now, TextWriter.Null).RunAsync(repository, previous, CancellationToken.None);

        Assert.Equal(["/robots.txt", "/new.csv", "/old.csv"], requested); // the broken link waits a day before its retry
        Assert.Equal(1, result.State.Urls["https://e.org/broken.csv"].Failures);
        Assert.Equal(Now.AddDays(-1), result.State.Urls["https://e.org/recent.csv"].LastCheckedAt); // waits, kept as it was
        Assert.Equal(Now, result.State.Urls["https://e.org/old.csv"].LastCheckedAt);
        Assert.False(result.State.Urls.ContainsKey("https://e.org/gone.csv")); // no record references it any more
    }

    [Fact]
    public async Task The_check_starts_no_link_once_the_budget_is_spent()
    {
        var requested = new List<string>();
        var server = new Server(r =>
        {
            requested.Add(r.RequestUri!.AbsolutePath);
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        var record = Fixtures.Published("A02", "CC-BY-4.0", true, ("2025", "https://e.org/a.csv", "CSV"));
        var repository = Fixtures.Repository(Fixtures.Entry(Fixtures.Municipality(), record));
        var options = new CheckOptions { DelayPerHost = TimeSpan.Zero, RetryDelays = [TimeSpan.Zero], Deadline = Now };

        var result = await new Checker(server, options, () => Now, TextWriter.Null).RunAsync(repository, new StateFile(), CancellationToken.None);

        Assert.DoesNotContain("/a.csv", requested);
        Assert.Equal(0, result.UrlsChecked);
    }

    private sealed class Server(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = respond(request);
            response.RequestMessage ??= request;
            return Task.FromResult(response);
        }
    }
}
