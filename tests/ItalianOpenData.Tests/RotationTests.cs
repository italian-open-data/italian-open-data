using System.Net;
using System.Text;
using ItalianOpenData.Checks;
using ItalianOpenData.Util;

namespace ItalianOpenData.Tests;

public class RotationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 3, 17, 0, TimeSpan.Zero);

    [Fact]
    public void Never_read_first_then_the_oldest_and_what_was_refreshed_recently_waits()
    {
        var items = new (string Id, DateTimeOffset? At)[]
        {
            ("fresh", Now.AddDays(-1)),
            ("old", Now.AddDays(-40)),
            ("new", null),
            ("older", Now.AddDays(-60)),
            ("fresh2", Now.AddDays(-2)),
            ("fresh3", Now.AddDays(-3)),
        };

        var selected = Rotation.Select(items, i => i.At, TimeSpan.FromDays(30), Now);

        Assert.Equal(["new", "older", "old"], selected.Select(i => i.Id));
    }

    [Fact]
    public void A_daily_share_keeps_the_work_spread_when_everything_was_read_on_the_same_day()
    {
        // 61 municipalities all surveyed yesterday: none is due, but 3 a day (61 / 30) still go, so that in a month
        // they no longer all fall due on the same day.
        var items = Enumerable.Range(0, 61).Select(i => (Id: i, At: (DateTimeOffset?)Now.AddDays(-1).AddMinutes(i))).ToList();

        var selected = Rotation.Select(items, i => i.At, TimeSpan.FromDays(30), Now);

        Assert.Equal([0, 1, 2], selected.Select(i => i.Id));
    }

    [Fact]
    public void A_run_a_few_minutes_early_does_not_put_an_item_off_by_a_day()
    {
        var items = new[] { (Id: "a", At: (DateTimeOffset?)Now.AddDays(-7).AddMinutes(5)) };
        Assert.Single(Rotation.Select(items, i => i.At, TimeSpan.FromDays(7), Now));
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
        var record = Fixtures.Published("A02", "CC-BY-4.0", true, ("2024", "https://e.org/recent.csv", "CSV"), ("2025", "https://e.org/old.csv", "CSV"), ("2026", "https://e.org/new.csv", "CSV"));
        var repository = Fixtures.Repository(Fixtures.Entry(Fixtures.Municipality(), record));
        var options = new CheckOptions { DelayPerHost = TimeSpan.Zero, RetryDelays = [TimeSpan.Zero], MaxAge = TimeSpan.FromDays(7) };

        var result = await new Checker(server, options, () => Now, TextWriter.Null).RunAsync(repository, previous, CancellationToken.None);

        Assert.Equal(["/robots.txt", "/new.csv", "/old.csv"], requested);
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
