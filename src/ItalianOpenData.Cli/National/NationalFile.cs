using System.Globalization;

namespace ItalianOpenData.National;

/// <summary>What the index knows of the national lists: never a list, only where it is and how much it has in each municipality.</summary>
public sealed class NationalFile
{
    public List<NationalSourceState> Sources { get; init; } = [];
}

/// <summary>
/// One list: who publishes it and where, how the last attempt went, and what the last edition that could be read held. A
/// failure keeps what was known, with the date it was read.
/// </summary>
public sealed record NationalSourceState
{
    public required string Id { get; init; }

    /// <summary>The dataset of the catalog it answers to.</summary>
    public required string Dataset { get; init; }

    public required string Title { get; init; }

    public string? TitleIt { get; init; }

    /// <summary>The address of the last edition found.</summary>
    public required string Address { get; init; }

    public required string Publisher { get; init; }

    public string? License { get; init; }

    public required string LandingPage { get; init; }

    /// <summary>The publisher's page of one municipality, with {region} and {istat} in place of its codes, or {code} for the publisher's own; null when there is none.</summary>
    public string? MunicipalityPage { get; init; }

    /// <summary>The only region, or autonomous province, the list is about; null for all of Italy.</summary>
    public string? Region { get; init; }

    public required DateTimeOffset AttemptedAt { get; init; }

    public string? Reason { get; init; }

    public string? Problem { get; init; }

    public int Failures { get; init; }

    public int ReaderVersion { get; init; }

    /// <summary>When the file was last opened and read well: what follows is of that day. Null: never.</summary>
    public DateTimeOffset? ReadAt { get; init; }

    /// <summary>The day the publisher gives to the data; the last of the year, for the data of a year; null when it gives none.</summary>
    public DateOnly? DataDate { get; init; }

    public long? Bytes { get; init; }

    public int ItemCount { get; init; }

    /// <summary>Of the items, those we could not give to a municipality of the index.</summary>
    public int ItemsElsewhere { get; init; }

    /// <summary>The address of an edition before the last: the days of a vote have a file each.</summary>
    public string AddressOf(DateOnly edition) => DataDate is { } last
        ? Address.Replace(last.ToString("yyyyMMdd", CultureInfo.InvariantCulture), edition.ToString("yyyyMMdd", CultureInfo.InvariantCulture), StringComparison.Ordinal) : Address;

    public List<NationalCount> Municipalities { get; init; } = [];
}

/// <summary>How many items of one kind a list has in one municipality.</summary>
/// <param name="Kind">
/// pharmacy, dispensary; nursery, primary, lower_secondary, upper_secondary; residents; project_paid, project_running; fuel_station, motorway_fuel_station; tender_call, tender_award; market, market_undated; hotspot_working, hotspot_faulty, hotspot_unknown; defibrillator_always, defibrillator; traffic_cameras; parking; charging_station. For what a list has once for each municipality, whose
/// the figures are: own; group, several municipalities together; former, the municipalities that merged into this one. vote: the
/// municipality voted. calendar: the calendars of the waste collection (<see cref="WasteCalendars"/>); waste_page: its page there, with no calendar; recycling_centre, waste_notices: that page speaks of them too. report: how many years have a report, on the page of the municipality (<see cref="MunicipalityPages"/>).
/// </param>
/// <param name="Edition">For a vote, its day: the last one the municipality is in. For the reports, the last day of the last year; for a calendar, of its year.</param>
/// <param name="Code">The code the publisher gives to the municipality, when its page is found with it; for a part of that page, its anchor.</param>
/// <param name="ReadAt">When the page of the municipality was read; null: not yet, and the count says nothing.</param>
public sealed record NationalCount(string IstatCode, string Kind, int Count, DateOnly? Edition = null, string? Code = null, DateTimeOffset? ReadAt = null);
