using System.Globalization;
using System.Text.Json;
using ItalianOpenData.Util;

namespace ItalianOpenData.Checks;

public enum Outcome
{
    /// <summary>Downloaded and intact.</summary>
    Ok,

    /// <summary>The server confirmed (HTTP 304) that the file has not changed since the last check.</summary>
    NotModified,

    /// <summary>HTTP 4xx: the link points to nothing.</summary>
    BrokenLink,

    /// <summary>HTTP 5xx after retries.</summary>
    ServerError,

    Timeout,

    /// <summary>DNS, TLS or connection failure, including hosts refused by a proxy.</summary>
    NetworkError,

    /// <summary>robots.txt asks automated clients not to fetch this URL: we respect it.</summary>
    BlockedByRobots,

    TooLarge,

    /// <summary>Downloaded but unusable: empty, unreadable, or a web page in place of the file.</summary>
    Corrupted,
}

public static class OutcomeExtensions
{
    public static bool IsWorking(this Outcome outcome) => outcome is Outcome.Ok or Outcome.NotModified;

    /// <summary>Why a link failed, in the reasons shared with the survey and the discovery.</summary>
    public static Reason ReasonOf(this Outcome outcome, int? httpStatus) => outcome switch
    {
        Outcome.Ok or Outcome.NotModified or Outcome.TooLarge => Reason.Ok, // too large is our limit, not the site's fault
        Outcome.BlockedByRobots => Reason.RobotsTxt,
        Outcome.BrokenLink => Reasons.OfRequest(httpStatus, null),
        Outcome.ServerError => Reasons.OfRequest(httpStatus ?? 500, null), // 429 is one of these
        Outcome.Corrupted => Reason.Unreadable,
        _ => Reason.Unreachable,
    };
}

/// <summary>What we know about one URL after its last check.</summary>
public sealed class UrlState
{
    public required string Url { get; set; }

    public DateTimeOffset FirstSeenAt { get; set; }

    public DateTimeOffset LastCheckedAt { get; set; }

    /// <summary>snake_case <see cref="Outcome"/>.</summary>
    public required string Outcome { get; set; }

    public string? Problem { get; set; }

    public int? HttpStatus { get; set; }

    public string? FinalUrl { get; set; }

    public string? ContentType { get; set; }

    public string? DetectedFormat { get; set; }

    public long? Bytes { get; set; }

    public string? ETag { get; set; }

    public DateTimeOffset? LastModified { get; set; }

    public string? Sha256 { get; set; }

    /// <summary>When the content last changed (its hash differs from the previous check).</summary>
    public DateTimeOffset? LastChangedAt { get; set; }

    /// <summary>When the URL started failing; null while it works.</summary>
    public DateTimeOffset? FailingSince { get; set; }

    /// <summary>Why the last check failed (snake_case <see cref="Util.Reason"/>), "ok" when it did not.</summary>
    public string? Reason { get; set; }

    /// <summary>Checks in a row that failed: the wait before the next one grows with it.</summary>
    public int Failures { get; set; }

    /// <summary>The last check as an attempt of the rotation.</summary>
    public Attempt Attempt()
    {
        var reason = Reason is not null ? Reasons.Parse(Reason)
            : Enum.TryParse<Outcome>(Checker.ToPascal(Outcome), out var outcome) ? outcome.ReasonOf(HttpStatus) : Util.Reason.Ok;
        return new Attempt(LastCheckedAt, reason, Failures);
    }

    public string? Detail { get; set; }
}

/// <summary>state/latest.json: the last known state of every URL. Rebuilt from scratch at every run.</summary>
public sealed class StateFile
{
    public int SchemaVersion { get; set; } = 1;

    public DateTimeOffset? UpdatedAt { get; set; }

    public SortedDictionary<string, UrlState> Urls { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Read from the parts in state/latest/ (<paramref name="path"/> without ".json"), the URLs spread over 16 files
    /// by a hash; the single file while there are no parts.
    /// </summary>
    public static StateFile Load(string path)
    {
        var parts = JsonShards.Read(path, AppJsonContext.Default.StateFile);
        var state = new StateFile { UpdatedAt = parts.Max(p => p.UpdatedAt) };
        foreach (var part in parts)
        {
            state.SchemaVersion = part.SchemaVersion;
            foreach (var (url, value) in part.Urls)
            {
                state.Urls[url] = value;
            }
        }

        return state;
    }

    /// <summary>The URLs split in 16 parts by a hash of the URL, each with the file's header.</summary>
    public IEnumerable<KeyValuePair<string, StateFile>> Parts()
    {
        var parts = new SortedDictionary<string, StateFile>(StringComparer.Ordinal);
        for (var i = 0; i < 16; i++)
        {
            parts[i.ToString("x", CultureInfo.InvariantCulture)] = new StateFile { SchemaVersion = SchemaVersion, UpdatedAt = UpdatedAt };
        }

        foreach (var (url, value) in Urls)
        {
            parts[JsonShards.HashKey(url)].Urls[url] = value;
        }

        return parts;
    }

    /// <summary>Writes the parts; one where only the time would change is left as it was.</summary>
    public void Save(string path) =>
        JsonShards.Write(path, Parts(), AppJsonContext.Default.StateFile, (s => s.UpdatedAt, (s, t) => s.UpdatedAt = t));
}
