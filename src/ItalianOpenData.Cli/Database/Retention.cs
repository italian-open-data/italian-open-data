using System.Globalization;

namespace ItalianOpenData.Database;

/// <summary>
/// Which published versions of the database to keep: all those of the last 2 days, the last of each day for 30 days,
/// the last of each month for ever. A version is known by the tag of its release, data-YYYYMMDD-HHMM (UTC).
/// </summary>
public static class Retention
{
    public static readonly TimeSpan KeepAll = TimeSpan.FromDays(2);
    public static readonly TimeSpan KeepDaily = TimeSpan.FromDays(30);

    private const string TagFormat = "'data-'yyyyMMdd'-'HHmm";

    /// <summary>
    /// The tags to delete, oldest first. The newest version is always kept, and so is every tag that is not a version
    /// of the database: it is not ours to delete.
    /// </summary>
    public static IReadOnlyList<string> Expired(IEnumerable<string> tags, DateTimeOffset now)
    {
        var versions = tags.Distinct(StringComparer.Ordinal)
            .Select(tag => (Tag: tag, At: TimeOf(tag)))
            .Where(v => v.At is not null)
            .Select(v => (v.Tag, At: v.At!.Value))
            .OrderBy(v => v.At)
            .ToList();
        var lastOfDay = versions.GroupBy(v => v.At.Date).Select(g => g.Last().Tag).ToHashSet(StringComparer.Ordinal);
        var lastOfMonth = versions.GroupBy(v => (v.At.Year, v.At.Month)).Select(g => g.Last().Tag).ToHashSet(StringComparer.Ordinal);
        return versions
            .Where(v => now - v.At > KeepAll
                && !(now - v.At <= KeepDaily && lastOfDay.Contains(v.Tag))
                && !lastOfMonth.Contains(v.Tag))
            .Select(v => v.Tag)
            .ToList();
    }

    private static DateTimeOffset? TimeOf(string tag) =>
        DateTimeOffset.TryParseExact(tag, TagFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at) ? at : null;
}
