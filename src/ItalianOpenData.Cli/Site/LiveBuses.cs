using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using ItalianOpenData.Transit;

namespace ItalianOpenData.Site;

/// <summary>
/// Where to ask for the live data of the buses of a municipality (docs/STORAGE.md, "Bus timetables"): the addresses, whether
/// they answered at the last check, and how fresh they were. The site never shows a bus: it has none.
/// </summary>
public static class LiveBuses
{
    /// <summary>The dataset of the catalog they answer to.</summary>
    public const string Dataset = "B02";

    /// <summary>Past this, an address that gave no answer, or whose data did not move, is not live: a night is much shorter.</summary>
    private static readonly TimeSpan Dead = TimeSpan.FromDays(1);

    /// <summary>What the map wants comes first: positions, delays, notices.</summary>
    private static readonly string[] Kinds = ["vehicle_positions", "trip_updates", "service_alerts"];

    public static bool AreIndexed(SitePages.Inputs input) => input.Transit is { Realtime.Count: > 0 };

    public static ILookup<string, RealtimeState> ByTimetable(TransitFile? transit) =>
        (transit?.Realtime ?? []).OrderBy(r => Array.IndexOf(Kinds, r.Kind)).ToLookup(r => r.FeedId, StringComparer.Ordinal);

    /// <summary>The best of the municipality: the notices alone do not tell where a bus is, and count only when there is nothing else.</summary>
    public static DatasetState StateOf(IReadOnlyList<BusTimetables.Source> buses)
    {
        var all = buses.SelectMany(b => b.Live).ToList();
        var states = (all.Exists(r => r.Kind != "service_alerts") ? all.Where(r => r.Kind != "service_alerts") : all).Select(StateOf).ToList();
        return states.Count == 0 ? DatasetState.NotInTimetables
            : states.Contains(DatasetState.Available) ? DatasetState.Available
            : states.Contains(DatasetState.Expired) ? DatasetState.Expired : DatasetState.Closed;
    }

    private static DatasetState StateOf(RealtimeState r) =>
        r.AnsweredAt is not { } answered || r.AttemptedAt - answered > Dead ? DatasetState.Closed
        : r.DataAt is { } data && answered - data > Dead ? DatasetState.Expired
        : DatasetState.Available;

    /// <summary>The address to ask: one alive before the others.</summary>
    public static DirectLink? Link(IReadOnlyList<BusTimetables.Source> buses) =>
        buses.SelectMany(b => b.Live).Where(r => DirectLink.IsWeb(r.Address)).OrderBy(r => StateOf(r) != DatasetState.Available).ThenBy(r => Array.IndexOf(Kinds, r.Kind)).FirstOrDefault() is { } best
            ? new DirectLink(best.Address, "current", best.Format) : null;

    /// <summary>The live data that go with a timetable, among the sources of a municipality: the network they are of is one source.</summary>
    public static IEnumerable<DataSource> AsSources(BusTimetables.Source source)
    {
        foreach (var state in source.Live.Where(r => DirectLink.IsWeb(r.Address)).GroupBy(StateOf))
        {
            yield return new DataSource(L.T("Live", "Dal vivo"), "live", source.Feed.Publisher, state.Key switch { DatasetState.Available => "ok", DatasetState.Expired => "expired", _ => "closed" },
                string.Join(", ", state.Select(r => Name(r.Kind))), state.Select(r => new SourceLink("live", r.Address)).ToList()) { License = state.First().License };
        }
    }

    /// <summary>What follows a timetable in the card of the buses; nothing when no live data go with it.</summary>
    public static void Append(StringBuilder b, IReadOnlyList<RealtimeState> live)
    {
        if (live.Count == 0)
        {
            return;
        }

        b.Append($"<p><b>{L.T("In real time", "In tempo reale")}</b>{L.T(", for the whole network and not only here", ", per tutta la rete e non solo qui")}: ");
        b.Append(string.Join(" · ", live.Select(r => $"{(DirectLink.IsWeb(r.Address) ? $"<a href=\"{E(r.Address)}\" target=\"_blank\" rel=\"noopener noreferrer\">{E(Name(r.Kind))}</a>" : E(Name(r.Kind)))}{Says(r)}")));
        b.Append("</p><p>");
        var links = new List<string>();
        if (live[0].LandingPage is { } page && DirectLink.IsWeb(page))
        {
            links.Add($"<a href=\"{E(page)}\" target=\"_blank\" rel=\"noopener noreferrer\">{L.T("Its page", "La sua pagina")}</a>");
        }

        links.Add($"<small class=\"sub\">{L.T("license", "licenza")}: {E(live[0].License ?? L.T("not stated", "non indicata"))}</small>");
        links.Add(string.Create(CultureInfo.InvariantCulture, $"<small class=\"sub\">{L.T("checked on", "controllato il")} {live.Max(r => r.AttemptedAt).UtcDateTime:yyyy-MM-dd HH:mm} UTC</small>"));
        b.Append(string.Join(" · ", links)).Append("</p>");
        if (live.Any(r => r.AnsweredAt is not null))
        {
            b.Append($"<p class=\"note\">{(live.Where(r => r.AnsweredAt is not null).All(r => r.OpenToPages)
                ? L.T("For developers: any web page can read these data directly.", "Per chi sviluppa: qualunque pagina web può leggere questi dati direttamente.")
                : L.T("For developers: a web page cannot read these data directly, it takes a program or a server.", "Per chi sviluppa: una pagina web non può leggere questi dati direttamente, serve un programma o un server."))}</p>");
        }
    }

    /// <summary>The same, in the file of the municipality.</summary>
    public static void Write(Utf8JsonWriter w, IEnumerable<BusTimetables.Source> buses)
    {
        w.WriteStartArray("realtime");
        foreach (var (feed, r) in buses.SelectMany(b => b.Live, (b, r) => (b.Feed, r)))
        {
            w.WriteStartObject();
            w.WriteString("kind", r.Kind);
            w.WriteString("publisher", feed.Publisher);
            w.WriteString("url", r.Address);
            w.WriteString("timetable", feed.Address);
            Optional("format", r.Format);
            Optional("license", r.License);
            Optional("page", r.LandingPage);
            w.WriteString("checked", Time(r.AttemptedAt));
            Optional("answered", Time(r.AnsweredAt));
            Optional("data_time", Time(r.DataAt));
            if (r.AnsweredAt is not null)
            {
                w.WriteNumber("items", r.ItemCount);
                w.WriteBoolean("open_to_pages", r.OpenToPages);
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();

        void Optional(string key, string? value)
        {
            if (value is not null)
            {
                w.WriteString(key, value);
            }
        }
    }

    private static string? Time(DateTimeOffset? time) => time?.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    internal static string Name(string kind) => kind switch
    {
        "vehicle_positions" => L.T("positions of the buses", "posizione dei bus"),
        "trip_updates" => L.T("delays", "ritardi"),
        _ => L.T("notices", "avvisi"),
    };

    /// <summary>How it went: how many there were, and how old the data were when they were asked for.</summary>
    private static string Says(RealtimeState r)
    {
        if (StateOf(r) == DatasetState.Closed)
        {
            return $" <span class=\"badge st-missing\">{L.T("does not answer", "non risponde")}</span>";
        }

        var age = r.AnsweredAt!.Value - (r.DataAt ?? r.AnsweredAt.Value);
        if (StateOf(r) == DatasetState.Expired)
        {
            return $" <span class=\"badge st-missing\">{L.T($"still for {(int)age.TotalDays} days", $"fermo da {(int)age.TotalDays} giorni")}</span>";
        }

        // At night there may be none: it is said as it is, and it is no fault.
        var count = r.Kind switch
        {
            "vehicle_positions" => r.ItemCount == 1 ? L.T("1 bus", "1 bus") : L.T($"{L.N(r.ItemCount, "#,0")} buses", $"{L.N(r.ItemCount, "#,0")} bus"),
            "trip_updates" => r.ItemCount == 1 ? L.T("1 trip", "1 corsa") : L.T($"{L.N(r.ItemCount, "#,0")} trips", $"{L.N(r.ItemCount, "#,0")} corse"),
            _ => L.N(r.ItemCount, "#,0"),
        };
        var old = age.TotalMinutes < 1 ? L.T("of the same minute", "dello stesso minuto")
            : age.TotalMinutes < 120 ? L.T($"{age.TotalMinutes:0} min old", $"vecchi di {age.TotalMinutes:0} min")
            : L.T($"{age.TotalHours:0} hours old", $"vecchi di {age.TotalHours:0} ore");
        return $" <small class=\"sub\">({count}{(r.Kind == "service_alerts" || r.DataAt is null || r.ItemCount == 0 ? "" : ", " + L.T("data ", "dati ") + old)})</small>";
    }

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
