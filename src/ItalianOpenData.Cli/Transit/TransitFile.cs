namespace ItalianOpenData.Transit;

/// <summary>What the index knows of the bus timetables: never a timetable, only where it is and what it covers.</summary>
public sealed class TransitFile
{
    public List<TransitFeedState> Feeds { get; init; } = [];

    /// <summary>The live data that go with them, one by one: by timetable, then by kind.</summary>
    public List<RealtimeState> Realtime { get; set; } = [];
}

/// <summary>
/// One address of live data: whether it answers, and how fresh and how full the last good answer was. Never a bus, a
/// trip or a position: who wants them asks the address.
/// </summary>
public sealed record RealtimeState
{
    /// <summary>The timetable it goes with.</summary>
    public required string FeedId { get; init; }

    /// <summary>vehicle_positions, trip_updates or service_alerts.</summary>
    public required string Kind { get; init; }

    public required string Address { get; init; }

    public string? License { get; init; }

    public string? LandingPage { get; init; }

    public required DateTimeOffset AttemptedAt { get; init; }

    public string? Reason { get; init; }

    public string? Problem { get; init; }

    public int Failures { get; init; }

    /// <summary>When it last answered well: what follows is of that moment. Null: never.</summary>
    public DateTimeOffset? AnsweredAt { get; init; }

    /// <summary>GTFS-RT (binary) or JSON.</summary>
    public string? Format { get; init; }

    /// <summary>The newest time in the answer.</summary>
    public DateTimeOffset? DataAt { get; init; }

    /// <summary>Buses, trips or notices in the answer. None at night is no fault.</summary>
    public int ItemCount { get; init; }

    /// <summary>Whether the page of another site can read it by itself (CORS); otherwise it takes a server in between.</summary>
    public bool OpenToPages { get; init; }
}

/// <summary>
/// One feed: who publishes it and where, how the last attempt went, and what the last file that could be read held. A
/// failure keeps what was known, with the date it was read.
/// </summary>
public sealed record TransitFeedState
{
    public required string Id { get; init; }

    /// <summary>The address of the file; for a publisher that changes it at every edition, the last one found.</summary>
    public required string Address { get; init; }

    public required string Publisher { get; init; }

    public required string PublisherType { get; init; }

    public string? License { get; init; }

    public string? LandingPage { get; init; }

    public required DateTimeOffset AttemptedAt { get; init; }

    public string? Reason { get; init; }

    public string? Problem { get; init; }

    public int Failures { get; init; }

    public int ReaderVersion { get; init; }

    /// <summary>When the file was last read well: what follows is of that day. Null: never.</summary>
    public DateTimeOffset? ReadAt { get; init; }

    public long? Bytes { get; init; }

    public DateTimeOffset? LastModified { get; init; }

    /// <summary>The first and the last day with a bus in the timetable.</summary>
    public DateOnly? ValidFrom { get; init; }

    public DateOnly? ValidUntil { get; init; }

    public int StopCount { get; init; }

    public int RouteCount { get; init; }

    /// <summary>Stops in no Italian municipality: abroad, or with wrong coordinates.</summary>
    public int StopsElsewhere { get; init; }

    public List<TransitService> Municipalities { get; init; } = [];
}

/// <summary>What a feed has in one municipality.</summary>
/// <param name="StopCount">Stops where a bus of the timetable calls.</param>
/// <param name="RouteCount">Lines with at least one of those stops.</param>
/// <param name="LocalRouteCount">Lines with no stop outside the municipality: its own service, not one passing through.</param>
public sealed record TransitService(string IstatCode, int StopCount, int RouteCount, int LocalRouteCount);
