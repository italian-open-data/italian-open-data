using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using ItalianOpenData.Checks;
using ItalianOpenData.Model;
using ItalianOpenData.Web;

namespace ItalianOpenData.Tests;

public class ProvidersTests
{
    private static readonly TimeSpan[] NoPause = [TimeSpan.Zero, TimeSpan.Zero];

    [Theory]
    [InlineData("avigliana.trasparenza-valutazione-merito.it", "trasparenza-valutazione-merito.it")]
    [InlineData("WWW.Comune.Cerignola.FG.it", "cerignola.fg.it")]
    [InlineData("comune.cerignola.fg.it", "cerignola.fg.it")]
    [InlineData("comune.foggia.it", "foggia.it")]
    [InlineData("dati.salute.gov.it", "salute.gov.it")]
    [InlineData("halleyweb.com", "halleyweb.com")]
    [InlineData("localhost", "localhost")]
    [InlineData("192.0.2.7", "192.0.2.7")]
    public void The_domain_is_the_one_somebody_registered(string host, string domain) =>
        Assert.Equal(domain, Providers.DomainOf(host));

    [Fact]
    public async Task Different_sites_on_one_server_share_a_queue()
    {
        var providers = new Providers(new ProviderOptions { Resolve = _ => Task.FromResult<string?>("192.0.2.7") });

        var a = await providers.LanesAsync(new Uri("https://www.comune.a.to.it/x"));
        var b = await providers.LanesAsync(new Uri("https://www.comune.b.pv.it/y"));

        Assert.Equal([new Lane("host www.comune.a.to.it", 1), new Lane("domain a.to.it", 3), new Lane("server 192.0.2.7", 3)], a);
        Assert.Equal(["server 192.0.2.7"], a.Intersect(b).Select(l => l.Key));
    }

    [Fact]
    public async Task A_big_provider_never_takes_all_the_places_and_the_others_do_not_wait_for_it()
    {
        // 30 municipalities of one vendor come first, then 10 each on its own.
        var items = Enumerable.Range(0, 30).Select(i => $"vendor {i}").Concat(Enumerable.Range(0, 10).Select(i => $"own {i}")).ToList();
        var (now, most, mostVendor, vendor) = (0, 0, 0, 0);
        var order = new ConcurrentQueue<string>();
        var gate = new Lock();

        var done = await LaneQueue.RunAsync(
            items,
            item => Task.FromResult<IReadOnlyList<Lane>>([new Lane(item.StartsWith("vendor", StringComparison.Ordinal) ? "vendor" : item, 3)]),
            maxParallel: 8,
            async item =>
            {
                var isVendor = item.StartsWith("vendor", StringComparison.Ordinal);
                lock (gate)
                {
                    most = Math.Max(most, ++now);
                    mostVendor = Math.Max(mostVendor, vendor += isVendor ? 1 : 0);
                }

                order.Enqueue(item);
                await Task.Delay(20);
                lock (gate)
                {
                    now--;
                    vendor -= isVendor ? 1 : 0;
                }

                return item;
            });

        Assert.Equal(items.Order(), done.Order());
        Assert.Equal(3, mostVendor);
        Assert.Equal(8, most);
        Assert.Equal(5, order.Take(8).Count(i => i.StartsWith("own", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Once_the_time_is_spent_nothing_else_starts()
    {
        var started = 0;

        var done = await LaneQueue.RunAsync(
            Enumerable.Range(0, 10), _ => Task.FromResult<IReadOnlyList<Lane>>([]), 1, i => Task.FromResult(Interlocked.Increment(ref started)), stop: () => started >= 4);

        Assert.Equal(4, done.Count);
    }

    [Fact]
    public void A_provider_is_slow_after_enough_long_answers_and_no_longer_when_it_recovers()
    {
        var providers = new Providers();
        var slow = new Uri("https://a.vendor.it/x");
        var quick = new Uri("https://www.comune.b.pv.it/y");
        for (var i = 0; i < 9; i++)
        {
            providers.Took(slow, TimeSpan.FromSeconds(20));
            providers.Took(quick, TimeSpan.FromSeconds(1));
        }

        Assert.False(providers.IsSlow(slow)); // too few to say
        providers.Took(slow, TimeSpan.FromSeconds(20));
        providers.Took(quick, TimeSpan.FromSeconds(30)); // one long answer is not a slow provider
        Assert.True(providers.IsSlow(new Uri("https://b.vendor.it/z"))); // the same vendor, another site
        Assert.False(providers.IsSlow(quick));

        for (var i = 0; i < 20; i++)
        {
            providers.Took(slow, TimeSpan.FromSeconds(1));
        }

        Assert.False(providers.IsSlow(slow));
    }

    [Fact]
    public async Task Slow_items_alone_are_not_waited_for()
    {
        var started = new ConcurrentQueue<string>();
        var tail = new SlowTail<string>(i => i.StartsWith("slow", StringComparison.Ordinal), TimeSpan.FromMilliseconds(100), () => DateTimeOffset.UtcNow) { LookEvery = TimeSpan.FromMilliseconds(20) };

        var done = await LaneQueue.RunAsync(
            Enumerable.Range(0, 50).Select(i => $"slow {i}").Concat(Enumerable.Range(0, 10).Select(i => $"quick {i}")),
            item => Task.FromResult<IReadOnlyList<Lane>>([new Lane(item.Split(' ')[0], 2)]),
            maxParallel: 8,
            async item =>
            {
                started.Enqueue(item);
                if (item == "slow 0")
                {
                    // An item of many requests looks at the tail by itself, and stops halfway.
                    while (!tail.IsOver)
                    {
                        await Task.Delay(5);
                    }
                }

                await Task.Delay(item.StartsWith("slow", StringComparison.Ordinal) ? 40 : 20);
                return item;
            },
            tail: tail);

        Assert.Equal(started.Order(), done.Order());                                               // what started was finished
        Assert.Equal(10, done.Count(i => i.StartsWith("quick", StringComparison.Ordinal)));        // the others all done
        Assert.InRange(done.Count(i => i.StartsWith("slow", StringComparison.Ordinal)), 1, 25);    // the slow ones left for later
        Assert.True(tail.IsOver);
    }

    [Fact]
    public async Task The_last_few_items_are_not_waited_for_either()
    {
        var tail = new SlowTail<string>(_ => false, TimeSpan.FromMilliseconds(100), () => DateTimeOffset.UtcNow) { LookEvery = TimeSpan.FromMilliseconds(20), Few = 2 };

        var done = await LaneQueue.RunAsync(
            ["long 1", "long 2", .. Enumerable.Range(0, 20).Select(i => $"short {i}")],
            _ => Task.FromResult<IReadOnlyList<Lane>>([]),
            maxParallel: 4,
            async item =>
            {
                while (item.StartsWith("long", StringComparison.Ordinal) && !tail.IsOver) // many requests, one after the other
                {
                    await Task.Delay(5);
                }

                await Task.Delay(20);
                return item;
            },
            tail: tail);

        Assert.Equal(22, done.Count); // the long ones stopped by themselves, once they were alone

        var more = new SlowTail<int>(_ => false, TimeSpan.Zero, () => DateTimeOffset.UtcNow) { Few = 2 };
        more.Look([1, 2, 3]);
        Assert.False(more.IsOver); // three are not a few
        more.Look([1, 2]);
        Assert.True(more.IsOver);
    }

    [Fact]
    public async Task Near_the_end_only_the_quick_items_start()
    {
        var tail = new SlowTail<string>(i => i.StartsWith("slow", StringComparison.Ordinal), TimeSpan.FromMinutes(5), () => DateTimeOffset.UtcNow, tooLate: () => true);

        var done = await LaneQueue.RunAsync(["slow 1", "quick 1", "slow 2", "quick 2"], _ => Task.FromResult<IReadOnlyList<Lane>>([]), 4, Task.FromResult, tail: tail);

        Assert.Equal(["quick 1", "quick 2"], done.Order());
    }

    /// <summary>Answers "too many requests" to the first requests of a domain (all of them when negative), and counts them.</summary>
    private sealed class Busy(int refusals, TimeSpan? retryAfter = null) : HttpMessageHandler
    {
        private int _refusals = refusals;

        public List<string> Requested { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Requested)
            {
                if (request.RequestUri!.AbsolutePath == "/robots.txt")
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request });
                }

                Requested.Add(request.RequestUri.AbsoluteUri);
                var refused = request.RequestUri.Host.EndsWith("vendor.it", StringComparison.Ordinal) && _refusals-- != 0;
                var response = new HttpResponseMessage(refused ? HttpStatusCode.TooManyRequests : HttpStatusCode.OK) { Content = new StringContent("a;b\n1;2\n"), RequestMessage = request };
                response.Headers.RetryAfter = refused && retryAfter is { } wait ? new RetryConditionHeaderValue(wait) : null;
                return Task.FromResult(response);
            }
        }
    }

    private static PoliteFetcher Fetcher(HttpMessageHandler server) =>
        new(new HttpClient(server), new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero }, new Providers(new ProviderOptions { Pauses = NoPause }));

    [Fact]
    public async Task A_request_is_tried_again_after_the_pause()
    {
        var server = new Busy(refusals: 2);

        var page = await Fetcher(server).GetAsync(new Uri("https://a.vendor.it/"), CancellationToken.None);

        Assert.True(page.Ok);
        Assert.Equal(3, server.Requested.Count);
    }

    [Fact]
    public async Task A_provider_that_insists_is_left_in_peace_and_the_others_are_not()
    {
        var server = new Busy(refusals: -1);
        var web = Fetcher(server);

        var first = await web.GetAsync(new Uri("https://a.vendor.it/"), CancellationToken.None);
        var sibling = await web.GetAsync(new Uri("https://b.vendor.it/"), CancellationToken.None);
        var other = await web.GetAsync(new Uri("https://www.comune.a.to.it/"), CancellationToken.None);

        Assert.Equal((false, 429), (first.Ok, first.Status!.Value));
        Assert.Equal((false, 429), (sibling.Ok, sibling.Status!.Value));
        Assert.True(other.Ok);
        Assert.Equal(["https://a.vendor.it/", "https://a.vendor.it/", "https://a.vendor.it/", "https://www.comune.a.to.it/"], server.Requested); // b was not even asked
        Assert.Equal(Util.Reason.RateLimited, Util.Reasons.OfRequest(sibling.Status, sibling.Problem));
    }

    [Fact]
    public async Task A_provider_that_asks_for_a_long_wait_is_left_at_once()
    {
        var server = new Busy(refusals: -1, TimeSpan.FromHours(1));

        await Fetcher(server).GetAsync(new Uri("https://a.vendor.it/"), CancellationToken.None);

        Assert.Single(server.Requested);
    }

    [Fact]
    public async Task The_links_of_a_provider_that_insists_wait_for_the_next_run()
    {
        var server = new Busy(refusals: -1);
        var record = Fixtures.Published(
            "A02", null, false, ("2025", "https://a.vendor.it/1.csv", "CSV"), ("2025", "https://a.vendor.it/2.csv", "CSV"), ("2025", "https://b.vendor.it/3.csv", "CSV"), ("2025", "https://www.comune.a.to.it/4.csv", "CSV"));
        var checker = new Checker(
            server, new CheckOptions { DelayPerHost = TimeSpan.Zero, RetryDelays = [TimeSpan.Zero, TimeSpan.Zero], MaxParallelHosts = 1 },
            () => new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero), TextWriter.Null, new Providers(new ProviderOptions { Pauses = NoPause }));

        var result = await checker.RunAsync(Fixtures.Repository(Fixtures.Entry(Fixtures.Municipality(), record)), new StateFile(), CancellationToken.None);

        // The one refused is remembered, so that next time the others come first; the rest was not touched.
        Assert.Equal(["https://a.vendor.it/1.csv", "https://www.comune.a.to.it/4.csv"], result.State.Urls.Keys.Order());
        Assert.Equal("rate_limited", result.State.Urls["https://a.vendor.it/1.csv"].Reason);
        Assert.Equal((4, 2, 2), (result.UrlsDue, result.UrlsChecked, result.UrlsRefused));
        Assert.Equal(3, server.Requested.Count(u => u.Contains("vendor", StringComparison.Ordinal)));
    }

    /// <summary>It writes down when each request came, and how many there were at once. Its robots.txt asks for a wait.</summary>
    private sealed class Watched(string robots) : HttpMessageHandler
    {
        private int _now;

        public ConcurrentQueue<(string Url, long At)> Requested { get; } = [];

        public int AtOnce { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            AtOnce = Math.Max(AtOnce, Interlocked.Increment(ref _now));
            Requested.Enqueue((request.RequestUri!.AbsoluteUri, System.Diagnostics.Stopwatch.GetTimestamp()));
            await Task.Delay(10, cancellationToken);
            Interlocked.Decrement(ref _now);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(request.RequestUri.AbsolutePath == "/robots.txt" ? robots : "<html></html>"), RequestMessage = request };
        }
    }

    private static ItalianOpenData.Loading.Repository Links(params string[] urls) =>
        Fixtures.Repository(Fixtures.Entry(Fixtures.Municipality(), Fixtures.Published("A02", null, false, urls.Select(u => ("2025", u, "HTML")).ToArray())));

    [Fact]
    public async Task Two_readings_of_one_site_at_the_same_time_keep_the_wait_it_asks_for()
    {
        // The search for documents in the background, and the check of the links: on 30 December 2026 each counted its own waits.
        var server = new Watched("User-agent: *\nCrawl-delay: 0.3\n");
        var providers = new Providers();
        var web = new PoliteFetcher(new HttpClient(server), new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero }, providers);
        await web.GetAsync(new Uri("https://a.vendor.it/0"), CancellationToken.None); // both know robots.txt from here on
        var checker = new Checker(server, new CheckOptions { DelayPerHost = TimeSpan.Zero, RespectRobots = true }, () => DateTimeOffset.UtcNow, TextWriter.Null, providers);

        await Task.WhenAll(
            checker.RunAsync(Links("https://a.vendor.it/1", "https://a.vendor.it/2"), new StateFile(), CancellationToken.None),
            web.GetAsync(new Uri("https://a.vendor.it/3"), CancellationToken.None),
            web.GetAsync(new Uri("https://a.vendor.it/4"), CancellationToken.None));

        var times = server.Requested.Where(r => !r.Url.EndsWith("robots.txt", StringComparison.Ordinal)).Select(r => r.At).ToList();
        Assert.Equal(5, times.Count);
        Assert.Equal(1, server.AtOnce);
        Assert.All(times.Zip(times.Skip(1)), pair => Assert.True(System.Diagnostics.Stopwatch.GetElapsedTime(pair.First, pair.Second) >= TimeSpan.FromMilliseconds(280)));
    }

    [Fact]
    public async Task The_links_of_some_sites_are_read_apart_a_few_at_once_and_kept()
    {
        var server = new Watched("");
        var now = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
        var repository = Links("https://a.vendor.it/1", "https://b.vendor.it/2", "https://c.vendor.it/3", "https://www.comune.a.to.it/4");
        var read = new ConcurrentQueue<CheckedLink>();
        bool Slow(Uri uri) => uri.Host.EndsWith("vendor.it", StringComparison.Ordinal);
        var options = new CheckOptions { DelayPerHost = TimeSpan.Zero, Where = Slow, PerProvider = 1 };
        var checker = new Checker(server, options, () => now, TextWriter.Null);

        Assert.Equal(3, checker.Due(repository, new StateFile()).Count);
        var apart = await checker.RunAsync(repository, new StateFile(), CancellationToken.None, read.Enqueue);
        var others = await new Checker(server, options with { Where = uri => !Slow(uri) }, () => now, TextWriter.Null).RunAsync(repository, new StateFile(), CancellationToken.None);

        Assert.Equal((3, 3, 1), (apart.UrlsDue, apart.UrlsChecked, server.AtOnce));
        Assert.Equal((1, 1), (others.UrlsDue, others.UrlsChecked));
        var kept = Checker.Keep(others.State, read, now);
        Assert.Equal(4, kept.Urls.Count);
        Assert.All(kept.Urls.Values, u => Assert.Equal("ok", u.Outcome));
    }

    [Fact]
    public async Task A_check_that_is_told_to_stop_starts_no_other_link()
    {
        var read = new ConcurrentQueue<CheckedLink>();
        var checker = new Checker(
            new Watched(""), new CheckOptions { DelayPerHost = TimeSpan.Zero, Stop = () => !read.IsEmpty }, () => DateTimeOffset.UtcNow, TextWriter.Null);

        await checker.RunAsync(Links("https://a.vendor.it/1", "https://a.vendor.it/2", "https://a.vendor.it/3"), new StateFile(), CancellationToken.None, read.Enqueue);

        Assert.Single(read);
    }

    /// <summary>A server where no site of "down.it" answers, and all the others do; it counts the requests.</summary>
    private sealed class PartlyDown : HttpMessageHandler
    {
        public ConcurrentQueue<string> Requested { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requested.Enqueue(request.RequestUri!.AbsoluteUri);
            return request.RequestUri.Host.Contains("down", StringComparison.Ordinal)
                ? throw new HttpRequestException(HttpRequestError.ConnectionError, "reset")
                : Task.FromResult(new HttpResponseMessage(request.RequestUri.AbsolutePath == "/robots.txt" ? HttpStatusCode.NotFound : HttpStatusCode.OK) { Content = new StringContent("<html></html>"), RequestMessage = request });
        }
    }

    [Fact]
    public async Task A_server_that_never_answers_is_not_waited_for_at_each_of_its_sites()
    {
        var server = new PartlyDown();
        var providers = new Providers(new ProviderOptions { SilentAfter = 4, Resolve = host => Task.FromResult<string?>(host.Contains("down", StringComparison.Ordinal) ? "192.0.2.7" : "192.0.2.8") });
        var web = new PoliteFetcher(new HttpClient(server), new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero }, providers);

        // Sites of different domains on one server: two requests each (robots.txt, twice).
        var pages = new List<WebPage>();
        foreach (var name in new[] { "a", "b", "c", "d" })
        {
            pages.Add(await web.GetAsync(new Uri($"https://www.down-{name}.it/"), CancellationToken.None));
        }

        var other = await web.GetAsync(new Uri("https://www.comune.a.to.it/"), CancellationToken.None);

        Assert.All(pages, p => Assert.Equal(Util.Reason.Unreachable, Util.Reasons.OfRequest(p.Status, p.Problem)));
        Assert.Equal(4, server.Requested.Count(u => u.Contains("down", StringComparison.Ordinal))); // c and d were not asked
        Assert.True(other.Ok);
        Assert.True(providers.IsLeftAlone(new Uri("https://www.down-c.it/")));
        Assert.False(providers.IsLeftAlone(new Uri("https://www.comune.a.to.it/")));
    }

    [Fact]
    public void One_answer_is_enough_to_go_on_asking()
    {
        var providers = new Providers(new ProviderOptions { SilentAfter = 3 });
        var site = new Uri("https://a.vendor.it/");
        providers.Unanswered(site);
        providers.Unanswered(site);
        providers.Answered(new Uri("https://b.vendor.it/"));
        providers.Unanswered(site);
        providers.Unanswered(site);

        Assert.False(providers.IsSilent(site));

        providers.Unanswered(site);
        Assert.True(providers.IsSilent(new Uri("https://c.vendor.it/")));
    }

    [Fact]
    public async Task The_root_of_a_site_that_just_did_not_answer_is_not_asked_again()
    {
        var server = new PartlyDown();

        await Fetcher(server).GetBestAsync(new Uri("https://www.down.it/it/home"), tryRoot: true, CancellationToken.None);

        Assert.Equal(2, server.Requested.Count); // robots.txt, twice, instead of four times
    }
}
