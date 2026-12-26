using ItalianOpenData.Util;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Transit;

/// <summary>
/// Asks every address of live data for one answer, notes whether it is alive, how fresh and how full, and throws it
/// away. It keeps no bus: who wants to know where they are asks the address, now.
/// </summary>
public sealed class RealtimeChecker(PoliteFetcher web, Func<DateTimeOffset> clock, TextWriter log)
{
    /// <summary>Rome's trips, the largest answer, are under a megabyte.</summary>
    private const int MaxBytes = 32 * 1024 * 1024;

    /// <summary>One that answers is asked at every run, which are more than an hour apart; one that does not, less and less, down to once a day.</summary>
    private static readonly (TimeSpan Alive, TimeSpan Failing) Every = (TimeSpan.FromHours(1), TimeSpan.FromDays(1));

    public static List<(TransitFeed Feed, RealtimeKind Kind, string Address)> Due(TransitCatalog catalog, TransitFile known, DateTimeOffset now)
    {
        var states = known.Realtime.ToDictionary(r => (r.FeedId, r.Kind));
        RealtimeState? State((TransitFeed Feed, RealtimeKind Kind, string Address) x) =>
            states.GetValueOrDefault((x.Feed.Id, EnumText.ToSnake(x.Kind))) is { } s && s.Address == x.Address ? s : null;
        return Rotation.Select(
            All(catalog),
            x => State(x) is { } s ? new Attempt(s.AttemptedAt, Reasons.Parse(s.Reason), s.Failures) : null,
            x => x.Address,
            x => State(x) is { Problem: not null } ? Every.Failing : Every.Alive,
            now);
    }

    public static IEnumerable<(TransitFeed Feed, RealtimeKind Kind, string Address)> All(TransitCatalog catalog) =>
        catalog.Feeds.SelectMany(f => (f.Realtime?.Addresses ?? new Dictionary<RealtimeKind, string>()).Select(a => (f, a.Key, a.Value)));

    /// <summary>The new answers in place of the old ones, with what the catalog says today; what left it leaves the index too.</summary>
    public static List<RealtimeState> Merge(TransitCatalog catalog, TransitFile known, IEnumerable<RealtimeState> asked)
    {
        var states = known.Realtime.ToDictionary(r => (r.FeedId, r.Kind));
        foreach (var state in asked)
        {
            states[(state.FeedId, state.Kind)] = state;
        }

        var listed = catalog.Feeds.Where(f => known.Feeds.Any(k => k.Id == f.Id)).ToDictionary(f => f.Id, StringComparer.Ordinal); // never without its timetable
        return states.Values
            .Where(s => listed.GetValueOrDefault(s.FeedId)?.Realtime is { } live && live.Addresses.Any(a => EnumText.ToSnake(a.Key) == s.Kind))
            .Select(s => s with { License = listed[s.FeedId].Realtime!.License, LandingPage = listed[s.FeedId].Realtime!.LandingPage })
            .OrderBy(s => s.FeedId, StringComparer.Ordinal).ThenBy(s => s.Kind, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Whether the new answers are worth a new edition of the index by themselves: one more address, one that stopped
    /// answering or started again, or a check already old. Otherwise they are saved with the rest, when there is some:
    /// a run with nothing else to say publishes nothing.
    /// </summary>
    public static bool IsNews(TransitFile known, IEnumerable<RealtimeState> asked)
    {
        var states = known.Realtime.ToDictionary(r => (r.FeedId, r.Kind));
        return asked.Any(s => states.GetValueOrDefault((s.FeedId, s.Kind)) is not { } before
            || before.Address != s.Address
            || before.Problem is null != s.Problem is null
            || s.AttemptedAt - before.AttemptedAt >= TimeSpan.FromHours(6));
    }

    /// <summary>All together: each site gets one request at a time, with its pause.</summary>
    public async Task<IReadOnlyList<RealtimeState>> RunAsync(IReadOnlyList<(TransitFeed Feed, RealtimeKind Kind, string Address)> due, TransitFile known, CancellationToken cancellationToken)
    {
        var states = known.Realtime.ToDictionary(r => (r.FeedId, r.Kind));
        var asked = await Task.WhenAll(due.Select(x => AskAsync(x.Feed.Id, EnumText.ToSnake(x.Kind), x.Address, states.GetValueOrDefault((x.Feed.Id, EnumText.ToSnake(x.Kind))), cancellationToken)));
        foreach (var s in asked)
        {
            log.WriteLine($"transit: {s.FeedId}, {s.Kind}: " + (s.Problem is null
                ? $"{s.ItemCount} in {s.Format}, {(s.DataAt is { } at ? $"{(s.AnsweredAt!.Value - at).TotalSeconds:0} s old" : "with no time")}"
                : $"{s.Reason}: {s.Problem}"));
        }

        return asked;
    }

    private async Task<RealtimeState> AskAsync(string feed, string kind, string address, RealtimeState? before, CancellationToken cancellationToken)
    {
        before = before?.Address == address ? before : null; // another address: another history
        var answer = await web.DownloadAsync(new Uri(address), MaxBytes, cancellationToken);
        var state = (before ?? new RealtimeState { FeedId = feed, Kind = kind, Address = address, AttemptedAt = default }) with { AttemptedAt = clock() };
        if (!answer.Ok)
        {
            return Failed(Reasons.OfRequest(answer.Status, answer.Problem), answer.Problem);
        }

        try
        {
            var content = RealtimeReader.Read(answer.Content, state.AttemptedAt);
            return state with
            {
                Reason = null,
                Problem = null,
                Failures = 0,
                AnsweredAt = state.AttemptedAt,
                Format = content.Format,
                DataAt = content.DataAt,
                ItemCount = content.ItemCount,
                OpenToPages = answer.OpenToPages,
            };
        }
        catch (InvalidDataException ex)
        {
            return Failed(Reason.Unreadable, ex.Message);
        }

        RealtimeState Failed(Reason reason, string? problem) => state with { Reason = Reasons.ToText(reason), Problem = problem ?? "unknown", Failures = state.Failures + 1 };
    }
}
