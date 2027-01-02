using ItalianOpenData.Util;

namespace ItalianOpenData.Services;

/// <summary>What the page of a service of the municipality holds, at its last good reading.</summary>
public enum ServiceOutcome
{
    /// <summary>It lists something.</summary>
    Found,

    /// <summary>The page is there, and says it has nothing.</summary>
    Empty,

    /// <summary>The page is there, but nothing on it was recognised: often it is filled by JavaScript.</summary>
    Unclear,

    /// <summary>The home page has no link to it; for the waste calendar, it was looked for in vain on the site.</summary>
    NoLink,
}

/// <summary>What the index knows of the pages of services: never what they list, only where they are and how much is there.</summary>
public sealed class ServiceFile
{
    public List<ServicePage> Pages { get; init; } = [];
}

/// <summary>One page of a municipality: its places (B04), its events (B07) or its waste calendar (B03, which can be a file). A failure keeps what was known, with the day it was read.</summary>
public sealed record ServicePage
{
    public required string IstatCode { get; init; }

    public required string Dataset { get; init; }

    /// <summary>Null when the site has no link to it, or could not be read yet.</summary>
    public string? Url { get; init; }

    /// <summary><see cref="ServiceOutcome"/> in snake_case; null: never read.</summary>
    public string? Outcome { get; init; }

    /// <summary>How many it lists; null when it lists some and we cannot count them.</summary>
    public int? Items { get; init; }

    /// <summary>Whether the page itself says how many there are; otherwise they are the ones on its first screen, and there can be more.</summary>
    public bool IsTotal { get; init; }

    /// <summary>For the waste calendar, the year it is of; null when the site does not say.</summary>
    public int? Year { get; init; }

    /// <summary>For the page of the places, where the sheets of the ones people look for are; for the calendar, what the site says of the recycling centre and of bulky waste, even without a calendar.</summary>
    public IReadOnlyList<PlaceSheet> Places { get; init; } = [];

    public DateTimeOffset? ReadAt { get; init; }

    public required DateTimeOffset AttemptedAt { get; init; }

    public string? Reason { get; init; }

    public string? Problem { get; init; }

    public int Failures { get; init; }

    public int ReaderVersion { get; init; }

    public Attempt Attempt() => new(AttemptedAt, Reasons.Parse(Reason), Failures);
}
