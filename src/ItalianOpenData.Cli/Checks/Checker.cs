using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using ItalianOpenData.Loading;
using ItalianOpenData.Util;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Checks;

public sealed class CheckOptions
{
    public const string ProductToken = "ItalianOpenDataBot";

    public TimeSpan DelayPerHost { get; init; } = TimeSpan.FromSeconds(2);

    public int MaxParallelHosts { get; init; } = 3;

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

    public long MaxBytes { get; init; } = 100L * 1024 * 1024;

    public IReadOnlyList<TimeSpan> RetryDelays { get; init; } = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15)];

    public bool RespectRobots { get; init; } = true;

    /// <summary>Check only this municipality (ISTAT code); the state of other URLs is kept as is.</summary>
    public string? OnlyIstatCode { get; init; }

    /// <summary>Rotation: links checked more recently than this wait for a later run (null: check them all).</summary>
    public TimeSpan? MaxAge { get; init; }

    /// <summary>Time budget: no link is started after this moment; the rest wait for the next run.</summary>
    public DateTimeOffset? Deadline { get; init; }

    public string UserAgent { get; init; } = $"{ProductToken}/0.1";
}

/// <summary>One place where a URL is referenced: a distribution of an edition, or another source.</summary>
public sealed record CheckTarget(string IstatCode, string ExpectedId, string Period, string Url, string? DeclaredFormat);

public sealed record FetchResult(
    Outcome Outcome,
    int? HttpStatus,
    byte[]? Content,
    string? ContentType,
    string? ETag,
    DateTimeOffset? LastModified,
    string? FinalUrl,
    string? Detail);

public sealed class CheckResult
{
    public required DateTimeOffset StartedAt { get; init; }

    public required IReadOnlyList<CheckTarget> Targets { get; init; }

    public required StateFile State { get; init; }

    public int UrlsChecked { get; init; }

    /// <summary>Links due in this run (all of them without rotation): more than <see cref="UrlsChecked"/> when the budget ran out.</summary>
    public int UrlsDue { get; init; }

    public int UrlsChanged { get; init; }

    public IReadOnlyDictionary<Outcome, int> OutcomeCounts { get; init; } = new Dictionary<Outcome, int>();
}

/// <summary>
/// Checks every URL referenced by the dataset records. Hosts are visited in parallel (a few at a time),
/// but each host sees one request at a time with a pause in between, and its robots.txt is respected.
/// Files are only held in memory to compute their hash and inspect their content: nothing is saved.
/// </summary>
public sealed class Checker
{
    private readonly HttpClient _client;
    private readonly CheckOptions _options;
    private readonly Func<DateTimeOffset> _clock;
    private readonly TextWriter _log;

    public Checker(HttpMessageHandler handler, CheckOptions options, Func<DateTimeOffset> clock, TextWriter log)
    {
        _options = options;
        _clock = clock;
        _log = log;
        _client = new HttpClient(handler, disposeHandler: false) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd(options.UserAgent);
        _client.DefaultRequestHeaders.Accept.ParseAdd("*/*");
    }

    public static IReadOnlyList<CheckTarget> CollectTargets(Repository repository, string? onlyIstatCode)
    {
        var targets = new List<CheckTarget>();
        foreach (var municipality in repository.Municipalities)
        {
            var istat = municipality.Info.IstatCode;
            if (onlyIstatCode is not null && istat != onlyIstatCode)
            {
                continue;
            }

            foreach (var record in municipality.Datasets.Values.OrderBy(r => r.Expected, StringComparer.Ordinal))
            {
                foreach (var edition in record.Editions)
                {
                    foreach (var distribution in edition.Distributions)
                    {
                        targets.Add(new CheckTarget(istat, record.Expected, edition.Period.ToString(), distribution.Url, distribution.DeclaredFormat));
                    }
                }

                foreach (var source in record.OtherSources)
                {
                    targets.Add(new CheckTarget(istat, record.Expected, "other_source", source.Url, source.DeclaredFormat));
                }
            }
        }

        return targets;
    }

    public async Task<CheckResult> RunAsync(Repository repository, StateFile previous, CancellationToken cancellationToken)
    {
        var startedAt = _clock();
        var targets = CollectTargets(repository, _options.OnlyIstatCode);
        var declared = targets
            .GroupBy(t => t.Url, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(t => t.DeclaredFormat).FirstOrDefault(f => f is not null), StringComparer.Ordinal);

        // Rotation: the links checked longest ago first, within each host too.
        var selected = _options.MaxAge is { } maxAge
            ? Rotation.Select(declared.Keys, url => previous.Urls.GetValueOrDefault(url)?.Attempt(), url => url, maxAge, startedAt)
            : declared.Keys.Order(StringComparer.Ordinal).ToList();
        var byHost = selected
            .GroupBy(url => new Uri(url).GetLeftPart(UriPartial.Authority), StringComparer.OrdinalIgnoreCase)
            .ToList();

        var results = new Dictionary<string, (FetchResult Fetch, Inspection? Inspection)>(StringComparer.Ordinal);
        var gate = new SemaphoreSlim(Math.Max(1, _options.MaxParallelHosts));
        var tasks = byHost.Select(async host =>
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var hostResults = await CheckHostAsync(host.Key, host.ToList(), declared, previous, cancellationToken).ConfigureAwait(false);
                lock (results)
                {
                    foreach (var (url, result) in hostResults)
                    {
                        results[url] = result;
                    }
                }
            }
            finally
            {
                gate.Release();
            }
        });
        await Task.WhenAll(tasks).ConfigureAwait(false);

        var state = BuildState(previous, results, declared.Keys.ToHashSet(StringComparer.Ordinal), startedAt, out var changed);
        var counts = results.Values
            .GroupBy(r => r.Fetch.Outcome)
            .ToDictionary(g => g.Key, g => g.Count());

        return new CheckResult
        {
            StartedAt = startedAt,
            Targets = targets,
            State = state,
            UrlsChecked = results.Count,
            UrlsDue = selected.Count,
            UrlsChanged = changed,
            OutcomeCounts = counts,
        };
    }

    private async Task<List<(string Url, (FetchResult, Inspection?) Result)>> CheckHostAsync(
        string authority,
        List<string> urls,
        IReadOnlyDictionary<string, string?> declared,
        StateFile previous,
        CancellationToken cancellationToken)
    {
        var results = new List<(string, (FetchResult, Inspection?))>();
        var robots = RobotsTxt.AllowAll;
        var first = true;

        if (_options.RespectRobots)
        {
            robots = await FetchRobotsAsync(authority, cancellationToken).ConfigureAwait(false);
            first = false;
        }

        var stop = Rotation.Stop(_options.Deadline, _clock);
        foreach (var url in urls)
        {
            if (stop())
            {
                break; // the time budget is spent: the rest of this host waits for the next run
            }

            var uri = new Uri(url);
            if (!robots.IsAllowed(uri))
            {
                _log.WriteLine($"  robots.txt disallows {url}");
                results.Add((url, (new FetchResult(Outcome.BlockedByRobots, null, null, null, null, null, null, "disallowed by robots.txt"), null)));
                continue;
            }

            if (!first)
            {
                await Task.Delay(robots.DelayAtLeast(_options.DelayPerHost), cancellationToken).ConfigureAwait(false);
            }

            first = false;
            previous.Urls.TryGetValue(url, out var prior);
            FetchResult fetch;
            Inspection? inspection = null;
            try
            {
                fetch = await FetchWithRetriesAsync(uri, prior, cancellationToken).ConfigureAwait(false);
                if (fetch.Outcome == Outcome.Ok && fetch.Content is not null)
                {
                    inspection = ContentInspector.Inspect(fetch.Content, declared[url], fetch.ContentType);
                    if (inspection.IsCorrupted)
                    {
                        fetch = fetch with { Outcome = Outcome.Corrupted, Detail = inspection.Problem };
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // One link that fails in a way nobody foresaw is that link's failure: the run goes on.
                fetch = new FetchResult(Outcome.NetworkError, null, null, null, null, null, null, $"error of the check itself: {ex.GetType().Name}: {ex.Message}");
                inspection = null;
            }

            _log.WriteLine($"  {EnumText.ToSnake(fetch.Outcome),-17} {fetch.HttpStatus?.ToString() ?? "-",3} {inspection?.DetectedFormat ?? "",-9} {url}");
            results.Add((url, (fetch, inspection)));
        }

        return results;
    }

    private async Task<RobotsTxt> FetchRobotsAsync(string authority, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, authority + "/robots.txt");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(_options.Timeout);
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return RobotsTxt.AllowAll;
            }

            var text = await Web.HttpText.ReadAsync(response.Content, timeout.Token).ConfigureAwait(false);
            return RobotsTxt.Parse(text, CheckOptions.ProductToken);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException || Web.HttpText.IsUnreadable(ex)) && !cancellationToken.IsCancellationRequested)
        {
            // An unreachable or unreadable robots.txt does not block the check: the URLs themselves will report the failure.
            return RobotsTxt.AllowAll;
        }
    }

    private async Task<FetchResult> FetchWithRetriesAsync(Uri uri, UrlState? prior, CancellationToken cancellationToken)
    {
        var result = await FetchAsync(uri, prior, cancellationToken).ConfigureAwait(false);
        foreach (var delay in _options.RetryDelays)
        {
            if (result.Outcome is not (Outcome.Timeout or Outcome.ServerError or Outcome.NetworkError))
            {
                break;
            }

            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            result = await FetchAsync(uri, prior, cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    internal async Task<FetchResult> FetchAsync(Uri uri, UrlState? prior, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);

        // Conditional request: only when the last check succeeded, so a 304 means "same good content".
        if (prior is { Sha256: not null } && Enum.TryParse<Outcome>(ToPascal(prior.Outcome), out var priorOutcome) && priorOutcome.IsWorking())
        {
            if (prior.ETag is not null && EntityTagHeaderValue.TryParse(prior.ETag, out var etag))
            {
                request.Headers.IfNoneMatch.Add(etag);
            }

            if (prior.LastModified is not null)
            {
                request.Headers.IfModifiedSince = prior.LastModified;
            }
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.Timeout);
        try
        {
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            var status = (int)response.StatusCode;
            var finalUrl = response.RequestMessage?.RequestUri?.ToString();
            var etagHeader = response.Headers.ETag?.ToString();
            var lastModified = response.Content.Headers.LastModified;
            var contentType = response.Content.Headers.ContentType?.MediaType;

            if (response.StatusCode == HttpStatusCode.NotModified)
            {
                return new FetchResult(Outcome.NotModified, status, null, contentType, etagHeader ?? prior?.ETag, lastModified ?? prior?.LastModified, finalUrl, null);
            }

            if (status is 429 or >= 500)
            {
                return new FetchResult(Outcome.ServerError, status, null, contentType, null, null, finalUrl, response.ReasonPhrase);
            }

            if (status >= 400)
            {
                return new FetchResult(Outcome.BrokenLink, status, null, contentType, null, null, finalUrl, response.ReasonPhrase);
            }

            if (status >= 300)
            {
                return new FetchResult(Outcome.BrokenLink, status, null, contentType, null, null, finalUrl, "too many redirects or unsupported redirect");
            }

            var declaredLength = response.Content.Headers.ContentLength;
            if (declaredLength > _options.MaxBytes)
            {
                return new FetchResult(Outcome.TooLarge, status, null, contentType, etagHeader, lastModified, finalUrl, $"{declaredLength} bytes");
            }

            await using var body = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await body.ReadAsync(chunk, timeout.Token).ConfigureAwait(false)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > _options.MaxBytes)
                {
                    return new FetchResult(Outcome.TooLarge, status, null, contentType, etagHeader, lastModified, finalUrl, $"more than {_options.MaxBytes} bytes");
                }
            }

            return new FetchResult(Outcome.Ok, status, buffer.ToArray(), contentType, etagHeader, lastModified, finalUrl, null);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new FetchResult(Outcome.Timeout, null, null, null, null, null, null, $"no answer within {_options.Timeout.TotalSeconds:0} s");
        }
        catch (HttpRequestException ex)
        {
            var detail = ex.InnerException?.Message ?? ex.Message;
            return new FetchResult(Outcome.NetworkError, (int?)ex.StatusCode, null, null, null, null, null, detail);
        }
        catch (Exception ex) when (Web.HttpText.IsUnreadable(ex))
        {
            return new FetchResult(Outcome.NetworkError, null, null, null, null, null, null, Web.HttpText.Unreadable(ex));
        }
    }

    private StateFile BuildState(
        StateFile previous,
        IReadOnlyDictionary<string, (FetchResult Fetch, Inspection? Inspection)> results,
        HashSet<string> referenced,
        DateTimeOffset checkedAt,
        out int changed)
    {
        changed = 0;
        // A run that checked nothing keeps the time of the last check: nothing new was learned.
        var state = new StateFile { UpdatedAt = results.Count == 0 && previous.UpdatedAt != default ? previous.UpdatedAt : checkedAt };

        // Links not checked in this run keep their last state: all of them when only one municipality was checked,
        // otherwise those the records still reference (the rotation reaches them in a later run).
        foreach (var (url, entry) in previous.Urls)
        {
            if (_options.OnlyIstatCode is not null || referenced.Contains(url))
            {
                state.Urls[url] = entry;
            }
        }

        foreach (var (url, (fetch, inspection)) in results)
        {
            previous.Urls.TryGetValue(url, out var prior);
            var entry = new UrlState
            {
                Url = url,
                FirstSeenAt = prior?.FirstSeenAt ?? checkedAt,
                LastCheckedAt = checkedAt,
                Outcome = EnumText.ToSnake(fetch.Outcome),
                Problem = fetch.Outcome == Outcome.Corrupted ? inspection?.Problem : null,
                HttpStatus = fetch.HttpStatus,
                FinalUrl = fetch.FinalUrl == url ? null : fetch.FinalUrl,
                ContentType = fetch.ContentType ?? prior?.ContentType,
                Detail = fetch.Detail,
            };

            if (fetch.Outcome == Outcome.NotModified && prior is not null)
            {
                entry.DetectedFormat = prior.DetectedFormat;
                entry.Bytes = prior.Bytes;
                entry.Sha256 = prior.Sha256;
                entry.ETag = fetch.ETag;
                entry.LastModified = fetch.LastModified;
                entry.LastChangedAt = prior.LastChangedAt;
            }
            else if (fetch.Content is not null)
            {
                entry.DetectedFormat = inspection?.DetectedFormat;
                entry.Bytes = fetch.Content.LongLength;
                entry.Sha256 = Convert.ToHexStringLower(SHA256.HashData(fetch.Content));
                entry.ETag = fetch.ETag;
                entry.LastModified = fetch.LastModified;
                var isChange = prior?.Sha256 is not null && prior.Sha256 != entry.Sha256;
                entry.LastChangedAt = isChange || prior?.Sha256 is null ? checkedAt : prior.LastChangedAt;
                if (isChange)
                {
                    changed++;
                }
            }
            else
            {
                // Failed: remember what the content was, so a later recovery can tell whether it changed.
                entry.Sha256 = prior?.Sha256;
                entry.DetectedFormat = prior?.DetectedFormat;
                entry.Bytes = prior?.Bytes;
                entry.LastChangedAt = prior?.LastChangedAt;
            }

            var working = fetch.Outcome.IsWorking();
            entry.FailingSince = working ? null : (prior?.FailingSince ?? checkedAt);
            var reason = fetch.Outcome.ReasonOf(fetch.HttpStatus);
            entry.Reason = Reasons.ToText(reason);
            entry.Failures = Reasons.IsFailure(reason) ? (prior?.Failures ?? 0) + 1 : 0;
            state.Urls[url] = entry;
        }

        return state;
    }

    internal static string ToPascal(string snake) =>
        string.Concat(snake.Split('_').Select(p => p.Length == 0 ? p : char.ToUpperInvariant(p[0]) + p[1..]));
}
