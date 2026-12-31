using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using ItalianOpenData.Discovery;
using ItalianOpenData.Loading;
using ItalianOpenData.Util;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Checks;

public sealed record CheckOptions
{
    public const string ProductToken = "ItalianOpenDataBot";

    public TimeSpan DelayPerHost { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Hosts visited at once, all providers together: how many of one provider is decided by <see cref="Providers"/>.
    /// Enough that the first providers in line do not hold every place.</summary>
    public int MaxParallelHosts { get; init; } = 32;

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

    public long MaxBytes { get; init; } = 100L * 1024 * 1024;

    public IReadOnlyList<TimeSpan> RetryDelays { get; init; } = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15)];

    public bool RespectRobots { get; init; } = true;

    /// <summary>Check only this municipality (ISTAT code); the state of other URLs is kept as is.</summary>
    public string? OnlyIstatCode { get; init; }

    /// <summary>Rotation: links checked more recently than this wait for a later run (null: check them all).</summary>
    public TimeSpan? MaxAge { get; init; }

    /// <summary>The longest wait of a link that stays the same (<see cref="Checker.Interval"/>); null: like the others.</summary>
    public TimeSpan? MaxAgeStable { get; init; }

    /// <summary>Time budget: no link is started after this moment; the rest wait for the next run.</summary>
    public DateTimeOffset? Deadline { get; init; }

    /// <summary>How long to go on once only slow providers are left (<see cref="Web.SlowTail{T}"/>); null: until the end.</summary>
    public TimeSpan? SlowPatience { get; init; }

    /// <summary>Only the links of these sites; null: all.</summary>
    public Func<Uri, bool>? Where { get; init; }

    /// <summary>Asked before each link: true, and no other starts.</summary>
    public Func<bool>? Stop { get; init; }

    /// <summary>Sites of one provider at once, if fewer than <see cref="Web.ProviderOptions.PerProvider"/>.</summary>
    public int? PerProvider { get; init; }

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
    string? Detail)
{
    /// <summary>Size and SHA-256 of the content: what is kept of a file once it was inspected.</summary>
    public (long Bytes, string Sha256)? Fingerprint { get; init; }

    /// <summary>
    /// The same result without the content. A run opens tens of thousands of files: keeping them until its end
    /// fills the memory of the machine.
    /// </summary>
    public FetchResult WithoutContent() => Content is null
        ? this
        : this with { Content = null, Fingerprint = (Content.LongLength, Convert.ToHexStringLower(SHA256.HashData(Content))) };

    /// <summary>The server asked to slow down (HTTP 429, or 503 with a time to come back).</summary>
    public bool SlowDown { get; init; }

    public TimeSpan? RetryAfter { get; init; }
}

/// <summary>A link that was checked, and what was found.</summary>
public sealed record CheckedLink(string Url, FetchResult Fetch, Inspection? Inspection);

public sealed class CheckResult
{
    public required DateTimeOffset StartedAt { get; init; }

    public required IReadOnlyList<CheckTarget> Targets { get; init; }

    public required StateFile State { get; init; }

    public int UrlsChecked { get; init; }

    /// <summary>Links due in this run (all of them without rotation): more than <see cref="UrlsChecked"/> when the budget ran out.</summary>
    public int UrlsDue { get; init; }

    /// <summary>Of the links due and not checked, those of providers that kept asking to slow down, or did not answer.</summary>
    public int UrlsRefused { get; init; }

    public int UrlsChanged { get; init; }

    public IReadOnlyDictionary<Outcome, int> OutcomeCounts { get; init; } = new Dictionary<Outcome, int>();
}

/// <summary>
/// Checks every URL referenced by the dataset records. Hosts are visited in parallel (a few at a time),
/// but each host sees one request at a time with a pause in between, each provider a few (<see cref="Providers"/>), and
/// robots.txt is respected. A provider that keeps asking to slow down, or does not answer, is left for the next run.
/// Files are only held in memory to compute their hash and inspect their content: nothing is saved.
/// </summary>
public sealed class Checker
{
    private readonly HttpClient _client;
    private readonly CheckOptions _options;
    private readonly Func<DateTimeOffset> _clock;
    private readonly TextWriter _log;
    private readonly Providers _providers;

    public Checker(HttpMessageHandler handler, CheckOptions options, Func<DateTimeOffset> clock, TextWriter log, Providers? providers = null)
    {
        _providers = providers ?? new Providers();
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

    /// <summary>
    /// How long a link waits for its next check, from what its checks have seen so far. A file that opens and has never
    /// changed waits the longest: once published it stays as it is. A web page, or a file that did change, waits as long
    /// as it has stayed the same, never less than the normal interval. What does not open keeps the normal interval
    /// (and the shorter waits of a failure), so that a repair is noticed soon.
    /// </summary>
    internal static TimeSpan Interval(UrlState? last, TimeSpan maxAge, TimeSpan? stable)
    {
        if (last is null || stable is not { } longest || longest <= maxAge || last.Attempt().Reason != Reason.Ok)
        {
            return maxAge;
        }

        var changed = last.LastChangedAt is { } at && at > last.FirstSeenAt;
        if (last.DetectedFormat != "HTML" && !changed)
        {
            return longest;
        }

        var same = last.LastCheckedAt - (changed ? last.LastChangedAt!.Value : last.FirstSeenAt);
        return same < maxAge ? maxAge : same < longest ? same : longest;
    }

    /// <summary>With so many sites left the check is about to end: what they still have comes first the next time.</summary>
    private const int FewHosts = 8;

    /// <summary>The links to check now, those checked longest ago first, within each host too.</summary>
    public IReadOnlyList<string> Due(Repository repository, StateFile previous) =>
        Due(CollectTargets(repository, _options.OnlyIstatCode).Select(t => t.Url).ToHashSet(StringComparer.Ordinal), previous, _clock());

    private IReadOnlyList<string> Due(IReadOnlyCollection<string> links, StateFile previous, DateTimeOffset now)
    {
        var mine = _options.Where is { } where ? links.Where(url => where(new Uri(url))).ToList() : links;
        return _options.MaxAge is { } maxAge
            ? Rotation.Select(
                mine,
                url => previous.Urls.GetValueOrDefault(url)?.Attempt(),
                url => url,
                url => Interval(previous.Urls.GetValueOrDefault(url), maxAge, _options.MaxAgeStable),
                now)
            : mine.Order(StringComparer.Ordinal).ToList();
    }

    /// <param name="read">Told each link as soon as it is checked, from any thread.</param>
    public async Task<CheckResult> RunAsync(Repository repository, StateFile previous, CancellationToken cancellationToken, Action<CheckedLink>? read = null)
    {
        var startedAt = _clock();
        var targets = CollectTargets(repository, _options.OnlyIstatCode);
        var declared = targets
            .GroupBy(t => t.Url, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(t => t.DeclaredFormat).FirstOrDefault(f => f is not null), StringComparer.Ordinal);

        var selected = Due(declared.Keys, previous, startedAt);
        var byHost = selected
            .GroupBy(url => new Uri(url).GetLeftPart(UriPartial.Authority), StringComparer.OrdinalIgnoreCase)
            .ToList();

        var tail = _options.SlowPatience is { } patience
            ? new SlowTail<IGrouping<string, string>>(host => _providers.IsSlow(new Uri(host.Key)), patience, _clock) { Few = FewHosts }
            : null;
        var checkedHosts = await LaneQueue.RunAsync(
            byHost,
            LanesAsync,
            Math.Max(1, _options.MaxParallelHosts),
            host => CheckHostAsync(host.Key, host.ToList(), declared, previous, () => tail?.IsOver == true, read ?? (_ => { }), cancellationToken),
            skip: host => _providers.IsLeftAlone(new Uri(host.Key)),
            Stop(),
            tail).ConfigureAwait(false);
        var results = checkedHosts.SelectMany(r => r).ToDictionary(r => r.Url, StringComparer.Ordinal);

        var state = BuildState(previous, results.Values, _options.OnlyIstatCode is null ? declared.Keys.ToHashSet(StringComparer.Ordinal) : null, startedAt, out var changed);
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
            UrlsRefused = selected.Count(url => !results.ContainsKey(url) && _providers.IsLeftAlone(new Uri(url))),
            UrlsChanged = changed,
            OutcomeCounts = counts,
        };

        async Task<IReadOnlyList<Lane>> LanesAsync(IGrouping<string, string> host)
        {
            var lanes = await _providers.LanesAsync(new Uri(host.Key)).ConfigureAwait(false);
            return _options.PerProvider is { } few ? lanes.Select(l => l with { Capacity = Math.Min(l.Capacity, few) }).ToList() : lanes;
        }
    }

    /// <summary>Adds to what is known the links checked in the background, when the update takes them.</summary>
    public static StateFile Keep(StateFile known, IReadOnlyCollection<CheckedLink> read, DateTimeOffset checkedAt) => BuildState(known, read, null, checkedAt, out _);

    private Func<bool> Stop()
    {
        var late = Rotation.Stop(_options.Deadline, _clock);
        return () => late() || _options.Stop?.Invoke() == true;
    }

    private async Task<List<CheckedLink>> CheckHostAsync(
        string authority,
        List<string> urls,
        IReadOnlyDictionary<string, string?> declared,
        StateFile previous,
        Func<bool> onlySlowLeft,
        Action<CheckedLink> read,
        CancellationToken cancellationToken)
    {
        var results = new List<CheckedLink>();
        var robots = RobotsTxt.AllowAll;

        if (_options.RespectRobots)
        {
            var answer = await FetchRobotsAsync(authority, cancellationToken).ConfigureAwait(false)
                ?? await FetchRobotsAsync(authority, cancellationToken).ConfigureAwait(false);
            if (answer is null)
            {
                // The site may forbid what we cannot know it forbids: nothing is asked for, and the links are tried again later.
                urls.ForEach(url => Add(url, new FetchResult(Outcome.NetworkError, null, null, null, null, null, null, "the site does not answer (nor does it say what programs may open)"), null));
                return results;
            }

            robots = answer;
        }

        var stop = Stop();
        foreach (var url in urls)
        {
            var uri = new Uri(url);
            if (stop() || onlySlowLeft() || _providers.IsLeftAlone(uri))
            {
                break; // the time budget is spent, or the provider wants to be left in peace: the rest waits for the next run
            }

            if (!robots.IsAllowed(uri))
            {
                _log.WriteLine($"  robots.txt disallows {url}");
                Add(url, new FetchResult(Outcome.BlockedByRobots, null, null, null, null, null, null, "disallowed by robots.txt"), null);
                continue;
            }

            previous.Urls.TryGetValue(url, out var prior);
            FetchResult fetch;
            Inspection? inspection = null;
            try
            {
                fetch = await FetchWithRetriesAsync(uri, prior, robots, cancellationToken).ConfigureAwait(false);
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
            Add(url, fetch.WithoutContent(), inspection);
        }

        return results;

        void Add(string url, FetchResult fetch, Inspection? inspection)
        {
            var link = new CheckedLink(url, fetch, inspection);
            results.Add(link);
            read(link);
        }
    }

    /// <summary>What the site allows; null when the connection failed.</summary>
    private async Task<RobotsTxt?> FetchRobotsAsync(string authority, CancellationToken cancellationToken)
    {
        var turn = await _providers.EnterAsync(new Uri(authority), cancellationToken).ConfigureAwait(false);
        RobotsTxt? robots = null;
        try
        {
            return robots = await ReadRobotsAsync(authority, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            turn.LeaveAfter((robots ?? RobotsTxt.AllowAll).DelayAtLeast(_options.DelayPerHost));
        }
    }

    private async Task<RobotsTxt?> ReadRobotsAsync(string authority, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, authority + "/robots.txt");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(_options.Timeout);
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            _providers.Answered(request.RequestUri!);
            if (!response.IsSuccessStatusCode)
            {
                return RobotsTxt.AllowAll;
            }

            var text = await Web.HttpText.ReadAsync(response.Content, timeout.Token).ConfigureAwait(false);
            return RobotsTxt.Parse(text, CheckOptions.ProductToken);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException || Web.HttpText.IsUnreadable(ex)) && !cancellationToken.IsCancellationRequested)
        {
            _providers.Unanswered(new Uri(authority));
            return null;
        }
    }

    /// <summary>
    /// One request, in its turn: something else may be reading the same site, or another of the same provider, and the wait
    /// that the site asks for goes between any two requests, whoever makes them.
    /// </summary>
    private async Task<FetchResult> FetchInTurnAsync(Uri uri, UrlState? prior, RobotsTxt robots, CancellationToken cancellationToken)
    {
        var turn = await _providers.EnterAsync(uri, cancellationToken).ConfigureAwait(false);
        try
        {
            return await FetchAsync(uri, prior, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            turn.LeaveAfter(robots.DelayAtLeast(_options.DelayPerHost));
        }
    }

    private async Task<FetchResult> FetchWithRetriesAsync(Uri uri, UrlState? prior, RobotsTxt robots, CancellationToken cancellationToken)
    {
        var result = await FetchInTurnAsync(uri, prior, robots, cancellationToken).ConfigureAwait(false);
        for (var attempt = 0; result.SlowDown && _providers.SlowDown(uri, attempt, result.RetryAfter); attempt++)
        {
            result = await FetchInTurnAsync(uri, prior, robots, cancellationToken).ConfigureAwait(false);
        }

        foreach (var delay in result.SlowDown ? [] : _options.RetryDelays)
        {
            if (result.Outcome is not (Outcome.Timeout or Outcome.ServerError or Outcome.NetworkError))
            {
                break;
            }

            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            result = await FetchInTurnAsync(uri, prior, robots, cancellationToken).ConfigureAwait(false);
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
        var sent = Stopwatch.GetTimestamp();
        var answered = false;
        try
        {
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            _providers.Answered(uri);
            answered = true;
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
                var slowDown = Providers.AsksToSlowDown(response, out var retryAfter);
                return new FetchResult(Outcome.ServerError, status, null, contentType, null, null, finalUrl, response.ReasonPhrase) { SlowDown = slowDown, RetryAfter = retryAfter };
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
            _providers.Unanswered(uri);
            return new FetchResult(Outcome.Timeout, null, null, null, null, null, null, $"no answer within {_options.Timeout.TotalSeconds:0} s");
        }
        catch (HttpRequestException ex)
        {
            _providers.Unanswered(uri);
            var detail = ex.InnerException?.Message ?? ex.Message;
            return new FetchResult(Outcome.NetworkError, (int?)ex.StatusCode, null, null, null, null, null, detail);
        }
        catch (Exception ex) when (Web.HttpText.IsUnreadable(ex))
        {
            return new FetchResult(Outcome.NetworkError, null, null, null, null, null, null, Web.HttpText.Unreadable(ex));
        }
        finally
        {
            if (answered)
            {
                _providers.Took(uri, Stopwatch.GetElapsedTime(sent));
            }
        }
    }

    /// <param name="referenced">The links of the records: the others are forgotten; null: none is.</param>
    private static StateFile BuildState(
        StateFile previous,
        IReadOnlyCollection<CheckedLink> results,
        HashSet<string>? referenced,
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
            if (referenced?.Contains(url) != false)
            {
                state.Urls[url] = entry;
            }
        }

        foreach (var (url, fetch, inspection) in results)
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
                FinalUrl = fetch.FinalUrl == url || (fetch.FinalUrl is { } final && PersonalPapers.IsAddress(final)) ? null : fetch.FinalUrl,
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
            else if (fetch.Fingerprint is { } fingerprint)
            {
                entry.DetectedFormat = inspection?.DetectedFormat;
                entry.Bytes = fingerprint.Bytes;
                entry.Sha256 = fingerprint.Sha256;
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
