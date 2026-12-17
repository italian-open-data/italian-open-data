namespace ItalianOpenData.Util;

/// <summary>
/// Spreads the work over the days, so that no run has to read the whole of Italy: each run takes what was refreshed
/// longest ago (what was never read comes first), every item at least once within <c>maxAge</c>, and stops at its time
/// budget. What a run did not reach comes first in the next one.
/// </summary>
public static class Rotation
{
    /// <summary>
    /// The items to refresh in this run, in the order to refresh them: every item older than <paramref name="maxAge"/>,
    /// and at least a daily share of the whole (its size divided by the days of <paramref name="maxAge"/>), so that
    /// items refreshed on the same day drift apart instead of all falling due on the same day again.
    /// </summary>
    public static List<T> Select<T>(IEnumerable<T> items, Func<T, DateTimeOffset?> refreshedAt, TimeSpan maxAge, DateTimeOffset now)
    {
        var ordered = items
            .Select((item, index) => (Item: item, At: refreshedAt(item), Index: index))
            .OrderBy(x => x.At ?? DateTimeOffset.MinValue)
            .ThenBy(x => x.Index)
            .ToList();

        // Runs start at about the same time every day: a few minutes early must not put an item off by a whole day.
        var margin = TimeSpan.FromHours(Math.Min(12, maxAge.TotalHours / 2));
        var due = ordered.Count(x => x.At is not { } at || now - at >= maxAge - margin);
        var share = (int)Math.Ceiling(ordered.Count / Math.Max(1, maxAge.TotalDays));
        return ordered.Take(Math.Max(due, share)).Select(x => x.Item).ToList();
    }

    /// <summary>A clock check for a time budget: true once <paramref name="deadline"/> has passed (never without one).</summary>
    public static Func<bool> Stop(DateTimeOffset? deadline, Func<DateTimeOffset> clock) =>
        deadline is { } end ? () => clock() >= end : () => false;
}
