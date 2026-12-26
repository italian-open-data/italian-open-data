using ItalianOpenData.Util;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Transit;

/// <summary>
/// Reads the bus timetables that are due: opens each file once, gives its stops to the municipalities they are in, and
/// throws it away. What it cannot read keeps what was known, with the reason.
/// </summary>
public sealed class TransitIndexer(PoliteFetcher web, Func<DateTimeOffset> clock, TextWriter log)
{
    /// <summary>To be raised when the reader learns something: every feed is then read again at once.</summary>
    public const int ReaderVersion = 1;

    /// <summary>The largest file, Rome's with its shapes, is under a third of this.</summary>
    public const int MaxBytes = 300 * 1024 * 1024;

    private const int AtOnce = 3;

    /// <summary>The feeds to read now: as everything else in the index, plus the ones whose entry in the catalog changed.</summary>
    public static List<TransitFeed> Due(TransitCatalog catalog, TransitFile known, TimeSpan maxAge, DateTimeOffset now)
    {
        var states = known.Feeds.ToDictionary(f => f.Id, StringComparer.Ordinal);
        return Rotation.Select(
            catalog.Feeds,
            f => states.GetValueOrDefault(f.Id) is { } s && s.ReaderVersion == ReaderVersion && SameAddress(f, s.Address)
                ? new Attempt(s.AttemptedAt, Reasons.Parse(s.Reason), s.Failures)
                : null,
            f => f.Id,
            maxAge,
            now);
    }

    /// <summary>The new readings in place of the old ones; what left the catalog leaves the index too.</summary>
    public static TransitFile Merge(TransitCatalog catalog, TransitFile known, IEnumerable<TransitFeedState> read)
    {
        var states = known.Feeds.ToDictionary(f => f.Id, StringComparer.Ordinal);
        foreach (var state in read)
        {
            states[state.Id] = state;
        }

        return new TransitFile
        {
            Realtime = known.Realtime,
            Feeds = catalog.Feeds.Where(f => states.ContainsKey(f.Id)).Select(f => Described(states[f.Id], f)).OrderBy(f => f.Id, StringComparer.Ordinal).ToList(),
        };
    }

    /// <summary>Reads these feeds, a few at once; it starts none once <paramref name="stop"/> says so.</summary>
    public async Task<IReadOnlyList<TransitFeedState>> RunAsync(IReadOnlyList<TransitFeed> feeds, TransitFile known, MunicipalityMap map, Func<bool> stop, CancellationToken cancellationToken)
    {
        var states = known.Feeds.ToDictionary(f => f.Id, StringComparer.Ordinal);
        var results = new List<TransitFeedState>();
        await Parallel.ForEachAsync(feeds, new ParallelOptions { MaxDegreeOfParallelism = AtOnce, CancellationToken = cancellationToken }, async (feed, token) =>
        {
            if (stop())
            {
                return;
            }

            var state = await ReadAsync(feed, states.GetValueOrDefault(feed.Id), map, token);
            lock (results)
            {
                results.Add(state);
                log.WriteLine($"transit: {feed.Id}: " + (state.Problem is null
                    ? $"{state.StopCount} stops, {state.RouteCount} lines, {state.Municipalities.Count} municipalities, valid until {state.ValidUntil?.ToString("yyyy-MM-dd") ?? "an unknown day"}{(state.StopsElsewhere > 0 ? $"; {state.StopsElsewhere} stops in no municipality" : "")}"
                    : $"{state.Reason}: {state.Problem}"));
            }
        });
        return results;
    }

    private async Task<TransitFeedState> ReadAsync(TransitFeed feed, TransitFeedState? before, MunicipalityMap map, CancellationToken cancellationToken)
    {
        var address = feed.Address;
        if (feed.VersionPage is { } versions)
        {
            var page = await web.GetAsync(versions, cancellationToken);
            if (!page.Ok)
            {
                return Failed(Reasons.OfRequest(page.Status, page.Problem), page.Problem);
            }

            if (feed.VersionPattern!.Match(page.Html ?? string.Empty) is not { Success: true } match)
            {
                return Failed(Reason.Unreadable, "the publisher's page does not name the current edition");
            }

            address = feed.Address.Replace(TransitFeed.VersionMark, Uri.EscapeDataString(match.Groups[1].Value), StringComparison.Ordinal);
        }

        var file = await web.DownloadAsync(new Uri(address), MaxBytes, cancellationToken);
        if (!file.Ok)
        {
            var reason = Reasons.OfRequest(file.Status, file.Problem);
            return Failed(reason == Reason.Unreachable && file.Status == 200 ? Reason.Unreadable : reason, file.Problem); // too large
        }

        try
        {
            var content = GtfsReader.Read(new MemoryStream(file.Content!, writable: false));
            var (services, elsewhere) = Assign(content, map);
            return Described(
                new TransitFeedState
                {
                    Id = feed.Id,
                    Address = address,
                    Publisher = feed.Publisher,
                    PublisherType = string.Empty,
                    AttemptedAt = clock(),
                    ReaderVersion = ReaderVersion,
                    ReadAt = clock(),
                    Bytes = file.Content!.Length,
                    LastModified = file.LastModified,
                    ValidFrom = content.ValidFrom,
                    ValidUntil = content.ValidUntil,
                    StopCount = content.Stops.Count,
                    RouteCount = content.RouteCount,
                    StopsElsewhere = elsewhere,
                    Municipalities = services,
                },
                feed);
        }
        catch (InvalidDataException ex)
        {
            var sentTo = file.FinalUrl is { } final && final.Host != new Uri(address).Host ? $" (sent to {final.Host})" : string.Empty;
            return Failed(Reason.Unreadable, ex.Message + sentTo);
        }

        TransitFeedState Failed(Reason reason, string? problem) => Described(
            (before ?? new TransitFeedState { Id = feed.Id, Address = address, Publisher = feed.Publisher, PublisherType = string.Empty, AttemptedAt = default }) with
            {
                Address = address.Contains(TransitFeed.VersionMark, StringComparison.Ordinal) && before is not null ? before.Address : address,
                AttemptedAt = clock(),
                ReaderVersion = ReaderVersion,
                Reason = Reasons.ToText(reason),
                Problem = problem ?? "unknown",
                Failures = (before?.Failures ?? 0) + 1,
            },
            feed);
    }

    /// <summary>
    /// The stops and the lines of each municipality. A line is local when all its stops are in one municipality; one with a
    /// stop we cannot place is not.
    /// </summary>
    internal static (List<TransitService> Services, int Elsewhere) Assign(GtfsContent content, MunicipalityMap map)
    {
        var elsewhere = 0;
        var stops = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var places = new Dictionary<int, HashSet<string?>>(); // of each line
        foreach (var stop in content.Stops)
        {
            var place = stop.Position is { } p ? map.Find(p.Latitude, p.Longitude) : null;
            if (place is null)
            {
                elsewhere++;
            }
            else
            {
                stops[place] = stops.GetValueOrDefault(place) + 1;
            }

            foreach (var route in stop.Routes)
            {
                if (!places.TryGetValue(route, out var known))
                {
                    places[route] = known = [];
                }

                known.Add(place);
            }
        }

        var lines = places.Values.SelectMany(p => p.Where(place => place is not null).Select(place => (Place: place!, Local: p.Count == 1)))
            .GroupBy(l => l.Place, StringComparer.Ordinal).ToDictionary(g => g.Key, g => (All: g.Count(), Local: g.Count(l => l.Local)), StringComparer.Ordinal);
        return (stops.Select(s => new TransitService(s.Key, s.Value, lines[s.Key].All, lines[s.Key].Local)).ToList(), elsewhere);
    }

    /// <summary>With what the catalog says today, even when the file is not due.</summary>
    private static TransitFeedState Described(TransitFeedState state, TransitFeed feed) => state with
    {
        Publisher = feed.Publisher,
        PublisherType = EnumText.ToSnake(feed.PublisherType),
        License = feed.License,
        LandingPage = feed.LandingPage,
    };

    private static bool SameAddress(TransitFeed feed, string address)
    {
        var parts = feed.Address.Split(TransitFeed.VersionMark, 2);
        return parts.Length == 1 ? address == feed.Address : address.StartsWith(parts[0], StringComparison.Ordinal) && address.EndsWith(parts[1], StringComparison.Ordinal);
    }
}
