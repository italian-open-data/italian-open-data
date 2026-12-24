using System.Text;
using System.Text.Json;
using ItalianOpenData.Checks;
using ItalianOpenData.Model;

namespace ItalianOpenData.Site;

/// <summary>
/// Where the icon of a dataset leads: its latest file, on the site of who publishes it. Period and format are null when
/// the address is a page that lists the files, and not one of them.
/// </summary>
public sealed record DirectLink(string Url, string? Period, string? Format)
{
    /// <summary>The addresses of all the icons, for the list of the municipalities: shared by the two languages.</summary>
    public const string FileName = "links.json";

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

    /// <summary>What a click does, for the tooltip: "opens the PDF of 2025".</summary>
    public string Says()
    {
        if (Period is null)
        {
            return L.T("opens its page on the site", "apre la sua pagina sul sito");
        }

        var what = Format is null ? "file" : Reading.Format(Format);
        return $"{L.T("opens", "apre")}: {what}{(Period == "current" ? "" : $", {Period}")}";
    }

    /// <summary>{"071020":{"A01":["https://…","2025","PDF"]}}: only the municipalities that have something.</summary>
    public static string All(SitePages.Inputs input)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            var records = (input.Repository?.Municipalities ?? []).ToDictionary(m => m.Info.IstatCode, m => m.Datasets, StringComparer.Ordinal);
            foreach (var m in input.Scores.Municipalities)
            {
                var own = records.GetValueOrDefault(m.IstatCode);
                var links = m.Datasets
                    .Select(d => (d.Id, Link: Of(own?.GetValueOrDefault(d.Id), input.State, d.Id == BusTimetables.Dataset ? input.Readings[m.IstatCode].Buses : [], input.Scores.ReferenceDate)))
                    .Where(x => x.Link is not null).ToList();
                if (links.Count == 0)
                {
                    continue;
                }

                w.WriteStartObject(m.IstatCode);
                foreach (var (id, link) in links)
                {
                    w.WriteStartArray(id);
                    w.WriteStringValue(link!.Url);
                    if (link.Period is not null)
                    {
                        w.WriteStringValue(link.Period);
                        w.WriteStringValue(link.Format);
                    }

                    w.WriteEndArray();
                }

                w.WriteEndObject();
            }

            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>A format worth telling a reader: "PDF" for every kind of PDF, nothing when it was not recognised.</summary>
    internal static string? Known(string? format) =>
        format is null or "BINARY" or "OLE2" or "TEXT" or "EMPTY" or "UNKNOWN" ? null : format.StartsWith("PDF", StringComparison.Ordinal) ? "PDF" : format;

    /// <summary>An address that a click may follow: never "javascript:" or the like.</summary>
    public static bool IsWeb(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);
}
