using System.Globalization;
using System.Net;
using System.Text;
using ItalianOpenData.National;
using ItalianOpenData.Scoring;

namespace ItalianOpenData.Site;

/// <summary>
/// What the national lists say of a municipality (docs/STORAGE.md, "National lists"): how many pharmacies and schools it
/// has, who says so, of which day, and where the list is. They speak of the municipalities closed to programs, too.
/// </summary>
public static class NationalLists
{
    /// <summary>One list, and what it has in one municipality.</summary>
    public sealed record Source(NationalSourceState List, IReadOnlyList<NationalCount> Counts);

    /// <summary>The lists of every municipality, and the datasets for which finding nothing is an answer.</summary>
    public sealed class Answers
    {
        private readonly ILookup<string, Source> _sources;
        private readonly HashSet<string> _complete;
        private readonly HashSet<(string Istat, string Dataset)> _none;
        private readonly bool _electric;

        public Answers(NationalFile? national)
        {
            var lists = national?.Sources ?? [];
            _sources = lists
                .SelectMany(s => s.Municipalities.Where(c => c.Code is null || c.Count > 0).GroupBy(c => c.IstatCode, StringComparer.Ordinal).Select(g => (Istat: g.Key, Source: new Source(s, g.OrderBy(c => Array.IndexOf(Kinds, c.Kind)).ToList()))))
                .OrderBy(s => s.Source.List.Dataset, StringComparer.Ordinal).ThenByDescending(s => s.Source.Counts.Sum(c => c.Count)).ThenBy(s => s.Source.List.Id, StringComparer.Ordinal)
                .ToLookup(s => s.Istat, s => s.Source, StringComparer.Ordinal);
            _electric = lists.Exists(s => s is { Dataset: Electric, ReadAt: not null });
            _none = lists.SelectMany(s => s.Municipalities.Where(c => c is { Code: not null, ReadAt: not null, Count: 0 }).Select(c => (c.IstatCode, s.Dataset))).ToHashSet();
            _complete = lists.Where(s => !IsByPage(s)).GroupBy(s => s.Dataset, StringComparer.Ordinal).Where(g => g.Key is not (Traffic or Electric or WasteCalendars.Dataset) && g.All(s => s is { ReadAt: not null, Region: null })).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        }

        /// <summary>Whether a municipality that is in no list about this dataset has none of it: when they were all read, or its own page says so.</summary>
        public bool SaysNone(string istatCode, string dataset) => _none.Contains((istatCode, dataset)) || (_complete.Contains(dataset) && !BornFromAnother.Contains(istatCode));

        /// <summary>Whether we have read a list of this that covers all of Italy, but only some of the networks.</summary>
        public bool LeavesOpen(string dataset) => dataset == Electric && _electric;

        public IReadOnlyList<Source> Of(string istatCode) => _sources[istatCode].ToList();
    }

    // For what a list has once for each municipality: whose the figures are (NationalCount).
    private const string Own = "own";
    private const string Group = "group";
    private const string Former = "former";

    /// <summary>How many years have a report, on the publisher's page of the municipality (<see cref="MunicipalityPages"/>).</summary>
    private const string Report = MunicipalityPages.Kind;

    private const string Residents = "residents";
    private const string Employees = "employees";

    /// <summary>The municipality voted: the results of each day are in a file, with those of all who voted then.</summary>
    private const string Vote = "vote";

    /// <summary>The dataset of the annual accounts of the staff: a body that is not there can have sent nothing.</summary>
    internal const string StaffAccounts = "C12";

    /// <summary>The dataset of the contracts: only the large ones are in the tender journal.</summary>
    private const string Contracts = "C05";

    /// <summary>Parking and traffic zones: a list has only the zones with cameras, so not being there leaves the question open.</summary>
    private const string Traffic = "B05";

    private const string Wifi = "B08";

    /// <summary>Charging stations: a list has only the networks that publish theirs, so not being there leaves the question open.</summary>
    private const string Electric = "C14";

    /// <summary>Whether a municipality that is not in the national list has the thing all the same: every one has employees and contracts.</summary>
    internal static bool NoneIsNotAll(string dataset) => dataset is StaffAccounts or Contracts;

    /// <summary>The list with the days of the municipal elections.</summary>
    private const string MunicipalVotes = "votes-municipal";

    /// <summary>Aosta Valley, Trentino-Alto Adige, Friuli-Venezia Giulia, Sicily: the region runs the municipal elections, and the ministry's archive does not have them.</summary>
    private static readonly string[] WithTheirOwnElections = ["Valle d'Aosta", "Trentino-Alto Adige", "Friuli-Venezia Giulia", "Sicilia"];

    private static readonly string[] Zones = [.. "1234".Select(z => NationalReaders.SeismicZone + z)];

    private static readonly string[] Kinds = ["pharmacy", "dispensary", "nursery", "primary", "lower_secondary", "upper_secondary", Residents, Employees, "project_paid", "project_running", "fuel_station", "motorway_fuel_station", NationalReaders.Charging, TenderNotices.Call, TenderNotices.Award, "market", "market_undated", NationalReaders.HotspotWorking, "hotspot_faulty", "hotspot_unknown", "defibrillator_always", "defibrillator", NationalReaders.Parking, NationalReaders.TrafficCameras, NationalReaders.Hospital, NationalReaders.Clinic, NationalReaders.Taxpayer, NationalReaders.Coverage, .. Zones, Own, Group, Former, Vote, Report, .. WasteCalendars.SectionKinds];

    /// <summary>The provinces of Trento and Bolzano: their nursery schools are in no list of the ministry.</summary>
    private static readonly string[] WithoutNurseries = ["021", "022"];

    /// <summary>
    /// Born from a part of another municipality (Mappano, Misiliscemi): a list can still count what they have
    /// with the municipality they left, so finding nothing is not an answer.
    /// </summary>
    private static readonly string[] BornFromAnother = ["001316", "081025"];

    public static bool AreIndexed(SitePages.Inputs input) => input.National is { Sources.Count: > 0 };

    /// <summary>Where the list leads for this municipality: its own page there, when it has one; otherwise the page of the list that has most here.</summary>
    public static DirectLink? Link(Reading reading, string dataset)
    {
        var source = reading.National.Where(s => s.List.Dataset == dataset && IsTheData(s) && DirectLink.IsWeb(s.List.LandingPage)).MaxBy(s => s.Counts[0].Edition ?? DateOnly.MinValue); // the first, but for the votes
        if (source is { List: var votes } && IsVote(source))
        {
            return new DirectLink(votes.LandingPage, Date(source)[..4], null);
        }

        return source is null ? null : new DirectLink(OwnPage(source, reading.Score) ?? source.List.LandingPage, IsPerMunicipality(source) && !HasNoYear(source) ? Date(source) : null, null);
    }

    /// <summary>The publisher's page of this municipality; null when there is none, or when the publisher still knows it as the ones it was born from.</summary>
    public static string? OwnPage(Source source, MunicipalityScore m)
    {
        var region = Array.FindIndex(NationalPlaces.Regions, r => m.Region.StartsWith(r, StringComparison.OrdinalIgnoreCase)) + 1;
        return region == 0 || source.List.MunicipalityPage is not { } page || source.Counts.All(c => c.Kind == Former) || (source.Counts[0].Code is null && page.Contains(NationalPages.CodeMark, StringComparison.Ordinal))
            ? null
            : page.Replace("{region}", region.ToString("00", CultureInfo.InvariantCulture), StringComparison.Ordinal).Replace("{istat}", m.IstatCode, StringComparison.Ordinal)
                .Replace("{istat_number}", m.IstatCode.TrimStart('0'), StringComparison.Ordinal).Replace(NationalPages.CodeMark, source.Counts[0].Code, StringComparison.Ordinal) is var url && DirectLink.IsWeb(url) ? IsTheData(source) ? url : url.Split('#')[0] : null;
    }

    /// <summary>The other parts of a company's page of a municipality: the recycling centre, as a place of it, and the notices.</summary>
    internal static IEnumerable<SourceLink> Sections(Source source, string own) => source.Counts
        .Where(c => c.Code is not null && WasteCalendars.SectionKinds.Contains(c.Kind))
        .Select(c => (c.Kind, Url: own.Split('#')[0] + c.Code))
        .Select(s => s.Kind == WasteCalendars.RecyclingCentre ? new SourceLink("place", s.Url) { Place = (s.Kind, ServiceLists.PlaceName(s.Kind), null) } : new SourceLink("notices", s.Url));

    /// <summary>The residents by the official count, and the year it is of; null when we did not read it.</summary>
    public static (int People, int Year)? ResidentsOf(Reading reading) =>
        reading.National.Where(s => s.List.DataDate is not null).SelectMany(s => s.Counts, (s, c) => (c.Kind, c.Count, s.List.DataDate!.Value.Year)).Where(c => c.Kind == Residents).Select(c => ((int, int)?)(c.Count, c.Year)).FirstOrDefault();

    private static bool IsVote(Source source) => source.Counts[0].Kind == Vote;

    private static bool IsCalendar(Source source) => source.Counts[0].Kind == WasteCalendars.Kind;

    /// <summary>Whether the list leads to the data: the page of a waste company with no calendar is worth a link, and no more.</summary>
    public static bool IsTheData(Source source) => source.Counts[0].Kind != WasteCalendars.ServicePage;

    /// <summary>What the list is about, here.</summary>
    internal static string TitleOf(Source source) => !IsTheData(source) ? source.Counts[0].ReadAt is null ? L.T("Waste collection", "Raccolta dei rifiuti") : L.T("Waste collection, with no calendar", "Raccolta dei rifiuti, senza calendario") : L.It ? source.List.TitleIt ?? source.List.Title : source.List.Title;

    /// <summary>Whether what the list has here was good for a year that is over.</summary>
    public static bool IsOver(Source source, DateOnly today) => IsCalendar(source) && WasteCalendars.IsOver(source.Counts[0], today);

    /// <summary>The file of the list: for a vote, the one of the last day this municipality is in.</summary>
    public static string FileOf(Source source) => source.Counts[0].Edition is { } day ? source.List.AddressOf(day) : source.List.Address;

    private static bool IsPerMunicipality(Source source) => source.Counts[0].Kind is Own or Group or Former or Report or WasteCalendars.Kind or WasteCalendars.ServicePage or NationalReaders.TrafficCameras or NationalReaders.Coverage || Zone(source) is not null;

    /// <summary>The earthquake zones, from 1 to 4; none when the list is not of them.</summary>
    private static List<int> ZonesOf(Source source) => source.Counts[0].Kind.StartsWith(NationalReaders.SeismicZone, StringComparison.Ordinal) ? source.Counts.Select(c => c.Kind[^1] - '0').ToList() : [];

    /// <summary>"zone 2", or "zone 2-3" for a municipality in two; null when the list is not of the earthquake zones.</summary>
    private static string? Zone(Source source) => ZonesOf(source) is { Count: > 0 } zones ? $"{L.T("zone", "zona")} {string.Join('-', zones)}" : null;

    /// <summary>A calendar whose page does not say the year: the day we read it is not the one it is of.</summary>
    private static bool HasNoYear(Source source) => (IsCalendar(source) || !IsTheData(source)) && source.Counts[0].Edition is null;

    /// <summary>Read page by page: a municipality can be still to read.</summary>
    private static bool IsByPage(NationalSourceState list) => HasNoFile(list) && list.Municipalities.Exists(c => c.Kind == Report);

    /// <summary>There are only pages, or a search: the address is not a file for a person.</summary>
    private static bool HasNoFile(NationalSourceState list) => list.Dataset == WasteCalendars.Dataset || (list.MunicipalityPage?.Contains(NationalPages.CodeMark, StringComparison.Ordinal) ?? false);

    /// <summary>Whether a list of one region, or of one autonomous province, is about this municipality.</summary>
    private static bool IsAbout(NationalSourceState list, MunicipalityScore m) => list.Region is { } area && (m.Region.StartsWith(area, StringComparison.OrdinalIgnoreCase) || (OfProvince(list) && m.Province.StartsWith(area, StringComparison.OrdinalIgnoreCase)));

    private static bool OfProvince(NationalSourceState list) => NationalPlaces.AutonomousProvinces.Contains(list.Region);

    /// <summary>The day of the data, or the year when they are of a whole one; the day we read them, when the publisher gives none.</summary>
    private static string Date(Source source) => source.Counts[0] is { Kind: Report or WasteCalendars.Kind, Edition: { } last } ? last.Year.ToString(CultureInfo.InvariantCulture)
        : source.Counts[0].Edition is { } vote ? vote.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        : source.List.DataDate is { Month: 12, Day: 31 } end && (IsPerMunicipality(source) || source.Counts[0].Kind is Employees or NationalReaders.Taxpayer)
        ? end.Year.ToString(CultureInfo.InvariantCulture) : string.Create(CultureInfo.InvariantCulture, $"{source.List.DataDate ?? (source.List.ReadAt is { } read ? DateOnly.FromDateTime(read.UtcDateTime) : null):yyyy-MM-dd}");

    /// <summary>The names of the publishers in a word or two, by the start of the id of their lists.</summary>
    private static readonly (string Start, string En, string It)[] ShortNames =
    [
        ("pharmacies", "Health", "Salute"), ("schools", "Education", "Istruzione"), ("waste", "ISPRA", "ISPRA"), ("votes", "Interior", "Interno"), ("population", "ISTAT", "ISTAT"),
        ("staff-accounts", "Treasury", "Ragioneria"), ("digital-projects", "PA digitale", "PA digitale"), ("fuel-stations", "MIMIT", "MIMIT"), ("eu-tenders", "TED", "TED"), ("traffic-zones", "MIT", "MIT"),
        ("markets", "Region", "Regione"), ("wifi", "Region", "Regione"), ("defibrillators", "Province", "Provincia"), ("parking", "Open Data Hub", "Open Data Hub"), ("charging", "Open Data Hub", "Open Data Hub"), ("traffic-fines", "Interior", "Interno"),
        ("incomes", "MEF", "MEF"), ("seismic-zones", "Civil Protection", "Protezione Civile"), ("hospitals", "Health", "Salute"), ("broadband", "AGCOM", "AGCOM"),
    ];

    /// <summary>The publisher of a list, for a label; as the catalog calls it, when it has no short name.</summary>
    internal static string ShortName(string id, string publisher) =>
        ShortNames.FirstOrDefault(n => id.StartsWith(n.Start, StringComparison.Ordinal)) is { Start: not null } known ? L.T(known.En, known.It) : publisher.Split(" - ")[0];

    /// <summary>The lists that have something about a dataset: of the votes, the last first; otherwise what can be counted.</summary>
    public static IEnumerable<Source> Of(Reading reading, string dataset) =>
        reading.National.Where(s => s.List.Dataset == dataset && DirectLink.IsWeb(s.List.LandingPage)).OrderByDescending(s => IsVote(s) ? s.Counts[0].Edition : null).ThenBy(IsPerMunicipality);

    /// <summary>One list, among the sources of a municipality.</summary>
    public static DataSource AsSource(Source source, MunicipalityScore m, DateOnly today)
    {
        var (list, vote) = (source.List, IsVote(source));
        var links = new List<SourceLink>();
        if (OwnPage(source, m) is { } own)
        {
            links.Add(new SourceLink("page", own));
            links.AddRange(Sections(source, own));
        }

        links.Add(new SourceLink("list", list.LandingPage));
        if (DirectLink.IsWeb(FileOf(source)) && !HasNoFile(list))
        {
            links.Add(new SourceLink(source.Counts[0].Kind is NationalReaders.Parking or NationalReaders.Charging ? "live" : "file", FileOf(source)));
        }

        var counted = !vote && !IsPerMunicipality(source);
        var title = TitleOf(source);
        return new DataSource(ShortName(list.Id, list.Publisher), "list", list.Publisher, IsOver(source, today) ? "expired" : "ok",
            counted ? $"{title}: {string.Join(" · ", source.Counts.Select(c => $"{Num(c.Count)} {Kind(c.Kind, c.Count)}"))}" : source.Counts.Any(c => c.Kind == Group) ? $"{title}, {L.T("figures of several municipalities together", "dati di più comuni insieme")}" : Zone(source) is { } zone ? $"{title}: {zone}" : title, links)
        {
            Count = counted ? source.Counts.Where(c => c.Kind is not ("hotspot_faulty" or "hotspot_unknown")).Sum(c => c.Count) : null,
            Period = HasNoYear(source) ? null : Date(source),
            Word = source.Counts[0].Kind == NationalReaders.TrafficCameras ? L.T("cameras", "telecamere") : vote || source.Counts[0].Kind is NationalReaders.Taxpayer or NationalReaders.Coverage ? Date(source)[..4] : Zone(source),
            License = list.License,
            Zones = ZonesOf(source),
        };
    }

    /// <summary>How many there are, for a row; nothing when the dataset is not in a national list, or when it is not something to count.</summary>
    public static string? Count(Reading reading, string dataset) =>
        dataset == Traffic && reading.National.Where(s => s.List.Dataset == dataset).SelectMany(s => s.Counts).OrderBy(c => Array.IndexOf(Kinds, c.Kind)).ToList() is { Count: > 0 } traffic
            ? string.Join(" · ", traffic.Select(c => c.Kind == NationalReaders.Parking ? $"{Num(c.Count)} {L.T("parking", c.Count == 1 ? "parcheggio" : "parcheggi")}" : L.T("zone with cameras", "ZTL con telecamere"))) :
        dataset == Wifi && reading.National.Where(s => s.List.Dataset == dataset).ToList() is { Count: > 0 } hotspots ? Working(hotspots.Sum(s => s.Counts.Where(c => c.Kind == NationalReaders.HotspotWorking).Sum(c => c.Count))) :
        reading.National.Where(s => s.List.Dataset == dataset && !IsPerMunicipality(s) && !IsVote(s)).Sum(s => s.Counts.Sum(c => c.Count)) is > 0 and var count ? Num(count) : null;

    /// <summary>Of the hotspots, a row says only how many work.</summary>
    private static string Working(int count) => $"{Num(count)} {Kind(NationalReaders.HotspotWorking, count)}";

    /// <summary>The card of a municipality's page.</summary>
    public static void Card(StringBuilder b, SitePages.Inputs input, Reading reading)
    {
        if (!AreIndexed(input))
        {
            return;
        }

        b.Append($"<section class=\"card\" id=\"national\"><h2>{L.T("From the national and regional lists", "Dagli elenchi nazionali e regionali")}</h2>");
        b.Append($"<p class=\"note\">{L.T("What ministries, national bodies, regions and the companies that collect the waste publish about this municipality. We lead to the official data.", "Che cosa pubblicano i ministeri, gli enti nazionali, le Regioni e i gestori dei rifiuti su questo comune. Noi portiamo ai dati ufficiali.")}</p>");
        foreach (var (place, d) in reading.Score.Datasets.Index())
        {
            var own = reading.National.Where(s => s.List.Dataset == d.Id).ToList();
            if (own.Count == 0 && (d.Id == WasteCalendars.Dataset || !input.National!.Sources.Exists(s => s.Dataset == d.Id && s.ReadAt is not null)))
            {
                continue;
            }

            b.Append($"<h3>{E(DatasetNames.Short(d))}</h3>");
            if (own.Count == 0)
            {
                var regional = input.National!.Sources.Where(s => s.Dataset == d.Id).ToList() is var lists && lists.TrueForAll(s => s.Region is not null);
                b.Append($"<p class=\"empty\">{(d.Id == Traffic
                    ? L.T("It is not among the municipalities allowed to watch a limited traffic zone with cameras. It can have one watched by its police.", "Non è fra i comuni autorizzati a controllare una ZTL con le telecamere. Può averne una controllata dai vigili.")
                    : d.Id == Electric
                    ? L.T("None of the networks we can read has one here. The other networks can: the national map has them all, but gives programs no file.", "Nessuna delle reti che possiamo leggere ne ha una qui. Possono averne le altre: le ha tutte la mappa nazionale, che però non offre un file ai programmi.")
                    : regional && !lists.Exists(s => IsAbout(s, reading.Score))
                    ? L.T("We have no list for this area yet.", "Per questa zona non abbiamo ancora un elenco.")
                    : regional
                    ? OfProvince(lists[0])
                    ? L.T("The list of the province has none in this municipality.", "L'elenco della Provincia autonoma non ne ha in questo comune.")
                    : L.T("The list of the region has none in this municipality.", "L'elenco della Regione non ne ha in questo comune.")
                    : reading.States[place] == DatasetState.NoneListed ? d.Id == StaffAccounts
                    ? L.T("The accounts have no permanent employees of this municipality: they can be with a union of municipalities, or the figures were not sent.", "Il conto annuale non riporta dipendenti a tempo indeterminato di questo comune: possono essere nell'unione di comuni, o i dati non sono stati inviati.")
                    : d.Id == Contracts
                    ? L.T("No notice above the European thresholds in the last year. Smaller contracts are with ANAC, whose data do not open to programs like ours.", "Nessun avviso sopra le soglie europee nell'ultimo anno. I contratti più piccoli li ha l'ANAC, i cui dati non si aprono a programmi come il nostro.")
                    : L.T("The national list has none in this municipality.", "L'elenco nazionale non ne ha in questo comune.")
                    : BornFromAnother.Contains(reading.Score.IstatCode) ? L.T("The national list has none under this name: it may still count them in the municipality this one was born from.", "L'elenco nazionale non ne ha sotto questo nome: può contarle ancora nel comune da cui questo è nato.")
                    : L.T("We could not read all the lists yet.", "Non abbiamo ancora potuto leggere tutti gli elenchi."))}</p>");
            }
            else if (IsVote(own[0]))
            {
                Votes(b, own, reading.Score);
            }
            else
            {
                b.Append("<ul class=\"buses\">");
                foreach (var source in own)
                {
                    Row(b, source, reading.Score);
                }

                b.Append("</ul>");
            }

            if (own.Exists(s => s.Counts.Any(c => c.Kind == NationalReaders.Parking)))
            {
                b.Append($"<p class=\"note\">{L.T("The free places change every few minutes: the official file has them, any web page can read it, and we do not copy them.", "I posti liberi cambiano ogni pochi minuti: sono nel file ufficiale, che qualunque pagina web può leggere, e noi non li copiamo.")}</p>");
            }

            if (own.Exists(s => s.Counts.Any(c => c.Kind == NationalReaders.Charging)))
            {
                b.Append($"<p class=\"note\">{L.T("Only the networks that publish theirs (Neogy, Route220): there can be others. Which sockets are free is in the official file, as it is now; any web page can read it, and we do not copy it. Some are at hotels and other businesses: better ask before going.", "Solo le reti che le pubblicano (Neogy, Route220): possono essercene altre. Quali prese sono libere, in questo momento, è nel file ufficiale: qualunque pagina web può leggerlo, e noi non lo copiamo. Alcune sono presso alberghi e altre attività: meglio chiedere prima di andarci.")}</p>");
            }

            if (own.Exists(s => s.Counts.Any(c => c.Kind is "nursery" or "primary" or "lower_secondary" or "upper_secondary")))
            {
                b.Append($"<p class=\"note\">{L.T("Places counted level by level: a building with two levels counts twice. Schools inside hospitals and prisons are left out.", "Sedi contate grado per grado: un edificio con due gradi vale due. Sono escluse le scuole negli ospedali e nelle carceri.")}");
                b.Append(WithoutNurseries.Any(p => reading.Score.IstatCode.StartsWith(p, StringComparison.Ordinal))
                    ? $" {L.T("The ministry does not list the nursery schools run by this province.", "Il ministero non elenca le scuole dell'infanzia di questa provincia autonoma.")}" : "").Append("</p>");
            }
        }

        b.Append("</section>");
    }

    private static void Row(StringBuilder b, Source source, MunicipalityScore m)
    {
        var list = source.List;
        b.Append("<li><p>");
        var title = E(TitleOf(source));
        if (IsPerMunicipality(source))
        {
            var own = OwnPage(source, m);
            b.Append(own is null ? $"<b>{title}</b>" : $"<a href=\"{E(own)}\" target=\"_blank\" rel=\"noopener noreferrer\"><b>{title}</b></a>");
            b.Append(source.Counts.Any(c => c.Kind is Own or NationalReaders.TrafficCameras or WasteCalendars.ServicePage) || source.Counts[0] is { Kind: WasteCalendars.Kind, Count: 1 } ? ""
                : IsCalendar(source) ? $" <small class=\"sub\">{L.T($"{Num(source.Counts[0].Count)}, by zone or by user", $"{Num(source.Counts[0].Count)}, per zona o per utenza")}</small>"
                : Zone(source) is { } zone ? $": {zone}"
                : source.Counts[0] is { Kind: Report } reports ? $" <small class=\"sub\">{(reports.Count == 1 ? L.T("one year", "un anno") : L.T($"{Num(reports.Count)} years", $"{Num(reports.Count)} anni"))}</small>"
                : source.Counts.Any(c => c.Kind == Group) ? $" <small class=\"sub\">{L.T("figures of several municipalities together", "dati di più comuni insieme")}</small>"
                : $" <small class=\"sub\">{L.T("figures still under the municipality or municipalities it was before", "dati ancora sotto il comune o i comuni di prima")}</small>");
            foreach (var section in own is null ? [] : Sections(source, own))
            {
                b.Append($" · <a href=\"{E(section.Url)}\" target=\"_blank\" rel=\"noopener noreferrer\">{E(section.Place?.Text ?? L.T("Notices", "Avvisi"))}</a>");
            }
        }
        else
        {
            b.Append(source.Counts[0].Kind is "pharmacy" or "dispensary" or "fuel_station" or "motorway_fuel_station" or NationalReaders.Charging ? "" : $"{title}: ");
            b.Append(string.Join(" · ", source.Counts.Select(c => $"<b>{Num(c.Count)}</b> {E(Kind(c.Kind, c.Count))}")));
            b.Append(OwnPage(source, m) is { } own ? $" · <a href=\"{E(own)}\" target=\"_blank\" rel=\"noopener noreferrer\">{L.T("see them", "vedi quali")}</a>" : "");
        }

        b.Append(CultureInfo.InvariantCulture, $"</p><p>{E(list.Publisher)}, {(IsCalendar(source) && !HasNoYear(source) ? L.T("for", "per il") : list.DataDate is null || IsCalendar(source) ? L.T("read on", "letto il") : L.T("data of", "dati del"))} {Date(source)} · <a href=\"{E(list.LandingPage)}\" target=\"_blank\" rel=\"noopener noreferrer\">{(IsCalendar(source) || !IsTheData(source) ? L.T("The page of the company", "La pagina del gestore") : L.T("The official list", "L'elenco ufficiale"))}</a>");
        if (DirectLink.IsWeb(list.Address) && !HasNoFile(list))
        {
            var format = source.Counts[0].Kind is NationalReaders.Parking or NationalReaders.Charging ? "JSON" : Path.GetExtension(new Uri(list.Address).AbsolutePath).ToUpperInvariant() is (".ZIP" or ".PDF") and var known ? known[1..] : "CSV";
            b.Append($" · <a href=\"{E(list.Address)}\" rel=\"noopener noreferrer\">{(source.Counts[0].Kind == NationalReaders.Charging ? L.T("The file of these networks", "Il file di queste reti") : list.Region is null ? L.T("The file for all of Italy", "Il file di tutta Italia") : OfProvince(list) ? L.T("The file for all the province", "Il file di tutta la provincia") : L.T("The file for all the region", "Il file di tutta la regione"))} ({format})</a>");
        }

        b.Append($" · <small class=\"sub\">{L.T("license", "licenza")}: {E(list.License ?? L.T("not stated", "non indicata"))}</small></p>");
        Problem(b, list);
        b.Append("</li>");
    }

    /// <summary>The last vote of each kind, each with the file of its results.</summary>
    private static void Votes(StringBuilder b, List<Source> votes, MunicipalityScore m)
    {
        b.Append("<ul class=\"buses\"><li>");
        foreach (var source in votes.OrderByDescending(s => s.Counts[0].Edition).ThenBy(s => s.List.Id, StringComparer.Ordinal))
        {
            var title = E(L.It ? source.List.TitleIt ?? source.List.Title : source.List.Title);
            b.Append(DirectLink.IsWeb(FileOf(source)) ? $"<p><a href=\"{E(FileOf(source))}\" rel=\"noopener noreferrer\"><b>{title}</b></a> · {Date(source)}</p>" : $"<p><b>{title}</b> · {Date(source)}</p>");
        }

        var list = votes[0].List;
        b.Append($"<p>{E(list.Publisher)} · <a href=\"{E(list.LandingPage)}\" target=\"_blank\" rel=\"noopener noreferrer\">{L.T("The archive of the elections", "L'archivio delle elezioni")}</a> · <small class=\"sub\">{L.T("license", "licenza")}: {E(list.License ?? L.T("not stated", "non indicata"))}</small></p>");
        votes.ForEach(s => Problem(b, s.List));
        b.Append("</li></ul><p class=\"note\">");
        b.Append(L.T("The latest in the ministry's archive. Each file (ZIP) has the results of every municipality that voted that day.", "Le più recenti nell'archivio del ministero. Ogni file (ZIP) ha i risultati di tutti i comuni che hanno votato quel giorno."));
        b.Append(!votes.Exists(s => s.List.Id == MunicipalVotes) && WithTheirOwnElections.Any(r => m.Region.StartsWith(r, StringComparison.OrdinalIgnoreCase))
            ? L.T(" In this region the municipal elections are run by the region or the province, and the archive does not have them.", " In questa regione le elezioni comunali le organizza la Regione o la Provincia autonoma, e l'archivio non le ha.") : "");
        b.Append("</p>");
    }

    private static void Problem(StringBuilder b, NationalSourceState list)
    {
        if (list.Problem is not null)
        {
            var reason = list.Reason is null ? "" : $" ({ReasonsPage.ReasonLabel(Util.Reasons.Parse(list.Reason))})";
            b.Append($"<p class=\"note bad\">{E(L.T($"The last attempt to read it failed{reason}: these are the figures of the last good reading.", $"L'ultimo tentativo di leggerlo non è riuscito{reason}: questi sono i numeri dell'ultima lettura buona."))}</p>");
        }
    }

    private static string Kind(string kind, int count) => (kind, count == 1) switch
    {
        ("pharmacy", true) => L.T("pharmacy", "farmacia"),
        ("pharmacy", _) => L.T("pharmacies", "farmacie"),
        ("dispensary", true) => L.T("dispensary", "dispensario"),
        ("dispensary", _) => L.T("dispensaries", "dispensari"),
        (Residents, true) => L.T("resident", "abitante"),
        (Residents, _) => L.T("residents", "abitanti"),
        (Employees, true) => L.T("permanent employee", "dipendente a tempo indeterminato"),
        (Employees, _) => L.T("permanent employees", "dipendenti a tempo indeterminato"),
        ("project_paid", _) => L.T("finished and paid", count == 1 ? "concluso e pagato" : "conclusi e pagati"),
        ("project_running", _) => L.T("funded, not paid yet", count == 1 ? "finanziato, non ancora pagato" : "finanziati, non ancora pagati"),
        ("fuel_station", true) => L.T("fuel station", "distributore"),
        ("fuel_station", _) => L.T("fuel stations", "distributori"),
        ("motorway_fuel_station", _) => L.T("on the motorway", "in autostrada"),
        (TenderNotices.Call, true) => L.T("call for tenders", "bando"),
        (TenderNotices.Call, _) => L.T("calls for tenders", "bandi"),
        (TenderNotices.Award, true) => L.T("result", "esito di gara"),
        (TenderNotices.Award, _) => L.T("results", "esiti di gara"),
        ("market", _) => L.T("with day and hours", "con giorno e orari"),
        ("market_undated", _) => L.T("with no day given", "senza giorno indicato"),
        (NationalReaders.HotspotWorking, _) => L.T("working", count == 1 ? "funzionante" : "funzionanti"),
        ("hotspot_faulty", _) => L.T("with problems", "con problemi"),
        ("hotspot_unknown", _) => L.T("not known if working", "di stato non noto"),
        (NationalReaders.Charging, true) => L.T("charging station that tells its free sockets", "stazione di ricarica che dice quante prese libere ha"),
        (NationalReaders.Charging, _) => L.T("charging stations that tell their free sockets", "stazioni di ricarica che dicono quante prese libere hanno"),
        (NationalReaders.Parking, true) => L.T("area that tells its free places", "area che dice quanti posti liberi ha"),
        (NationalReaders.Parking, _) => L.T("areas that tell their free places", "aree che dicono quanti posti liberi hanno"),
        ("defibrillator_always", _) => L.T("within reach at any hour", count == 1 ? "raggiungibile a ogni ora" : "raggiungibili a ogni ora"),
        ("defibrillator", _) => L.T("with no hours given", "senza orario indicato"),
        (NationalReaders.Hospital, true) => L.T("hospital", "ospedale"),
        (NationalReaders.Hospital, _) => L.T("hospitals", "ospedali"),
        (NationalReaders.Clinic, true) => L.T("accredited private clinic", "casa di cura accreditata"),
        (NationalReaders.Clinic, _) => L.T("accredited private clinics", "case di cura accreditate"),
        (NationalReaders.Taxpayer, true) => L.T("taxpayer", "contribuente"),
        (NationalReaders.Taxpayer, _) => L.T("taxpayers", "contribuenti"),
        ("nursery", _) => L.T("nursery", "dell'infanzia"),
        ("primary", true) => L.T("primary", "primaria"),
        ("primary", _) => L.T("primary", "primarie"),
        ("lower_secondary", true) => L.T("lower secondary", "media"),
        ("lower_secondary", _) => L.T("lower secondary", "medie"),
        ("upper_secondary", true) => L.T("upper secondary", "superiore"),
        ("upper_secondary", _) => L.T("upper secondary", "superiori"),
        _ => kind.Replace('_', ' '),
    };

    private static string Num(int value) => L.N(value, "#,0");

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
