using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;

namespace ItalianOpenData.Web;

/// <summary>A queue of requests that share something (a site, a domain, a server), and how many may be on their way at once.</summary>
public sealed record Lane(string Key, int Capacity);

/// <summary>
/// Who really answers behind an address. Thousands of municipalities are hosted by a few vendors: hundreds of different
/// sites are one server, or one domain, and reading "many sites at once" would fall on a single provider. So a request
/// passes through three queues: its host (one at a time), its domain and its server (a few at a time each).
/// It also remembers who asked us to slow down (HTTP 429): that provider is left in peace, and, if it insists, until the
/// next run. The same for a server that has stopped answering: it is not waited for again at each of its sites.
/// One instance per run, shared by everything that reads the web in it.
/// </summary>
public sealed class Providers(ProviderOptions? options = null)
{
    private readonly ProviderOptions _options = options ?? new ProviderOptions();
    private readonly ConcurrentDictionary<string, Task<IReadOnlyList<Lane>>> _lanes = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _pausedUntil = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _resolving = new(32); // thousands of hosts at the start of a run: not all questions at once
    private readonly ConcurrentDictionary<string, bool> _refusing = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, int> _unanswered = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, (int Count, double Seconds)> _pace = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The queues of an address: always host, domain and server in this order, so that two requests never wait for each other.</summary>
    public Task<IReadOnlyList<Lane>> LanesAsync(Uri url) => _lanes.GetOrAdd(url.Host, FindLanesAsync);

    /// <summary>Waits for its turn in every queue of the address, and for the end of a pause the provider asked for.</summary>
    public async Task<Turn> EnterAsync(Uri url, CancellationToken cancellationToken)
    {
        var turn = new Turn();
        try
        {
            foreach (var lane in await LanesAsync(url))
            {
                var gate = _gates.GetOrAdd(lane.Key, _ => new SemaphoreSlim(lane.Capacity));
                await gate.WaitAsync(cancellationToken);
                turn.Add(gate);
            }

            await PauseAsync(url, cancellationToken);
            return turn;
        }
        catch
        {
            turn.Leave();
            throw;
        }
    }

    /// <summary>True when the provider kept answering "too many requests" after the pauses: nothing more is asked of it in this run.</summary>
    public bool IsRefusing(Uri url) => _refusing.ContainsKey(DomainOf(url.Host));

    /// <summary>
    /// True when the last requests to the domain, or to the server, were all without an answer (<see cref="ProviderOptions.SilentAfter"/>):
    /// one server that is down, or that cuts our connections, holds hundreds of sites, each waited for up to a minute and a half.
    /// </summary>
    public bool IsSilent(Uri url) => SharedLanes(url).Any(lane => _unanswered.GetValueOrDefault(lane) >= _options.SilentAfter);

    /// <summary>Nothing more is asked of this provider in this run: it refuses, or it does not answer.</summary>
    public bool IsLeftAlone(Uri url) => IsRefusing(url) || IsSilent(url);

    /// <summary>The site gave an answer, whatever it was: its server is there.</summary>
    public void Answered(Uri url)
    {
        foreach (var lane in SharedLanes(url))
        {
            _unanswered[lane] = 0;
        }
    }

    /// <summary>No answer from the site: the connection failed or the time ran out.</summary>
    public void Unanswered(Uri url)
    {
        foreach (var lane in SharedLanes(url))
        {
            _unanswered.AddOrUpdate(lane, 1, (_, before) => before + 1);
        }
    }

    /// <summary>How long an answer took, from the request to the last byte (<see cref="IsSlow"/>).</summary>
    public void Took(Uri url, TimeSpan time)
    {
        foreach (var lane in SharedLanes(url))
        {
            // The mean of the first answers, then one that follows the last ones: a provider can recover during an update.
            _pace.AddOrUpdate(lane, (1, time.TotalSeconds), (_, before) =>
                (before.Count + 1, before.Seconds + ((time.TotalSeconds - before.Seconds) / Math.Min(before.Count + 1, _options.SlowAfter))));
        }
    }

    /// <summary>
    /// True when the domain, or the server, takes long for each answer (<see cref="ProviderOptions.SlowAnswer"/>). It is read all
    /// the same, but an update does not go on for it alone (<see cref="SlowTail{T}"/>).
    /// </summary>
    public bool IsSlow(Uri url) =>
        SharedLanes(url).Any(lane => _pace.TryGetValue(lane, out var pace) && pace.Count >= _options.SlowAfter && pace.Seconds >= _options.SlowAnswer.TotalSeconds);

    /// <summary>The domain, and the server once the DNS said it.</summary>
    private IEnumerable<string> SharedLanes(Uri url) =>
        _lanes.TryGetValue(url.Host, out var lanes) && lanes.IsCompletedSuccessfully ? lanes.Result.Skip(1).Select(l => l.Key) : [$"domain {DomainOf(url.Host)}"];

    /// <summary>
    /// The provider answered "too many requests" for the <paramref name="attempt"/>-th time (from 0) to one request.
    /// True: everybody waits, then the request may be tried again. False: it insists, or asks for a long wait; enough for this run.
    /// </summary>
    public bool SlowDown(Uri url, int attempt, TimeSpan? retryAfter)
    {
        var domain = DomainOf(url.Host);
        if (attempt >= _options.Pauses.Count || retryAfter > _options.LongestPause)
        {
            _refusing[domain] = true;
            return false;
        }

        var pause = retryAfter is { } asked && asked > _options.Pauses[attempt] ? asked : _options.Pauses[attempt];
        var until = DateTimeOffset.UtcNow + pause;
        _pausedUntil.AddOrUpdate(domain, until, (_, previous) => previous > until ? previous : until);
        return true;
    }

    /// <summary>Waits for the end of the pause of a provider, if there is one; others may make it longer in the meantime.</summary>
    public async Task PauseAsync(Uri url, CancellationToken cancellationToken)
    {
        while (_pausedUntil.TryGetValue(DomainOf(url.Host), out var until) && until - DateTimeOffset.UtcNow is { Ticks: > 0 } left)
        {
            await Task.Delay(left, cancellationToken);
        }
    }

    /// <summary>Is this answer a request to slow down? 429 always; 503 when it says when to come back.</summary>
    public static bool AsksToSlowDown(HttpResponseMessage response, out TimeSpan? retryAfter)
    {
        retryAfter = response.Headers.RetryAfter switch
        {
            { Delta: { } delta } => delta,
            { Date: { } date } => date - DateTimeOffset.UtcNow,
            _ => null,
        };
        return response.StatusCode == HttpStatusCode.TooManyRequests
            || (response.StatusCode == HttpStatusCode.ServiceUnavailable && retryAfter is not null);
    }

    /// <summary>
    /// The domain somebody registered: "avigliana.trasparenza-valutazione-merito.it" → "trasparenza-valutazione-merito.it";
    /// "www.comune.cerignola.fg.it" → "cerignola.fg.it", because the two-letter domains of the provinces, and gov.it and
    /// edu.it, belong to nobody. Without the public suffix list it may join a few unrelated sites: only slower.
    /// </summary>
    public static string DomainOf(string host)
    {
        if (IPAddress.TryParse(host, out _))
        {
            return host;
        }

        var labels = host.TrimEnd('.').ToLowerInvariant().Split('.');
        var keep = labels.Length > 2 && (labels[^2].Length <= 2 || labels[^2] is "gov" or "edu" or "com") ? 3 : 2;
        return string.Join('.', labels.TakeLast(keep));
    }

    /// <summary>The address of the server behind a host, from the DNS; null when it does not say in a few seconds.</summary>
    public static async Task<string?> ResolveAsync(string host)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var addresses = await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, timeout.Token);

            // A name with several addresses gives them in a different order every time: always take the same one.
            return addresses.Select(a => a.ToString()).Order(StringComparer.Ordinal).FirstOrDefault();
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException or ArgumentException)
        {
            return null;
        }
    }

    private async Task<IReadOnlyList<Lane>> FindLanesAsync(string host)
    {
        var lanes = new List<Lane> { new($"host {host.ToLowerInvariant()}", 1), new($"domain {DomainOf(host)}", _options.PerProvider) };
        if (_options.Resolve is { } resolve)
        {
            await _resolving.WaitAsync();
            try
            {
                if (await resolve(host) is { } address)
                {
                    lanes.Add(new($"server {address}", _options.PerProvider));
                }
            }
            finally
            {
                _resolving.Release();
            }
        }

        return lanes;
    }

    /// <summary>The places taken in the queues by one request.</summary>
    public sealed class Turn
    {
        private readonly List<SemaphoreSlim> _gates = [];

        internal void Add(SemaphoreSlim gate) => _gates.Add(gate);

        public void Leave()
        {
            foreach (var gate in _gates)
            {
                gate.Release();
            }

            _gates.Clear();
        }

        /// <summary>Leaves after the pause that is due between two requests, without making the caller wait.</summary>
        public void LeaveAfter(TimeSpan delay) => _ = LeaveLaterAsync(delay);

        private async Task LeaveLaterAsync(TimeSpan delay)
        {
            await Task.Delay(delay);
            Leave();
        }
    }
}

public sealed class ProviderOptions
{
    /// <summary>Requests on their way at once to one domain, and to one server. Before the queues a vendor could get four.</summary>
    public int PerProvider { get; init; } = 3;

    /// <summary>How long to leave a provider in peace each time it answers "too many requests"; after the last, no more in this run.</summary>
    public IReadOnlyList<TimeSpan> Pauses { get; init; } = [TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)];

    /// <summary>A provider that asks (Retry-After) to wait longer than this is left for the next run.</summary>
    public TimeSpan LongestPause { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Requests in a row without an answer after which a provider is left for the next run. On 24 December 2026 twelve
    /// servers held 879 unreachable sites and not one that answered.
    /// </summary>
    public int SilentAfter { get; init; } = 10;

    /// <summary>
    /// The mean time of an answer from which a provider is slow. On 24 and 25 December 2026 Halley's took 22 seconds, those of
    /// all the others under 3.
    /// </summary>
    public TimeSpan SlowAnswer { get; init; } = TimeSpan.FromSeconds(8);

    /// <summary>Answers to time before saying that a provider is slow.</summary>
    public int SlowAfter { get; init; } = 10;

    /// <summary>Finds the server behind a host; null: only hosts and domains are told apart.</summary>
    public Func<string, Task<string?>>? Resolve { get; init; }
}
