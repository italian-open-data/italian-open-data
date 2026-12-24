namespace ItalianOpenData.Util;

/// <summary>The last attempt to read something: when, how it ended, and how many failures in a row it was.</summary>
public sealed record Attempt(DateTimeOffset At, Reason Reason = Reason.Ok, int Failures = 0);

/// <summary>
/// Decides what to read now. Every item (a municipality, a link) has a due date: never read means now; after a
/// success, the normal interval (<c>maxAge</c>); after a failure, a wait that depends on why it failed and grows with
/// each failure in a row (<see cref="Reasons.RetryAfter"/>). A run takes what is due, the longest overdue first, and
/// stops at its time budget; what it did not reach is still due in the next run.
/// </summary>
public static class Rotation
{
    /// <summary>The items due at <paramref name="now"/>, in the order to read them: never read first, then the longest overdue.</summary>
    public static List<T> Select<T>(IEnumerable<T> items, Func<T, Attempt?> last, Func<T, string> key, TimeSpan maxAge, DateTimeOffset now) =>
        Select(items, last, key, _ => maxAge, now);

    /// <summary>The same, when the normal interval is not the same for every item.</summary>
    public static List<T> Select<T>(IEnumerable<T> items, Func<T, Attempt?> last, Func<T, string> key, Func<T, TimeSpan> maxAge, DateTimeOffset now) =>
        items
            .Select((item, index) => (Item: item, Index: index, Due: DueAt(last(item), key(item), maxAge(item))))
            .Where(x => x.Due <= now)
            .OrderBy(x => x.Due)
            .ThenBy(x => x.Index)
            .Select(x => x.Item)
            .ToList();

    /// <summary>
    /// When an item falls due. The normal interval is stretched or shortened by up to 15%, by a fixed amount for each
    /// item: municipalities added on the same day (a whole province) then fall due on different days, and the work
    /// spreads out by itself instead of coming back all together every month.
    /// </summary>
    public static DateTimeOffset DueAt(Attempt? last, string key, TimeSpan maxAge)
    {
        if (last is null)
        {
            return DateTimeOffset.MinValue;
        }

        var wait = Reasons.RetryAfter(last.Reason, last.Failures, maxAge);
        return last.At + (wait >= maxAge ? maxAge * (0.85 + (0.3 * Fraction(key))) : wait);
    }

    /// <summary>A clock check for a time budget: true once <paramref name="deadline"/> has passed (never without one).</summary>
    public static Func<bool> Stop(DateTimeOffset? deadline, Func<DateTimeOffset> clock) =>
        deadline is { } end ? () => clock() >= end : () => false;

    /// <summary>A fixed number in [0, 1) for a key (FNV-1a, then mixed): the same on every run and every machine.</summary>
    internal static double Fraction(string key)
    {
        var hash = 2166136261u;
        foreach (var c in key)
        {
            hash = unchecked((hash ^ c) * 16777619u);
        }

        // Keys differ in their last digits only ("071001", "071002"): mix every bit into the high ones (MurmurHash3).
        unchecked
        {
            hash ^= hash >> 16;
            hash *= 0x85ebca6bu;
            hash ^= hash >> 13;
            hash *= 0xc2b2ae35u;
            hash ^= hash >> 16;
        }

        return hash / (double)uint.MaxValue * 0.999999;
    }
}
