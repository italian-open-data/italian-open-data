using System.Net;
using System.Text;
using ItalianOpenData.Checks;

namespace ItalianOpenData.Tests;

public class CheckerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 3, 17, 0, TimeSpan.Zero);

    private static readonly CheckOptions Fast = new() { DelayPerHost = TimeSpan.Zero, RetryDelays = [TimeSpan.Zero, TimeSpan.Zero] };

    /// <summary>A fake web server: answers from a routing function and records every request.</summary>
    private sealed class FakeServer(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var response = respond(request);
            response.RequestMessage ??= request;
            return Task.FromResult(response);
        }
    }

    private static HttpResponseMessage Text(string body, string mediaType = "text/csv") =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, mediaType) };

    private static async Task<CheckResult> Run(FakeServer server, StateFile? previous = null, CheckOptions? options = null, params (string Period, string Url, string Format)[] editions)
    {
        var record = Fixtures.Published("A02", "CC-BY-4.0", true, editions);
        var repository = Fixtures.Repository(Fixtures.Entry(Fixtures.Municipality(), record));
        var checker = new Checker(server, options ?? Fast, () => Now, TextWriter.Null);
        return await checker.RunAsync(repository, previous ?? new StateFile(), CancellationToken.None);
    }

    [Fact]
    public async Task Downloads_hashes_and_inspects_files()
    {
        var server = new FakeServer(r => r.RequestUri!.AbsolutePath == "/robots.txt" ? new HttpResponseMessage(HttpStatusCode.NotFound) : Text("a;b\n1;2\n"));

        var result = await Run(server, editions: ("2024", "https://e.org/24.csv", "CSV"));

        var state = result.State.Urls["https://e.org/24.csv"];
        Assert.Equal("ok", state.Outcome);
        Assert.Equal("CSV", state.DetectedFormat);
        Assert.Equal(64, state.Sha256!.Length);
        Assert.Equal(Now, state.FirstSeenAt);
        Assert.Null(state.FailingSince);
        Assert.Contains(server.Requests, r => r.Headers.UserAgent.ToString().StartsWith(CheckOptions.ProductToken, StringComparison.Ordinal));
    }

    /// <summary>A body that breaks while being read, as a damaged gzip or brotli response does.</summary>
    private sealed class BrokenContent(Exception error) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context) => throw error;

        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(new BrokenStream(error));

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private sealed class BrokenStream(Exception error) : MemoryStream
    {
        public override int Read(byte[] buffer, int offset, int count) => throw error;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => throw error;
    }

    [Theory]
    [InlineData("io")]
    [InlineData("invalid-data")]
    public async Task A_response_that_cannot_be_read_is_that_links_failure_not_the_runs(string kind)
    {
        Exception error = kind == "io"
            ? new IOException("The underlying compression routine returned an unexpected error code.")
            : new InvalidDataException("Decoder ran into invalid data.");
        var server = new FakeServer(r => r.RequestUri!.AbsolutePath switch
        {
            "/robots.txt" => new HttpResponseMessage(HttpStatusCode.NotFound),
            "/24.csv" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new BrokenContent(error) },
            _ => Text("a;b\n1;2\n"),
        });

        var result = await Run(server, editions: [("2024", "https://e.org/24.csv", "CSV"), ("2025", "https://e.org/25.csv", "CSV")]);

        Assert.Equal("network_error", result.State.Urls["https://e.org/24.csv"].Outcome);
        Assert.Equal("ok", result.State.Urls["https://e.org/25.csv"].Outcome);
    }

    [Theory]
    [InlineData("PDF-TEXT", "ok", 20, null, 30)] // a file that never changed
    [InlineData("PDF-TEXT", "not_modified", 1, null, 30)] // from its second check on, whatever its age
    [InlineData(null, "too_large", 20, null, 30)]
    [InlineData("XML", "ok", 20, 2, 7)] // a file that changes, like a feed
    [InlineData("XML", "ok", 40, 12, 12)] // …and then stays the same for a while
    [InlineData("HTML", "ok", 3, null, 7)] // a web page: we do not know yet
    [InlineData("HTML", "ok", 20, null, 20)] // the same for 20 days: it can wait as many
    [InlineData("HTML", "ok", 90, null, 30)]
    [InlineData("PDF-TEXT", "broken_link", 20, null, 7)] // a repair is noticed soon
    [InlineData("PDF-TEXT", "blocked_by_robots", 20, null, 7)]
    public void What_stays_the_same_is_checked_less_often(string? format, string outcome, int seenDaysAgo, int? changedDaysAgo, int days)
    {
        var last = new UrlState
        {
            Url = "https://e.org/x", Outcome = outcome, DetectedFormat = format, HttpStatus = outcome == "broken_link" ? 404 : 200,
            FirstSeenAt = Now.AddDays(-seenDaysAgo), LastChangedAt = Now.AddDays(-(changedDaysAgo ?? seenDaysAgo)), LastCheckedAt = Now,
        };
        Assert.Equal(TimeSpan.FromDays(days), Checker.Interval(last, TimeSpan.FromDays(7), TimeSpan.FromDays(30)));
        Assert.Equal(TimeSpan.FromDays(7), Checker.Interval(last, TimeSpan.FromDays(7), null));
    }

    [Fact]
    public async Task A_run_leaves_the_files_that_never_changed_for_later()
    {
        var previous = new StateFile();
        foreach (var (name, format) in new[] { ("file", "CSV"), ("page", "HTML") })
        {
            var url = $"https://e.org/{name}";
            previous.Urls[url] = new UrlState { Url = url, Outcome = "ok", DetectedFormat = format, FirstSeenAt = Now.AddDays(-10), LastChangedAt = Now.AddDays(-10), LastCheckedAt = Now.AddDays(-10) };
        }

        var server = new FakeServer(r => r.RequestUri!.AbsolutePath == "/robots.txt" ? new HttpResponseMessage(HttpStatusCode.NotFound) : Text("a;b\n1;2\n"));
        var options = new CheckOptions { DelayPerHost = TimeSpan.Zero, RetryDelays = [], MaxAge = TimeSpan.FromDays(7), MaxAgeStable = TimeSpan.FromDays(30) };
        await Run(server, previous, options, ("2025", "https://e.org/file", "CSV"), ("2026", "https://e.org/page", "HTML"));

        Assert.Equal(["/robots.txt", "/page"], server.Requests.Select(r => r.RequestUri!.AbsolutePath));
    }

    [Fact]
    public async Task Sends_conditional_requests_and_keeps_the_previous_fingerprint_on_304()
    {
        var previous = new StateFile();
        previous.Urls["https://e.org/24.csv"] = new UrlState
        {
            Url = "https://e.org/24.csv", Outcome = "ok", ETag = "\"v1\"", Sha256 = "old-hash", DetectedFormat = "CSV",
            FirstSeenAt = Now.AddDays(-7), LastChangedAt = Now.AddDays(-7),
        };
        var server = new FakeServer(r =>
            r.RequestUri!.AbsolutePath == "/robots.txt" ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : r.Headers.IfNoneMatch.Any(t => t.Tag == "\"v1\"") ? new HttpResponseMessage(HttpStatusCode.NotModified)
            : Text("changed"));

        var result = await Run(server, previous, editions: ("2024", "https://e.org/24.csv", "CSV"));

        var state = result.State.Urls["https://e.org/24.csv"];
        Assert.Equal("not_modified", state.Outcome);
        Assert.Equal("old-hash", state.Sha256);
        Assert.Equal(Now.AddDays(-7), state.FirstSeenAt);
        Assert.Equal(0, result.UrlsChanged);
    }

    [Fact]
    public async Task Detects_changed_content()
    {
        var previous = new StateFile();
        previous.Urls["https://e.org/24.csv"] = new UrlState { Url = "https://e.org/24.csv", Outcome = "ok", Sha256 = "old-hash" };
        var server = new FakeServer(_ => Text("a;b\n1;2\n"));

        var result = await Run(server, previous, editions: ("2024", "https://e.org/24.csv", "CSV"));

        Assert.Equal(1, result.UrlsChanged);
        Assert.Equal(Now, result.State.Urls["https://e.org/24.csv"].LastChangedAt);
    }

    [Fact]
    public async Task Records_broken_links_and_when_they_started_failing()
    {
        var since = Now.AddDays(-14);
        var previous = new StateFile();
        previous.Urls["https://e.org/24.csv"] = new UrlState { Url = "https://e.org/24.csv", Outcome = "broken_link", FailingSince = since };
        var server = new FakeServer(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        var result = await Run(server, previous, editions: ("2024", "https://e.org/24.csv", "CSV"));

        var state = result.State.Urls["https://e.org/24.csv"];
        Assert.Equal("broken_link", state.Outcome);
        Assert.Equal(404, state.HttpStatus);
        Assert.Equal(since, state.FailingSince);
    }

    [Fact]
    public async Task Flags_an_html_page_served_in_place_of_the_file()
    {
        var server = new FakeServer(_ => Text("<!DOCTYPE html><html><body>Accesso negato</body></html>", "text/html"));
        var result = await Run(server, editions: ("2024", "https://e.org/24.csv", "CSV"));
        var state = result.State.Urls["https://e.org/24.csv"];
        Assert.Equal("corrupted", state.Outcome);
        Assert.Equal("html_instead_of_file", state.Problem);
    }

    [Fact]
    public async Task Retries_server_errors()
    {
        var calls = 0;
        var server = new FakeServer(r =>
            r.RequestUri!.AbsolutePath == "/robots.txt" ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : ++calls < 3 ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : Text("a;b\n1;2\n"));

        var result = await Run(server, editions: ("2024", "https://e.org/24.csv", "CSV"));

        Assert.Equal(3, calls);
        Assert.Equal("ok", result.State.Urls["https://e.org/24.csv"].Outcome);
    }

    [Fact]
    public async Task Respects_robots_txt()
    {
        var server = new FakeServer(r => r.RequestUri!.AbsolutePath == "/robots.txt"
            ? Text("User-agent: *\nDisallow: /private\n", "text/plain")
            : Text("a;b\n1;2\n"));

        var result = await Run(server, editions: ("2024", "https://e.org/private/24.csv", "CSV"));

        Assert.Equal("blocked_by_robots", result.State.Urls["https://e.org/private/24.csv"].Outcome);
        Assert.DoesNotContain(server.Requests, r => r.RequestUri!.AbsolutePath == "/private/24.csv");
    }

    [Fact]
    public async Task Nothing_is_asked_for_when_robots_txt_cannot_be_known()
    {
        var server = new FakeServer(r => r.RequestUri!.AbsolutePath == "/robots.txt" ? throw new HttpRequestException("reset") : Text("a;b\n1;2\n"));

        var result = await Run(server, editions: ("2024", "https://e.org/24.csv", "CSV"));

        Assert.Equal("network_error", result.State.Urls["https://e.org/24.csv"].Outcome);
        Assert.Equal(["/robots.txt", "/robots.txt"], server.Requests.Select(r => r.RequestUri!.AbsolutePath));
    }

    [Fact]
    public async Task Stops_downloading_files_that_are_too_large()
    {
        var server = new FakeServer(_ => Text(new string('x', 5000)));
        var result = await Run(server, options: new CheckOptions { DelayPerHost = TimeSpan.Zero, RetryDelays = [], MaxBytes = 1000 }, editions: ("2024", "https://e.org/24.csv", "CSV"));
        Assert.Equal("too_large", result.State.Urls["https://e.org/24.csv"].Outcome);
    }

    [Fact]
    public async Task Network_failures_are_reported_not_thrown()
    {
        var server = new FakeServer(_ => throw new HttpRequestException("Name or service not known"));
        var result = await Run(server, editions: ("2024", "https://e.org/24.csv", "CSV"));
        Assert.Equal("network_error", result.State.Urls["https://e.org/24.csv"].Outcome);
    }

    /// <summary>
    /// A run opens tens of thousands of files: on 23 December 2026 two runs died because each one stayed in memory
    /// until the end.
    /// </summary>
    [Fact]
    public async Task Files_do_not_stay_in_memory_once_inspected()
    {
        const int files = 50, size = 4 * 1024 * 1024;
        var held = 0L;
        var before = GC.GetTotalMemory(forceFullCollection: true);
        var server = new FakeServer(r =>
        {
            if (r.RequestUri!.AbsolutePath == "/robots.txt")
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            if (r.RequestUri.AbsolutePath == $"/{files - 1}.csv")
            {
                held = GC.GetTotalMemory(forceFullCollection: true) - before;
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[size]) };
        });

        var result = await Run(server, editions: [.. Enumerable.Range(0, files).Select(i => ($"{1900 + i}", $"https://e.org/{i:00}.csv", "CSV"))]);

        Assert.Equal(files, result.State.Urls.Values.Count(u => u.Bytes == size && u.Sha256 is not null));
        Assert.InRange(held, long.MinValue, files * (long)size / 2);
    }
}
