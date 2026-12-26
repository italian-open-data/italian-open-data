using System.Globalization;
using System.Net;
using System.Text;
using ItalianOpenData.Transit;

namespace ItalianOpenData.Site;

/// <summary>
/// The official bus timetables of a municipality (docs/STORAGE.md, "Bus timetables"): who publishes each, what it has
/// there, until when it is valid and where it is. The sources are listed one by one and never added up: the same stop
/// can be in two of them. No score.
/// </summary>
public static class BusTimetables
{
    /// <summary>The dataset of the catalog they answer to.</summary>
    public const string Dataset = "B01";

    /// <summary>One official source, and what it has in one municipality.</summary>
    public sealed record Source(TransitFeedState Feed, TransitService Service)
    {
        /// <summary>The live data that go with it, the positions first.</summary>
        public IReadOnlyList<RealtimeState> Live { get; init; } = [];

        public bool IsExpired(DateOnly today) => Feed.ValidUntil is { } until && until < today;
    }

    /// <summary>The sources of every municipality that has some: the ones still valid first, then the ones with more stops.</summary>
    public static ILookup<string, Source> ByMunicipality(TransitFile? transit, DateOnly today)
    {
        var live = LiveBuses.ByTimetable(transit);
        return (transit?.Feeds ?? [])
            .SelectMany(f => f.Municipalities.Select(m => new Source(f, m) { Live = live[f.Id].ToList() }))
            .Where(s => s.Service.StopCount > 0)
            .OrderBy(s => s.IsExpired(today)).ThenByDescending(s => s.Service.StopCount).ThenBy(s => s.Feed.Id, StringComparer.Ordinal)
            .ToLookup(s => s.Service.IstatCode, StringComparer.Ordinal);
    }

    /// <summary>Whether the index has read some timetable: until then, the pages say nothing about them.</summary>
    public static bool AreIndexed(SitePages.Inputs input) => input.Transit is { Feeds.Count: > 0 };

    /// <summary>Where the services of category B come from, for the notes of the pages.</summary>
    public static string WhereServicesComeFrom(SitePages.Inputs input) => AreIndexed(input)
        ? L.T("Buses come from the official timetables of operators, municipalities and regions. The waste calendar and the other local services were searched by hand, in a few municipalities only.",
            "Gli autobus vengono dagli orari ufficiali di aziende, comuni e regioni. Il calendario dei rifiuti e gli altri servizi locali sono stati cercati a mano, solo in pochi comuni.")
            + (NationalLists.AreIndexed(input) ? L.T(" Waste figures, elections, pharmacies, schools and car parks come from national and regional lists.", " I dati sui rifiuti, le elezioni, le farmacie, le scuole e i parcheggi vengono da elenchi nazionali e regionali.") : "")
                + (input.Services is { Pages.Count: > 0 } ? L.T(" Facilities and events are pages of the municipalities' sites.", " Le strutture e gli eventi sono pagine dei siti dei comuni.") : "")
        : L.T("Transport, waste and the other local services were searched by hand, in a few municipalities only.",
            "Trasporti, rifiuti e gli altri servizi locali sono stati cercati a mano, solo in pochi comuni.");

    /// <summary>One timetable, among the sources of a municipality.</summary>
    public static DataSource AsSource(Source source, DateOnly today)
    {
        var links = new List<SourceLink> { new("file", source.Feed.Address) };
        if (source.Feed.LandingPage is { } page && DirectLink.IsWeb(page))
        {
            links.Add(new SourceLink("page", page));
        }

        var until = source.Feed.ValidUntil?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return new DataSource("GTFS", "timetable", source.Feed.Publisher, source.IsExpired(today) ? "expired" : "ok",
            $"{Num(source.Service.StopCount)} {L.T("stops", "fermate")} · {Num(source.Service.RouteCount)} {L.T("lines", "linee")}{(until is null ? "" : $" · {L.T("valid until", "valido fino al")} {until}")}", links) { License = source.Feed.License };
    }

    /// <summary>The card of a municipality's page.</summary>
    public static void Card(StringBuilder b, SitePages.Inputs input, Reading reading)
    {
        if (!AreIndexed(input))
        {
            return;
        }

        b.Append($"<section class=\"card\" id=\"buses\"><h2>{L.T("Buses", "Autobus")}</h2>");
        if (reading.Buses.Count == 0)
        {
            // Something for people, found by a person: a PDF, a web page. It is a timetable, but not one to reuse.
            var dataset = reading.Score.Datasets.FirstOrDefault(d => d.Id == Dataset);
            var record = input.Repository?.Municipalities.FirstOrDefault(m => m.Info.IstatCode == reading.Score.IstatCode)?.Datasets.GetValueOrDefault(Dataset);
            if (dataset?.Status == "published" && DirectLink.Of(record, input.State) is { } link)
            {
                b.Append($"<p>{L.T("There is a timetable for people", "C'è un orario per le persone")}: <a href=\"{E(link.Url)}\" target=\"_blank\" rel=\"noopener noreferrer\">{E(link.Format is null ? L.T("open it", "aprilo") : Reading.Format(link.Format))}</a>. {L.T("No official timetable as data (GTFS) was found.", "Non si è trovato un orario ufficiale come dato (GTFS).")}</p></section>");
                return;
            }

            b.Append($"<p class=\"empty\">{L.T("No official timetable found. It does not mean that there are no buses: many operators do not publish their timetables as data, or do not let programs read them.", "Nessun orario ufficiale trovato. Non vuol dire che non ci siano autobus: molte aziende non pubblicano gli orari come dati, o non li lasciano leggere ai programmi.")}</p></section>");
            return;
        }

        b.Append($"<p class=\"note\">{L.T("Official timetables with stops in this municipality.", "Gli orari ufficiali con fermate in questo comune.")}");
        if (reading.Buses.Count > 1)
        {
            b.Append(' ').Append(L.T("The same stop can be in more than one: do not add them up.", "La stessa fermata può essere in più di uno: non vanno sommati."));
        }

        b.Append("</p><ul class=\"buses\">");
        foreach (var source in reading.Buses)
        {
            Row(b, source, input.Scores.ReferenceDate);
        }

        b.Append("</ul></section>");
    }

    private static void Row(StringBuilder b, Source source, DateOnly today)
    {
        var (feed, service) = source;
        b.Append($"<li><p>{L.T("Published by", "Pubblicato da")} <b>{E(feed.Publisher)}</b>");
        if (source.IsExpired(today))
        {
            b.Append(CultureInfo.InvariantCulture, $" <span class=\"badge st-missing\">{L.T("expired on", "scaduto il")} {feed.ValidUntil:yyyy-MM-dd}</span>");
        }
        else if (feed.ValidUntil is not null)
        {
            b.Append(CultureInfo.InvariantCulture, $" <span class=\"badge st-published\">{L.T("valid until", "valido fino al")} {feed.ValidUntil:yyyy-MM-dd}</span>");
        }

        var passing = service.RouteCount - service.LocalRouteCount;
        var lines = (service.LocalRouteCount, passing) switch
        {
            (0, _) => L.T("all pass through to other municipalities", "tutte di passaggio, verso altri comuni"),
            (_, 0) => L.T("all inside the municipality", "tutte dentro il comune"),
            _ => L.T($"{Num(service.LocalRouteCount)} inside the municipality, {Num(passing)} passing through", $"{Num(service.LocalRouteCount)} dentro il comune, {Num(passing)} di passaggio"),
        };
        b.Append($"</p><p><b>{Num(service.StopCount)}</b> {(service.StopCount == 1 ? L.T("stop", "fermata") : L.T("stops", "fermate"))} · <b>{Num(service.RouteCount)}</b> {(service.RouteCount == 1 ? L.T("line", "linea") : L.T("lines", "linee"))}{(service.RouteCount == 1 ? "" : $" ({lines})")}</p><p>");

        var links = new List<string>();
        if (DirectLink.IsWeb(feed.Address))
        {
            links.Add($"<a href=\"{E(feed.Address)}\" target=\"_blank\" rel=\"noopener noreferrer\">{L.T("Official file (GTFS)", "File ufficiale (GTFS)")}</a>");
        }

        if (feed.LandingPage is { } page && DirectLink.IsWeb(page))
        {
            links.Add($"<a href=\"{E(page)}\" target=\"_blank\" rel=\"noopener noreferrer\">{L.T("Its page", "La sua pagina")}</a>");
        }

        links.Add($"<small class=\"sub\">{L.T("license", "licenza")}: {E(feed.License ?? L.T("not stated", "non indicata"))}</small>");
        if (feed.ReadAt is { } read)
        {
            links.Add(string.Create(CultureInfo.InvariantCulture, $"<small class=\"sub\">{L.T("read on", "letto il")} {read:yyyy-MM-dd}</small>"));
        }

        b.Append(string.Join(" · ", links)).Append("</p>");
        if (feed.Problem is not null)
        {
            var reason = feed.Reason is null ? "" : $" ({ReasonsPage.ReasonLabel(Util.Reasons.Parse(feed.Reason))})";
            b.Append($"<p class=\"note bad\">{E(L.T($"The last attempt to read it failed{reason}: these are the figures of the last good reading.", $"L'ultimo tentativo di leggerlo non è riuscito{reason}: questi sono i numeri dell'ultima lettura buona."))}</p>");
        }

        LiveBuses.Append(b, source.Live);
        b.Append("</li>");
    }

    private static string Num(int value) => L.N(value, "#,0");

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
