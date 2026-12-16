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

    public string? Detail { get; set; }
}

/// <summary>state/latest.json: the last known state of every URL. Rebuilt from scratch at every run.</summary>
public sealed class StateFile
{
    public int SchemaVersion { get; set; } = 1;

    public DateTimeOffset? UpdatedAt { get; set; }

    public SortedDictionary<string, UrlState> Urls { get; set; } = new(StringComparer.Ordinal);

    public static StateFile Load(string path)
    {
        if (!File.Exists(path))
        {
            return new StateFile();
        }

        using var stream = File.OpenRead(path);
        var state = JsonSerializer.Deserialize(stream, AppJsonContext.Default.StateFile) ?? new StateFile();

        // Rebuild with an ordinal comparer: the deserializer uses the default one.
        state.Urls = new SortedDictionary<string, UrlState>(state.Urls, StringComparer.Ordinal);
        return state;
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = JsonSerializer.Serialize(this, AppJsonContext.Default.StateFile);
        File.WriteAllText(path, json + "\n");
    }
}
