using System.Net;
using System.Text;
using System.Text.Json;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.Scoring;
using ItalianOpenData.Services;

namespace ItalianOpenData.Site;

/// <summary>Who has a dataset of a municipality, with where to open it.</summary>
/// <param name="Name">In a word or two, for a label: "Comune", "ISTAT", "SIOPE".</param>
/// <param name="Kind">municipality, list (a national or regional one), timetable, live, portal.</param>
/// <param name="State">ok; unchecked; closed, its files do not open; expired.</param>
/// <param name="Says">What there is, in words.</param>
public sealed record DataSource(string Name, string Kind, string Publisher, string State, string? Says, IReadOnlyList<SourceLink> Links)
{
    public int? Count { get; init; }

    public string? Period { get; init; }

    public string? Format { get; init; }

    /// <summary>For the label, when it is neither how many nor of when.</summary>
    public string? Word { get; init; }

    /// <summary>The portal through which we get to it; null when we lead to the source itself.</summary>
    public string? Via { get; init; }

    public string? License { get; init; }

    /// <summary>Of a bus timetable: how many stops are here, how many lines call at them, and its last day.</summary>
    public (int Stops, int Lines, DateOnly? Until)? Timetable { get; init; }

    /// <summary>The earthquake zone, from 1 to 4; two for a municipality in two.</summary>
    public IReadOnlyList<int> Zones { get; init; } = [];

    /// <summary>What a label says beside the name.</summary>
    public string? Value => State switch
    {
        "closed" => L.T("does not open", "non si apre"),
        "expired" => L.T("expired", "scaduto"),
        _ => Word ?? (Count is { } count ? L.N(count, "#,0") : string.Join(' ', new[] { Period == "current" ? null : Period, Format is null ? null : Reading.Format(Format) }.OfType<string>()) is { Length: > 0 } when ? when : null),
    };
}

/// <param name="Kind">file, page (of this municipality), timetable, place, notices, bulky_waste, json, list (the page of a list of all of them), live.</param>
public sealed record SourceLink(string Kind, string Url)
{
    /// <summary>The word for it, when the kind is not enough.</summary>
    public string? Text { get; init; }

    /// <summary>Of a notice about the collection of the waste.</summary>
    public int? Year { get; init; }

    /// <summary>Of a place: its kind (<see cref="PlaceSheets.Kinds"/>), the word for it, and how many there are, when we know.</summary>
    public (string Kind, string Text, int? Items)? Place { get; init; }
}

/// <summary>
/// All the sources of a dataset, one list for the page and for the file of a municipality: first its own site, then the official lists,
/// then what we reach through a portal. The same data in two places are two sources: who reads can choose.
/// </summary>
public static class Sources
{
    public static IReadOnlyList<DataSource> Of(SitePages.Inputs input, Reading reading, int place, DatasetRecord? record, string? section)
    {
        var (d, state, today) = (reading.Score.Datasets[place], reading.States[place], input.Scores.ReferenceDate);
        var sources = new List<DataSource>();
        if (state == DatasetState.NotApplicable)
        {
            return sources;
        }

        // What the municipality publishes: its files, or the page of its site for this.
        var buses = d.Id == BusTimetables.Dataset ? reading.Buses.Where(s => DirectLink.IsWeb(s.Feed.Address)).ToList() : [];
        var service = reading.Service(d.Id);
        if (d.Status == "published" && DirectLink.Of(record, input.State) is { Period: not null } own)
        {
            if (!buses.Exists(s => s.Feed.Address == own.Url))
            {
                var how = d.AvailableAnywhere ? "ok" : d.LinkProblems.Any(p => p.Outcome == "not_checked") ? "unchecked" : "closed";
                sources.Add(Municipality(reading, how, how switch
                {
                    "ok" => L.T("opens at the last check", "si apre, all'ultimo controllo"),
                    "unchecked" => L.T("file still to check", "file ancora da controllare"),
                    _ => L.T("its files do not open", "i file non si aprono"),
                }, [new SourceLink("file", own.Url), .. ServiceLists.Places(service)]) with { Period = own.Period, Format = own.Format, License = record!.License });
            }
        }
        else if (ServiceLists.StateOf(service, today) is DatasetState.Available or DatasetState.Expired && ServiceLists.Link(service) is { } page)
        {
            sources.Add(Municipality(reading, ServiceLists.StateOf(service, today) == DatasetState.Available ? "ok" : "expired", L.T("a page of its site", "una pagina del suo sito"), [new SourceLink("page", page.Url), .. ServiceLists.Places(service)]) with { Word = ServiceLists.Says(service), Period = page.Period });
        }

        foreach (var other in (record?.OtherSources ?? []).Where(o => DirectLink.IsWeb(o.Url)))
        {
            sources.Add(new DataSource(other.Publisher, "list", other.Publisher, input.State.Urls.GetValueOrDefault(other.Url)?.Outcome is null or "ok" or "not_modified" ? "ok" : "closed", null, [new SourceLink("page", other.Url)]) { Format = DirectLink.Known(other.DeclaredFormat) });
        }

        sources.AddRange(buses.Select(s => BusTimetables.AsSource(s, today)));
        if (d.Id == LiveBuses.Dataset)
        {
            sources.AddRange(reading.Buses.SelectMany(LiveBuses.AsSources));
        }

        sources.AddRange(NationalLists.Of(reading, d.Id).Where(NationalLists.IsTheData).Select(s => NationalLists.AsSource(s, reading.Score, today)));
        if (Themes.IsFound(state) && sources.Count == 0 && DirectLink.Of(input, reading, place, record, section) is { } found)
        {
            sources.Add(Municipality(reading, state == DatasetState.Closed ? "closed" : state == DatasetState.Available ? "ok" : "unchecked", Reading.Label(state), [new SourceLink("page", found.Url)]) with
            {
                Word = state == DatasetState.NoPeriod ? L.T("no period", "senza periodo") : null,
            });
        }

        // What opens comes first, in the order above.
        var ordered = sources.OrderBy(s => s.State != "ok").ToList();
        if (Portals.Of(input, reading, d.Id) is { } portal && !(state == DatasetState.NoneListed && portal.Word == Portals.Unknown)) // the list has answered already
        {
            ordered.Add(portal.Word == Portals.Unknown && ordered.Exists(s => s.Kind == "list" && s.State == "ok") ? portal with { Word = null } : portal);
        }

        return ordered;
    }

    private static DataSource Municipality(Reading reading, string state, string says, IReadOnlyList<SourceLink> links) =>
        new(L.T("Municipality", "Comune"), "municipality", L.T($"Municipality of {reading.Score.Name}", $"Comune di {reading.Score.Name}"), state, says, links);

    /// <summary>The labels of a row, each a link to the source: the lists of one publisher make a single label.</summary>
    public static void Labels(StringBuilder b, IReadOnlyList<DataSource> sources)
    {
        b.Append("<span class=\"chips\">");
        foreach (var group in sources.GroupBy(s => (s.Name, s.State, Portal: s.Via is not null)))
        {
            if (group.Key.Portal && sources.Any(s => s.Via is null && s.Name == group.Key.Name && s.State == "ok"))
            {
                continue; // the same source, reached directly: both are in the table a click opens
            }

            var all = group.ToList();
            var value = all is [var one] ? one.Value : all.TrueForAll(s => s.Count is not null) ? L.N(all.Sum(s => s.Count!.Value), "#,0") : all[0].Kind is "timetable" or "live" ? all.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) : all[0].Value;
            var css = group.Key.State switch { "ok" => group.Key.Portal ? " p" : "", "unchecked" => " u", _ => " x" };
            b.Append($"<a class=\"chip{css}\" href=\"{E(all[0].Links[0].Url)}\" target=\"_blank\" rel=\"noopener noreferrer\"><b>{E(group.Key.Name)}</b>{(value is null ? "" : " " + E(value))}</a>");
        }

        b.Append("</span>");
    }

    public static void Write(Utf8JsonWriter w, IReadOnlyList<DataSource> sources)
    {
        w.WriteStartArray("sources");
        foreach (var s in sources)
        {
            w.WriteStartObject();
            w.WriteString("name", s.Name);
            w.WriteString("kind", s.Kind);
            w.WriteString("publisher", s.Publisher);
            Text("via", s.Via);
            w.WriteString("state", s.State);
            if (s.Count is { } count)
            {
                w.WriteNumber("count", count);
            }

            Text("period", s.Period);
            Text("format", s.Format);
            Text("license", s.License);
            Text("says", s.Says);
            if (s.Timetable is { } timetable)
            {
                w.WriteNumber("stops", timetable.Stops);
                w.WriteNumber("lines", timetable.Lines);
                Text("valid_until", timetable.Until?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
            }

            if (s.Zones.Count > 0)
            {
                w.WriteStartArray("zones");
                foreach (var zone in s.Zones)
                {
                    w.WriteNumberValue(zone);
                }

                w.WriteEndArray();
            }

            w.WriteStartArray("links");
            foreach (var link in s.Links)
            {
                w.WriteStartObject();
                w.WriteString("kind", link.Kind);
                w.WriteString("url", link.Url);
                if (link.Place is var (kind, text, items))
                {
                    w.WriteString("place", kind);
                    w.WriteString("text", text);
                    if (items is { } many)
                    {
                        w.WriteNumber("count", many);
                    }
                }

                WriteNotice(w, link);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        w.WriteEndArray();

        void Text(string name, string? value)
        {
            if (value is not null)
            {
                w.WriteString(name, value);
            }
        }
    }

    /// <summary>The word for a link that is no place, and the year of a notice.</summary>
    internal static void WriteNotice(Utf8JsonWriter w, SourceLink link)
    {
        if (link is { Place: null, Text: { } text })
        {
            w.WriteString("text", text);
        }

        if (link.Year is { } year)
        {
            w.WriteNumber("year", year);
        }
    }

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
