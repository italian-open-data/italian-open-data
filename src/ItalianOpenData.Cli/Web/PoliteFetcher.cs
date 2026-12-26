using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using ItalianOpenData.Checks;
using ItalianOpenData.Survey;

namespace ItalianOpenData.Web;

public sealed class FetcherOptions
{
    public TimeSpan DelayPerHost { get; init; } = TimeSpan.FromSeconds(2);

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(25);

    /// <summary>Pages larger than this are cut. MyCity writes the whole index in every page: 3.3 MB before the attachments.</summary>
    public int MaxPageBytes { get; init; } = 6 * 1024 * 1024;

    /// <summary>For the script of a site built by JavaScript, which holds its menus: up to 16 MB, about a tenth of it compressed.</summary>
    public int MaxScriptBytes { get; init; } = 24 * 1024 * 1024;

    /// <summary>For a file downloaded whole: Tuscany's timetables, 0.5 MB a second, take more than 5 minutes.</summary>
    public TimeSpan DownloadTimeout { get; init; } = TimeSpan.FromMinutes(15);

    public required string UserAgent { get; init; }

    /// <summary>The site whose pages would like to read the answers: some servers say who may (<see cref="WebPage.OpenToPages"/>) only when it is named.</summary>
    public string? Origin { get; init; }
}

/// <summary>What robots.txt says for a site, plus what it reveals about the site (its text and Server header).</summary>
public sealed record RobotsInfo(RobotsTxt Rules, string? Text, string? Server)
{
    /// <summary>Why robots.txt could not be asked for (the connection failed, twice): nothing of the site is read, since it may forbid it.</summary>
    public string? Problem { get; init; }
}

/// <summary>The outcome of one page request.</summary>
public sealed record WebPage(bool Ok, Uri? FinalUrl, int? Status, string? Html, string? Problem, string? Server = null, RobotsInfo? Robots = null)
{
    /// <summary>robots.txt forbids this page: we never try another way in.</summary>
    public bool RobotsBlocked { get; init; }

    /// <summary>Where a redirect the HTTP client did not follow leads (https to http, which .NET never follows by itself).</summary>
    public Uri? RedirectTo { get; init; }

    /// <summary>"PDF", "ZIP"… when the address serves a file and not a page: nothing of it is read (<see cref="Html"/> is empty).</summary>
    public string? FileFormat { get; init; }

    public bool IsFile => FileFormat is not null;

    /// <summary>The bytes of a file asked for with <see cref="PoliteFetcher.DownloadAsync"/>.</summary>
    public byte[]? Content { get; init; }

    public DateTimeOffset? LastModified { get; init; }

    /// <summary>For a file: whether its server lets the pages of any site, or of <see cref="FetcherOptions.Origin"/>, read it in the browser (CORS).</summary>
    public bool OpenToPages { get; init; }
}

/// <summary>
/// Downloads public HTML pages the polite way: robots.txt is read once per site and respected, requests to the
/// same host are one at a time with a pause between them, those to the same provider a few at a time, and a provider that
/// asks to slow down is obeyed (<see cref="Web.Providers"/>); anti-bot pages are reported, not bypassed.
/// Shared by the survey and the adapters.
/// </summary>
public sealed class PoliteFetcher
{
    private readonly HttpClient _client;
    private readonly FetcherOptions _options;
    private readonly Providers _providers;
    private readonly ConcurrentDictionary<string, Task<RobotsInfo>> _robots = new(StringComparer.OrdinalIgnoreCase);

    public PoliteFetcher(HttpClient client, FetcherOptions options, Providers? providers = null)
    {
        _client = client;
        _options = options;
        _providers = providers ?? new Providers();
    }

    public Providers Providers => _providers;

    public HttpClient Client => _client;

    /// <summary>
    /// Fetches a page trying, in order: https, the address as given, and (if asked) the root of the host.
    /// A robots.txt refusal ends the attempts.
    /// </summary>
    public async Task<WebPage> GetBestAsync(Uri url, bool tryRoot, CancellationToken cancellationToken)
    {
        var attempts = new List<Uri> { HtmlLinks.UpgradeToHttps(url), url };
        if (tryRoot && url.AbsolutePath != "/")
        {
            attempts.Add(new Uri(HtmlLinks.UpgradeToHttps(url), "/"));
        }

        WebPage? first = null;
        var silent = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var attempt in attempts.DistinctBy(u => u.AbsoluteUri))
        {
            var site = attempt.GetLeftPart(UriPartial.Authority);
            if (silent.Contains(site))
            {
                continue; // it was just asked, twice, without an answer: another of its pages would be the same wait
            }

            var page = await GetAsync(attempt, cancellationToken);
            if (page.Ok || page.RobotsBlocked)
            {
                return page;
            }

            first ??= page;
            if (page.Robots?.Problem is not null)
            {
                silent.Add(site);
            }
        }

        return first!;
    }

    /// <summary>Redirects followed by hand at most, after the ones the HTTP client follows.</summary>
    public const int MaxManualRedirects = 3;

    /// <summary>
    /// Downloads a page. A redirect from https to http (a municipality's site sending to a vendor's application) is
    /// followed here, since the HTTP client never follows it: the address is public, robots.txt is checked again.
    /// </summary>
    public Task<WebPage> GetAsync(Uri url, CancellationToken cancellationToken) => FollowAsync(url, null, false, cancellationToken);

    /// <summary>
    /// Downloads a file whole, in memory (<see cref="WebPage.Content"/>): same rules as a page. One larger than
    /// <paramref name="maxBytes"/> is a failure, never cut.
    /// </summary>
    public Task<WebPage> DownloadAsync(Uri url, int maxBytes, CancellationToken cancellationToken) => FollowAsync(url, maxBytes, true, cancellationToken);

    private async Task<WebPage> FollowAsync(Uri url, int? maxBytes, bool file, CancellationToken cancellationToken)
    {
        var page = await SendAsync(url, () => new HttpRequestMessage(HttpMethod.Get, url), cancellationToken, maxBytes, file);
        for (var hop = 0; hop < MaxManualRedirects && page.RedirectTo is { } next; hop++)
        {
            page = await SendAsync(next, () => new HttpRequestMessage(HttpMethod.Get, next), cancellationToken, maxBytes, file);
        }

        return page;
    }

    /// <summary>Downloads the text of a script, or the data, a page asks for: same rules as a page, with room for a larger one.</summary>
    public Task<WebPage> GetScriptAsync(Uri url, CancellationToken cancellationToken) =>
        SendAsync(url, () => new HttpRequestMessage(HttpMethod.Get, url) { Headers = { { "Accept", "application/json,*/*;q=0.8" } } }, cancellationToken, _options.MaxScriptBytes);

    /// <summary>
    /// Submits a page's public search form, as a person does with its button: same rules as <see cref="GetAsync"/>
    /// (robots.txt, one request at a time per host, the pause between requests). Only for forms that need no login.
    /// </summary>
    public Task<WebPage> PostFormAsync(Uri url, IEnumerable<KeyValuePair<string, string>> fields, CancellationToken cancellationToken)
    {
        var body = fields.ToList();
        return SendAsync(url, () => new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(body) }, cancellationToken);
    }

    /// <summary>Asks a public search service a question, in the way its documentation says: same rules as a page, and the answer whole in <see cref="WebPage.Content"/>.</summary>
    public Task<WebPage> PostJsonAsync(Uri url, string json, int maxBytes, CancellationToken cancellationToken) =>
        SendAsync(url, () => new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"), Headers = { { "Accept", "application/json" } } }, cancellationToken, maxBytes, file: true);

    private async Task<WebPage> SendAsync(Uri url, Func<HttpRequestMessage> make, CancellationToken cancellationToken, int? maxBytes = null, bool file = false)
    {
        await _providers.LanesAsync(url); // whose server it is, to know whether it answers
        if (_providers.IsSilent(url))
        {
            return NotAsked(url);
        }

        var robots = await RobotsAsync(url, cancellationToken);
        if (Closed(url, robots) is { } closed)
        {
            return closed;
        }

        for (var attempt = 0; ; attempt++)
        {
            if (_providers.IsRefusing(url))
            {
                return new WebPage(false, url, 429, null, "HTTP 429 (the provider keeps asking to slow down: left for the next run)", robots.Server, robots);
            }

            var (page, slowDown, retryAfter) = await SendOnceAsync(url, make, robots, maxBytes ?? _options.MaxPageBytes, file, cancellationToken);
            if (!slowDown || !_providers.SlowDown(url, attempt, retryAfter))
            {
                return page;
            }

            await _providers.PauseAsync(url, cancellationToken);
        }
    }

    /// <summary>The robots.txt of a site, asked for once; again at the next page only when the connection failed.</summary>
    private async Task<RobotsInfo> RobotsAsync(Uri url, CancellationToken cancellationToken)
    {
        var site = $"{url.Scheme}://{url.Authority}";
        var asked = _robots.GetOrAdd(site, _ => FetchRobotsAsync(url, cancellationToken));
        var robots = await asked;
        if (robots.Problem is not null)
        {
            _robots.TryRemove(KeyValuePair.Create(site, asked));
        }

        return robots;
    }

    private const string LeftAlone = "connection not tried: its server did not answer any of the last requests (left for the next run)";

    /// <summary>The page in place of one that is not asked for, because its server has stopped answering.</summary>
    private static WebPage NotAsked(Uri url) => new(false, url, null, null, LeftAlone, null, new RobotsInfo(RobotsTxt.AllowAll, null, null) { Problem = LeftAlone });

    /// <summary>The page in place of one we may not ask for; null when we may.</summary>
    private static WebPage? Closed(Uri url, RobotsInfo robots) =>
        robots.Problem is not null ? new WebPage(false, url, null, null, robots.Problem, null, robots)
        : !robots.Rules.IsAllowed(url) ? new WebPage(false, url, null, null, "blocked by robots.txt", robots.Server, robots) { RobotsBlocked = true }
        : null;

    /// <summary>One request, in its turn; and whether the answer was to slow down.</summary>
    private async Task<(WebPage Page, bool SlowDown, TimeSpan? RetryAfter)> SendOnceAsync(Uri url, Func<HttpRequestMessage> make, RobotsInfo robots, int maxBytes, bool file, CancellationToken cancellationToken)
    {
        var wait = file ? _options.DownloadTimeout : _options.Timeout;
        var turn = await _providers.EnterAsync(url, cancellationToken);
        var sent = Stopwatch.GetTimestamp();
        var answered = false;
        try
        {
            if (_providers.IsRefusing(url)) // it gave up while this request was waiting
            {
                return (new WebPage(false, url, 429, null, "HTTP 429 (the provider keeps asking to slow down: left for the next run)", robots.Server, robots), false, null);
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(wait);
            using var request = make();
            request.Headers.TryAddWithoutValidation("User-Agent", _options.UserAgent);
            if (request.Headers.Accept.Count == 0)
            {
                request.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml;q=0.9,*/*;q=0.5");
            }

            request.Headers.TryAddWithoutValidation("Accept-Language", "it-IT,it;q=0.9");
            if (_options.Origin is { } origin)
            {
                request.Headers.TryAddWithoutValidation("Origin", origin);
            }

            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            _providers.Answered(url);
            answered = true;
            var final = response.RequestMessage?.RequestUri ?? url;
            var status = (int)response.StatusCode;
            var server = ServerHeader(response);
            if (!HtmlLinks.SameSite(final.Host, url.Host) && Closed(final, await RobotsAsync(final, cancellationToken)) is { } closed)
            {
                return Final(closed); // sent to another site, which has rules of its own: nothing of the answer is read
            }

            if (status is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is { } location
                && Uri.TryCreate(final, location, out var target) && target.Scheme is "http" or "https")
            {
                return Final(new WebPage(false, final, status, null, $"HTTP {status} to {target.GetLeftPart(UriPartial.Path)} (not followed)", server, robots) { RedirectTo = target });
            }

            if (!response.IsSuccessStatusCode)
            {
                var slowDown = Providers.AsksToSlowDown(response, out var retryAfter);
                return (new WebPage(false, final, status, null, $"HTTP {status}", server, robots), slowDown, retryAfter);
            }

            if (file)
            {
                return Final(await ReadFileAsync(response, maxBytes, timeout.Token) is { } bytes
                    ? HtmlLinks.IsBotChallenge(StartOfPage(bytes))
                        ? new WebPage(false, final, status, null, "anti-bot challenge page instead of content (retry later)", server, robots)
                        : new WebPage(true, final, status, null, null, server, robots) { Content = bytes, LastModified = response.Content.Headers.LastModified, OpenToPages = OpensToPages(response) }
                    : new WebPage(false, final, status, null, $"the file is larger than {maxBytes / 1024 / 1024} MB", server, robots));
            }

            if (HttpText.FileFormat(response.Content.Headers.ContentType?.MediaType) is { } format)
            {
                return Final(new WebPage(true, final, status, string.Empty, null, server, robots) { FileFormat = format });
            }

            var html = await ReadTextAsync(response, maxBytes, timeout.Token);
            return Final(HtmlLinks.IsBotChallenge(html)
                ? new WebPage(false, final, status, null, "anti-bot challenge page instead of content (retry later)", server, robots)
                : new WebPage(true, final, status, html, null, server, robots));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _providers.Unanswered(url);
            return Final(new WebPage(false, url, null, null, $"no answer within {wait.TotalSeconds:0} s", null, robots));
        }
        catch (HttpRequestException ex)
        {
            NoteFailure(url, ex);
            return Final(new WebPage(false, url, null, null, Describe(ex), null, robots));
        }
        catch (Exception ex) when (HttpText.IsUnreadable(ex))
        {
            return Final(new WebPage(false, url, null, null, HttpText.Unreadable(ex), null, robots));
        }
        finally
        {
            if (answered)
            {
                _providers.Took(url, Stopwatch.GetElapsedTime(sent));
            }

            turn.LeaveAfter(robots.Rules.DelayAtLeast(_options.DelayPerHost));
        }

        static (WebPage, bool, TimeSpan?) Final(WebPage page) => (page, false, null);
    }

    /// <summary>A name that does not exist says nothing about any server.</summary>
    private void NoteFailure(Uri url, HttpRequestException ex)
    {
        if (ex.HttpRequestError != HttpRequestError.NameResolutionError)
        {
            _providers.Unanswered(url);
        }
    }

    public static string Describe(HttpRequestException ex)
    {
        var inner = ex.InnerException?.Message ?? ex.Message;
        return ex.HttpRequestError switch
        {
            HttpRequestError.NameResolutionError => "the address does not exist (DNS)",
            HttpRequestError.ConnectionError => $"connection refused or reset ({inner})",
            HttpRequestError.SecureConnectionError => $"TLS/certificate error ({inner})",
            _ => inner,
        };
    }

    private bool OpensToPages(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Access-Control-Allow-Origin", out var allowed) && allowed.Any(a => a.Trim() == "*" || a.Trim() == _options.Origin);

    private static string? ServerHeader(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Server", out var values) ? string.Join(' ', values) : null;

    /// <summary>The start of what was downloaded, when it is a web page in place of the file; otherwise nothing.</summary>
    private static string StartOfPage(byte[] bytes)
    {
        var start = Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 256 * 1024));
        return start.TrimStart('\uFEFF', ' ', '\r', '\n', '\t').StartsWith('<') ? start : string.Empty;
    }

    /// <summary>Null when it is larger than the limit.</summary>
    private static async Task<byte[]?> ReadFileAsync(HttpResponseMessage response, int maxBytes, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength > maxBytes)
        {
            return null;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var file = new MemoryStream((int)(response.Content.Headers.ContentLength ?? 0));
        var buffer = new byte[1 << 16];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (file.Length + read > maxBytes)
            {
                return null;
            }

            file.Write(buffer, 0, read);
        }

        return file.Length == file.Capacity ? file.GetBuffer() : file.ToArray();
    }

    private async Task<string> ReadTextAsync(HttpResponseMessage response, int maxBytes, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[maxBytes];
        var total = 0;
        int read;
        while (total < buffer.Length && (read = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken)) > 0)
        {
            total += read;
        }

        return HttpText.EncodingOf(response.Content.Headers.ContentType?.CharSet).GetString(buffer, 0, total);
    }

    private async Task<RobotsInfo> FetchRobotsAsync(Uri url, CancellationToken cancellationToken)
    {
        var first = await FetchRobotsOnceAsync(url, TimeSpan.FromSeconds(10), cancellationToken);
        if (first.Problem is null)
        {
            return first;
        }

        await Task.Delay(_options.DelayPerHost, cancellationToken);
        return await FetchRobotsOnceAsync(url, _options.Timeout, cancellationToken);
    }

    private async Task<RobotsInfo> FetchRobotsOnceAsync(Uri url, TimeSpan wait, CancellationToken cancellationToken)
    {
        var allowAll = new RobotsInfo(RobotsTxt.AllowAll, null, null);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(wait);
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(url, "/robots.txt"));
            request.Headers.TryAddWithoutValidation("User-Agent", _options.UserAgent);
            using var response = await _client.SendAsync(request, timeout.Token);
            _providers.Answered(url);
            var server = ServerHeader(response);
            var mediaType = response.Content.Headers.ContentType?.MediaType;
            if (!response.IsSuccessStatusCode
                || (mediaType is not null && !mediaType.StartsWith("text/plain", StringComparison.OrdinalIgnoreCase)))
            {
                return allowAll with { Server = server }; // missing, or an HTML error page served as robots.txt
            }

            var text = await HttpText.ReadAsync(response.Content, timeout.Token);
            return new RobotsInfo(RobotsTxt.Parse(text, CheckOptions.ProductToken), text, server);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _providers.Unanswered(url);
            return allowAll with { Problem = $"no answer within {wait.TotalSeconds:0} s" };
        }
        catch (HttpRequestException ex)
        {
            NoteFailure(url, ex);
            return allowAll with { Problem = Describe(ex) };
        }
        catch (Exception ex) when (HttpText.IsUnreadable(ex))
        {
            return allowAll with { Problem = HttpText.Unreadable(ex) };
        }
    }
}
