namespace ItalianOpenData.Web;

/// <summary>
/// Works on many items at once without crowding any provider. An item starts when there is a free place overall and in
/// each of its queues (<see cref="Lane"/>); if one of them is full, the next item that can start goes first. So a vendor
/// with hundreds of municipalities never takes all the places, and the others do not wait for it.
/// </summary>
public static class LaneQueue
{
    /// <param name="items">In the order to take them.</param>
    /// <param name="skip">Asked before an item starts: true leaves it out (its provider wants to be left in peace).</param>
    /// <param name="stop">Asked before an item starts: once true, no other starts (the time budget is spent).</param>
    /// <param name="tail">When to stop waiting for the slow providers alone; without it they are waited for like the others.</param>
    /// <returns>The results of the items worked on; those left out are not there.</returns>
    public static async Task<List<TResult>> RunAsync<T, TResult>(
        IEnumerable<T> items, Func<T, Task<IReadOnlyList<Lane>>> lanesOf, int maxParallel, Func<T, Task<TResult>> work, Func<T, bool>? skip = null, Func<bool>? stop = null, SlowTail<T>? tail = null)
    {
        // All together: it is one DNS question each.
        var waiting = new LinkedList<(T Item, IReadOnlyList<Lane> Lanes)>(
            await Task.WhenAll(items.Select(async item => (item, await lanesOf(item)))));
        var taken = new Dictionary<string, int>(StringComparer.Ordinal);
        var running = new Dictionary<Task<TResult>, (T Item, IReadOnlyList<Lane> Lanes)>();
        var results = new List<TResult>();
        while (true)
        {
            tail?.Look(running.Values.Select(r => r.Item).Concat(waiting.Select(w => w.Item).Where(item => skip?.Invoke(item) != true)));
            for (var node = waiting.First; node is not null && running.Count < maxParallel && stop?.Invoke() != true;)
            {
                var (item, lanes) = node.Value;
                var current = node;
                node = node.Next;
                if (skip?.Invoke(item) == true)
                {
                    waiting.Remove(current);
                }
                else if (tail?.MayStart(item) != false && lanes.All(l => taken.GetValueOrDefault(l.Key) < l.Capacity))
                {
                    waiting.Remove(current);
                    foreach (var lane in lanes)
                    {
                        taken[lane.Key] = taken.GetValueOrDefault(lane.Key) + 1;
                    }

                    running.Add(Task.Run(() => work(item)), (item, lanes));
                }
            }

            if (running.Count == 0)
            {
                return results; // nothing is running, so nothing was full: what is left was stopped
            }

            if (tail is not null && await Task.WhenAny([.. running.Keys, Task.Delay(tail.LookEvery)]) is not Task<TResult>)
            {
                continue; // nothing ended: only to see whether the slow ones are now alone
            }

            var done = await Task.WhenAny(running.Keys);
            running.Remove(done, out var freed);
            foreach (var lane in freed.Lanes)
            {
                taken[lane.Key]--;
            }

            results.Add(await done);
        }
    }
}

/// <summary>
/// The end of a step, when only slow providers are left. On the night of 25 December 2026 one provider that took 20 seconds
/// for each answer made an update last almost 4 hours, with everything else done. Now, once nothing but slow providers is left,
/// the step goes on for a little while and closes: their items are still due, and come first in the next update.
/// Where <see cref="Few"/> is set the same goes for the last few items, whoever they are: once a handful of sites kept a check of links going for 28 minutes after all the others.
/// </summary>
/// <param name="isSlow">Whether an item belongs to a slow provider (<see cref="Providers.IsSlow"/>).</param>
/// <param name="patience">How long to go on once only slow items are left.</param>
/// <param name="tooLate">Once true no slow item starts, while the others still do: it would end long after the time budget.</param>
public sealed class SlowTail<T>(Func<T, bool> isSlow, TimeSpan patience, Func<DateTimeOffset> clock, Func<bool>? tooLate = null)
{
    private DateTimeOffset? _aloneSince;
    private volatile bool _over;

    /// <summary>True once the slow ones have had their time alone: an item of many requests may stop where it is.</summary>
    public bool IsOver => _over;

    /// <summary>How often to look, when no item ends in the meantime.</summary>
    public TimeSpan LookEvery { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>So many items left, or fewer, are a tail even if their providers are not slow; 0: only the slow ones are.</summary>
    public int Few { get; init; }

    internal void Look(IEnumerable<T> left)
    {
        if (left.Where(item => !isSlow(item)).Skip(Few).Any())
        {
            _aloneSince = null;
            return;
        }

        _aloneSince ??= clock();
        _over |= clock() - _aloneSince >= patience;
    }

    internal bool MayStart(T item) => !_over && (tooLate?.Invoke() != true || !isSlow(item));
}
