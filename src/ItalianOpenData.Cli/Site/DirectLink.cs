using ItalianOpenData.Checks;
using ItalianOpenData.Model;

namespace ItalianOpenData.Site;

/// <summary>
/// Where a dataset leads: its latest file, on the site of who publishes it. Period and format are null when
/// the address is a page that lists the files, and not one of them.
/// </summary>
public sealed record DirectLink(string Url, string? Period, string? Format)
{
    /// <summary>The same, for the buses too: an official timetable still valid first, then what the municipality has, then one expired.</summary>
    public static DirectLink? Of(DatasetRecord? record, StateFile state, IReadOnlyList<BusTimetables.Source> buses, DateOnly today)
    {
        var official = buses.Where(s => IsWeb(s.Feed.Address)).ToList();
        return Timetable(official.FirstOrDefault(s => !s.IsExpired(today))) ?? Of(record, state) ?? Timetable(official.FirstOrDefault());

        static DirectLink? Timetable(BusTimetables.Source? source) => source is null ? null : new DirectLink(source.Feed.Address, "current", "GTFS");
    }

    /// <summary>
    /// The latest file that opened at the last check, in the best format; otherwise the latest that a person may still
    /// open (not checked yet, or closed to programs only); otherwise the page of the dataset. Null when there is nothing.
    /// </summary>
    public static DirectLink? Of(DatasetRecord? record, StateFile state)
    {
        if (record is null)
        {
            return null;
        }

        var files = record.Editions
            .Where(e => e.Status == DatasetStatus.Published)
            .OrderByDescending(e => e.Period)
            .SelectMany(e => e.Distributions.Select(d => (Period: e.Period.ToString(), File: d, State: state.Urls.GetValueOrDefault(d.Url))))
            .Where(x => IsWeb(x.File.Url))
            .ToList();
        var open = files.Where(x => x.State?.Outcome is "ok" or "not_modified").ToList();
        if (open.Count > 0)
        {
            var best = open.Where(x => x.Period == open[0].Period).MaxBy(x => Formats.Classify(x.State!.DetectedFormat));
            return new DirectLink(best.File.Url, best.Period, Known(best.State!.DetectedFormat));
        }

        if (files.FirstOrDefault(x => x.State?.Outcome is null or "blocked_by_robots") is { File: not null } closed)
        {
            return new DirectLink(closed.File.Url, closed.Period, Known(closed.File.DeclaredFormat));
        }

        var page = record.LandingPage ?? record.OtherSources.FirstOrDefault()?.Url;
        return page is not null && IsWeb(page) ? new DirectLink(page, null, null) : null;
    }

    /// <summary>
    /// Where one dataset of a municipality leads: the data when there are some; otherwise the section where we looked, so
    /// that anybody can check.
    /// </summary>
    public static DirectLink? Of(SitePages.Inputs input, Reading reading, int place, DatasetRecord? record, string? section)
    {
        var data = Themes.IsFound(reading.States[place])
            ? NationalLists.Link(reading, reading.Score.Datasets[place].Id) ?? (reading.Score.Datasets[place].Id == LiveBuses.Dataset ? LiveBuses.Link(reading.Buses) : null) ?? Of(record, input.State, reading.Score.Datasets[place].Id == BusTimetables.Dataset ? reading.Buses : [], input.Scores.ReferenceDate)
                ?? ServiceLists.Link(reading.Service(reading.Score.Datasets[place].Id))
            : null;
        section ??= record?.LandingPage ?? reading.Service(reading.Score.Datasets[place].Id)?.Url;
        return data ?? (section is not null && IsWeb(section) ? new DirectLink(section, null, null) : null);
    }

    /// <summary>What there is, for a row: "2025 · PDF", or nothing.</summary>
    public string Says() => string.Join(" · ", new[] { Period == "current" ? null : Period, Format is null ? null : Reading.Format(Format) }.OfType<string>());

    /// <summary>A format worth telling a reader: "PDF" for every kind of PDF, nothing when it was not recognised.</summary>
    internal static string? Known(string? format) =>
        format is null or "BINARY" or "OLE2" or "TEXT" or "EMPTY" or "UNKNOWN" ? null : format.StartsWith("PDF", StringComparison.Ordinal) ? "PDF" : format;

    /// <summary>An address that a click may follow: never "javascript:" or the like.</summary>
    public static bool IsWeb(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);
}
