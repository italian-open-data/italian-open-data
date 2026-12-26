namespace ItalianOpenData.National;

/// <summary>What the index knows of the national portals (catalog/portals.yaml): how much each has for a municipality and of when, never the data.</summary>
public sealed class PortalFile
{
    public List<PortalState> Portals { get; init; } = [];
}

/// <summary>One portal: how the last attempt went, and what its file of each municipality said. A failure keeps what was known.</summary>
public sealed record PortalState
{
    public required string Id { get; init; }

    public required DateTimeOffset AttemptedAt { get; init; }

    public string? Reason { get; init; }

    public string? Problem { get; init; }

    public int Failures { get; init; }

    public List<PortalPage> Municipalities { get; init; } = [];
}

/// <summary>What the portal has for one municipality: a dataset that is not among the figures has nothing there.</summary>
public sealed record PortalPage(string IstatCode, DateTimeOffset ReadAt, int ReaderVersion, List<PortalFigure> Figures);

/// <param name="Count">How many; null when it is nothing to count.</param>
/// <param name="Period">The year, the month or the day of the data, as in 2026, 2026-12, 2026-12-26; null when the portal does not say.</param>
public sealed record PortalFigure(string Dataset, int? Count, string? Period);
