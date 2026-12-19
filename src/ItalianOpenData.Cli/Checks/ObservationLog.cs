using System.Globalization;
using ItalianOpenData.Loading;
using ItalianOpenData.Util;

namespace ItalianOpenData.Checks;

/// <summary>
/// observations/YYYY/MM/DD.csv (until 2026-12-19, observations/YYYY/MM.csv): one row per checked reference, per run. Rows are only ever appended,
/// so the files are the complete history of what every URL looked like over time.
/// </summary>
public static class ObservationLog
{
    public static readonly IReadOnlyList<string> Header =
    [
        "checked_at", "istat_code", "expected_id", "period", "url", "outcome", "problem", "http_status",
        "detected_format", "bytes", "sha256", "content_changed", "last_modified", "etag", "catalog_version",
    ];

    public static string PathFor(string root, DateTimeOffset checkedAt) =>
        Path.Combine(root, RepoPaths.ObservationsDir, checkedAt.UtcDateTime.ToString("yyyy", CultureInfo.InvariantCulture), checkedAt.UtcDateTime.ToString("MM", CultureInfo.InvariantCulture), checkedAt.UtcDateTime.ToString("dd", CultureInfo.InvariantCulture) + ".csv");

    public static string Append(string root, CheckResult result, StateFile previous, string catalogVersion)
    {
        var path = PathFor(root, result.StartedAt);
        var checkedAt = result.StartedAt.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        var rows = new List<string?[]>();
        foreach (var target in result.Targets)
        {
            if (!result.State.Urls.TryGetValue(target.Url, out var state) || state.LastCheckedAt != result.StartedAt)
            {
                continue;
            }

            previous.Urls.TryGetValue(target.Url, out var prior);
            string? changed = null;
            if (state.Outcome is "ok" or "not_modified" && prior?.Sha256 is not null)
            {
                changed = state.Sha256 != prior.Sha256 ? "true" : "false";
            }

            rows.Add(
            [
                checkedAt,
                target.IstatCode,
                target.ExpectedId,
                target.Period,
                target.Url,
                state.Outcome,
                state.Problem,
                state.HttpStatus?.ToString(CultureInfo.InvariantCulture),
                state.DetectedFormat,
                state.Bytes?.ToString(CultureInfo.InvariantCulture),
                state.Sha256,
                changed,
                state.LastModified?.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                state.ETag,
                catalogVersion,
            ]);
        }

        Csv.Append(path, Header, rows);
        return path;
    }
}
