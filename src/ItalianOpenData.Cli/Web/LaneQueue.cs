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
    /// <returns>The results of the items worked on; those left out are not there.</returns>
    public static async Task<List<TResult>> RunAsync<T, TResult>(
        IEnumerable<T> items, Func<T, Task<IReadOnlyList<Lane>>> lanesOf, int maxParallel, Func<T, Task<TResult>> work, Func<T, bool>? skip = null, Func<bool>? stop = null)
    {
        // All together: it is one DNS question each.
        var waiting = new LinkedList<(T Item, IReadOnlyList<Lane> Lanes)>(
            await Task.WhenAll(items.Select(async item => (item, await lanesOf(item)))));
        var taken = new Dictionary<string, int>(StringComparer.Ordinal);
        var running = new Dictionary<Task<TResult>, IReadOnlyList<Lane>>();
        var results = new List<TResult>();
        while (true)
        {
            for (var node = waiting.First; node is not null && running.Count < maxParallel && stop?.Invoke() != true;)
            {
                var (item, lanes) = node.Value;
                var current = node;
                node = node.Next;
                if (skip?.Invoke(item) == true)
                {
                    waiting.Remove(current);
                }
                else if (lanes.All(l => taken.GetValueOrDefault(l.Key) < l.Capacity))
                {
                    waiting.Remove(current);
                    foreach (var lane in lanes)
                    {
                        taken[lane.Key] = taken.GetValueOrDefault(lane.Key) + 1;
                    }

                    running.Add(Task.Run(() => work(item)), lanes);
                }
            }

            if (running.Count == 0)
            {
                return results; // nothing is running, so nothing was full: what is left was stopped
            }

            var done = await Task.WhenAny(running.Keys);
            running.Remove(done, out var freed);
            foreach (var lane in freed!)
            {
                taken[lane.Key]--;
            }

            results.Add(await done);
        }
    }
}
