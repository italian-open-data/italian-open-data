using ItalianOpenData.National;
using ItalianOpenData.Scoring;
using ItalianOpenData.Services;
using ItalianOpenData.Survey;
using ItalianOpenData.Util;

namespace ItalianOpenData.Site;

/// <summary>How the reading of a municipality ended, over the datasets every municipality must publish (category A).</summary>
public enum ReadingGroup
{
    /// <summary>Every mandatory dataset has a sure answer: found, or its section is empty.</summary>
    Full,

    /// <summary>Read, but for some datasets we do not know yet.</summary>
    Partial,

    /// <summary>Read, and at most <see cref="Reading.AlmostNothingAtMost"/> datasets found.</summary>
    AlmostNothing,

    /// <summary>The site or its transparency section does not let programs in.</summary>
    Blocked,

    /// <summary>The site does not answer, answers with an error or leads nowhere.</summary>
    NoAnswer,

    /// <summary>In the queue, or on a platform the tool cannot read yet.</summary>
    NotYetRead,
}

/// <summary>What is known of one dataset of a municipality. The letter is what the page of the municipalities carries.</summary>
public enum DatasetState
{
    /// <summary>Not searched yet.</summary>
    NotSearched = '-',

    /// <summary>At least one file opens.</summary>
    Available = 'o',

    /// <summary>Found, its files are still to be checked.</summary>
    Unchecked = 'w',

    /// <summary>Found, but no file opens.</summary>
    Closed = 'x',

    /// <summary>The official bus timetable is there, but its last day has passed.</summary>
    Expired = 'e',

    /// <summary>Its section is empty, or a person looked for it in vain.</summary>
    Missing = 'n',

    /// <summary>Found, but the titles do not say the period.</summary>
    NoPeriod = 'p',

    /// <summary>The section lists publications, none recognised as this dataset.</summary>
    NotRecognised = 'm',

    /// <summary>The page of the section could not be read.</summary>
    SectionUnreadable = 'r',

    /// <summary>No section with that name.</summary>
    SectionNotFound = 's',

    /// <summary>The site is closed: nobody could look.</summary>
    Unreadable = 'c',

    NotApplicable = '/',

    /// <summary>The national list was read, and has none in this municipality.</summary>
    NoneListed = '0',

    /// <summary>Its section is empty, and the data exist only if the case does: nobody can tell from outside whether something is missing.</summary>
    MayBeNone = 'v',

    /// <summary>Like <see cref="MayBeNone"/>: its section lists only what is too old to be kept.</summary>
    NothingRecent = 'z',

    /// <summary>Not in any of the official bus timetables, or of the live data, the index reads: there may be others.</summary>
    NotInTimetables = 'b',
}

/// <summary>Why something of a municipality could not be read, and who must act. The key is stable, for filters and links.</summary>
public sealed record ReadingReason(string Key, string Label, Remedy Remedy);

/// <summary>The outcome of the reading of one municipality: its group, the state of every dataset, the reasons.</summary>
public sealed class Reading
{
    /// <summary>Up to this many datasets found, a municipality read has "almost nothing".</summary>
    public const int AlmostNothingAtMost = 2;

    private const string Category = "A";

    private const string Queue = "queue";

    public required MunicipalityScore Score { get; init; }

    public required ReadingGroup Group { get; init; }

    /// <summary>The state of every dataset, in the order of <see cref="MunicipalityScore.Datasets"/>.</summary>
    public required IReadOnlyList<DatasetState> States { get; init; }

    /// <summary>The main reason first; empty when everything was read.</summary>
    public required IReadOnlyList<ReadingReason> Reasons { get; init; }

    /// <summary>Why the last attempt did not read the municipality; null when it did, or when nobody has tried yet.</summary>
    public ReadingReason? Obstacle { get; init; }

    /// <summary>The last time the tool tried: the transparency section if it got there, the survey otherwise.</summary>
    public DateTimeOffset? At { get; init; }

    /// <summary>
    /// The states again, whoever has the data: what any source has is available. Everything outside the page of the
    /// municipality counts with these, so that a new source enters the counts by itself; which source it is, only that page says.
    /// </summary>
    public IReadOnlyList<DatasetState> Seen { get => _seen ?? States; private set => _seen = value; }

    private IReadOnlyList<DatasetState>? _seen;

    /// <summary>The mandatory datasets that can be opened, whoever has them.</summary>
    public int MandatoryOpen => Mandatory.Count(s => s == DatasetState.Available);

    /// <summary>The mandatory datasets there could be, looked for or not: without those that may have nothing to publish.</summary>
    public int MandatoryTotal => Mandatory.Count();

    private IEnumerable<DatasetState> Mandatory => Score.Datasets.Index().Where(x => x.Item.Category == Category).Select(x => Seen[x.Index]).Where(s => !Themes.IsLeftOut(s));

    /// <summary>Datasets of category A found on its own site.</summary>
    public required int OnItsSite { get; init; }

    /// <summary>
    /// Datasets of category A that entered the catalog after the last reading: they are looked for at the next one. Until
    /// then they are not missing, but the municipality is not read in full either.
    /// </summary>
    public int Waiting { get; init; }

    /// <summary>Whether every mandatory dataset can be opened, whoever has it.</summary>
    public bool IsComplete => MandatoryTotal > 0 && MandatoryOpen == MandatoryTotal;

    /// <summary>
    /// Whether the municipality enters the rankings: a sure answer for every dataset of category A, every link checked
    /// and at least half of them open (docs/METHODOLOGY.md). Otherwise a low score would speak of our reading, or of a
    /// closed door, and not of what the municipality publishes.
    /// </summary>
    public required bool InRankings { get; init; }

    /// <summary>The official bus timetables with stops here, the ones still valid first.</summary>
    public IReadOnlyList<BusTimetables.Source> Buses { get; init; } = [];

    /// <summary>The national lists that have something here.</summary>
    public IReadOnlyList<NationalLists.Source> National { get; init; } = [];

    /// <summary>What the national portals have here, by the id of the portal: only those whose file was read.</summary>
    public IReadOnlyDictionary<string, PortalPage> Portals { get; init; } = new Dictionary<string, PortalPage>();

    /// <summary>The pages of services of its own site.</summary>
    public IReadOnlyList<ServicePage> Services { get; init; } = [];

    /// <summary>The page of its site for a dataset; null when nobody looked for one.</summary>
    public ServicePage? Service(string dataset) => Services.FirstOrDefault(p => p.Dataset == dataset);

    /// <summary>The best format of a dataset: GTFS when an official timetable is valid, whatever the municipality publishes.</summary>
    public string? BestFormat(DatasetScore d) => d.Id == BusTimetables.Dataset && _hasValidBuses ? "GTFS" : d.BestFormat;

    private bool _hasValidBuses;

    public double? CategoryScore => Score.Categories.GetValueOrDefault(Category);

    public static IReadOnlyDictionary<string, Reading> All(SitePages.Inputs input)
    {
        var surveys = (input.Survey?.Municipalities ?? []).GroupBy(e => e.IstatCode, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var discoveries = (input.Discoveries?.Municipalities ?? []).GroupBy(d => d.IstatCode, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var buses = BusTimetables.AreIndexed(input) ? BusTimetables.ByMunicipality(input.Transit, input.Scores.ReferenceDate, input.TimetablePages) : null;
        var national = new NationalLists.Answers(input.National);
        var onlyIfAny = (input.Repository?.Catalog.Datasets ?? []).Where(d => d.OnlyIfAny).Select(d => d.Id).ToHashSet(StringComparer.Ordinal);
        var services = (input.Services?.Pages ?? []).ToLookup(p => p.IstatCode, StringComparer.Ordinal);
        var portals = (input.PortalFigures?.Portals ?? []).SelectMany(p => p.Municipalities.Select(m => (p.Id, Page: m))).ToLookup(p => p.Page.IstatCode, StringComparer.Ordinal);
        return input.Scores.Municipalities.ToDictionary(
            m => m.IstatCode,
            m => See(Of(m, surveys.GetValueOrDefault(m.IstatCode), discoveries.GetValueOrDefault(m.IstatCode), input.State, buses?[m.IstatCode].ToList(), input.Scores.ReferenceDate, national, onlyIfAny, services[m.IstatCode].ToList(), LiveBuses.AreIndexed(input), portals[m.IstatCode].ToDictionary(p => p.Id, p => p.Page, StringComparer.Ordinal))),
            StringComparer.Ordinal);

        Reading See(Reading reading)
        {
            var portals = Site.Portals.Places(input.Portals, reading);
            if (portals.Count > 0)
            {
                reading.Seen = reading.States.Select((s, place) => portals.Contains(place) ? DatasetState.Available : s).ToList();
            }

            return reading;
        }
    }

    public static Reading Of(MunicipalityScore m, SurveyEntry? survey, Discovery.MunicipalityDiscovery? discovery, Checks.StateFile state, IReadOnlyList<BusTimetables.Source>? buses = null, DateOnly today = default, NationalLists.Answers? national = null, IReadOnlySet<string>? onlyIfAny = null, IReadOnlyList<ServicePage>? services = null, bool live = false, IReadOnlyDictionary<string, PortalPage>? portals = null)
    {
        var findings = (discovery?.Datasets ?? []).GroupBy(d => d.Dataset, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Outcome, StringComparer.Ordinal);
        var hasValidBuses = buses?.Any(s => !s.IsExpired(today)) ?? false;
        var lists = national?.Of(m.IstatCode) ?? [];
        var data = lists.Where(NationalLists.IsTheData).ToList();
        var states = m.Datasets.Select(d => data.Any(s => s.List.Dataset == d.Id && !NationalLists.IsOver(s, today)) ? DatasetState.Available
            : national?.SaysNone(m.IstatCode, d.Id) == true ? DatasetState.NoneListed
            : d.Id == BusTimetables.Dataset && buses is { Count: > 0 } && !d.AvailableAnywhere
            ? hasValidBuses ? DatasetState.Available : DatasetState.Expired
            : !d.AvailableAnywhere && ServiceLists.StateOf(services?.FirstOrDefault(p => p.Dataset == d.Id), today) is { } page && (page == DatasetState.Available || !data.Any(s => s.List.Dataset == d.Id)) ? page
            : data.Any(s => s.List.Dataset == d.Id) ? DatasetState.Expired
            : d.Id == LiveBuses.Dataset && live && !d.AvailableAnywhere ? LiveBuses.StateOf(buses ?? [])
            : StateOf(d, findings.GetValueOrDefault(d.Id), onlyIfAny?.Contains(d.Id) ?? false) is var state && state == DatasetState.NotSearched && ((d.Id == BusTimetables.Dataset && buses is not null) || national?.LeavesOpen(d.Id) == true) ? DatasetState.NotInTimetables
            : state == DatasetState.Unreadable && !IsLookedForOnSites(d) ? DatasetState.NotSearched // a closed site has nothing to do with it
            : state).ToList();
        var mayBeNone = m.Datasets.Index().Where(x => states[x.Index] is DatasetState.MayBeNone or DatasetState.NothingRecent).Select(x => x.Item.Id).ToHashSet(StringComparer.Ordinal);
        var all = m.Datasets.Where(d => d.Category == Category && d.Status != "not_applicable").ToList();
        var mandatory = findings.Count == 0 ? all : all.Where(d => d.Status != "to_verify" || d.RecordFile is not null || findings.ContainsKey(d.Id)).ToList();
        var found = mandatory.Count(d => d.Status == "published");

        // What a national body publishes for the municipality counts when it is there; when it is not, a union can have reported for it.
        var nationalOnly = m.Datasets.Index().Where(x => x.Item.Category == Category && x.Item.Status != "published" && (states[x.Index] == DatasetState.NoneListed || lists.Any(s => s.List.Dataset == x.Item.Id)))
            .Select(x => x.Item.Id).ToHashSet(StringComparer.Ordinal);
        var sure = mandatory.Count > 0 && mandatory.All(d => d.Status is "published" or "missing");
        var read = found > 0 || mandatory.Any(d => findings.ContainsKey(d.Id));

        var waiting = all.Count(d => !mandatory.Contains(d) && !nationalOnly.Contains(d.Id));

        // The attempt that went furthest speaks: the transparency section, otherwise the survey of the site.
        var attempt = discovery is not null ? discovery.Attempt() : survey?.Attempt();
        var reason = attempt?.Reason ?? Reason.Ok;
        var group = read
            ? found <= AlmostNothingAtMost ? ReadingGroup.AlmostNothing : sure && waiting == 0 ? ReadingGroup.Full : ReadingGroup.Partial
            : GroupOf(reason);

        var reasons = new List<ReadingReason>();
        if (reason != Reason.Ok)
        {
            reasons.Add(new ReadingReason(Util.Reasons.ToText(reason), ReasonsPage.ReasonLabel(reason), Util.Reasons.RemedyOf(reason, attempt!.Failures)));
        }
        else if (!read)
        {
            reasons.Add(new ReadingReason(Queue, L.T("in the queue", "in coda"), Remedy.OurWork));
        }

        var links = mandatory.Sum(d => d.LinksTotal);
        var working = mandatory.Sum(d => d.LinksWorking);
        var problems = mandatory.SelectMany(d => d.LinkProblems).ToList();
        var notChecked = problems.Count(p => p.Outcome == "not_checked");
        if (read)
        {
            // Files that do not open, when they are most of the ones checked.
            var failing = problems.Where(p => p.Outcome != "not_checked").ToList();
            if (failing.Count > 0 && failing.Count >= working)
            {
                var attempts = failing.Select(p => state.Urls.GetValueOrDefault(p.Url)?.Attempt()).OfType<Attempt>().Where(a => a.Reason != Reason.Ok).ToList();
                if (attempts.GroupBy(a => a.Reason).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).FirstOrDefault() is { } main)
                {
                    reasons.Add(new ReadingReason("files_" + Util.Reasons.ToText(main.Key), main.Key == Reason.Unreadable ? L.T("files cannot be read", "file illeggibili") : L.T("files: ", "file: ") + ReasonsPage.ReasonLabel(main.Key), Util.Reasons.RemedyOf(main.Key, main.Max(a => a.Failures))));
                }
            }

            if (!sure)
            {
                reasons.Add(new ReadingReason("unclear", L.T("sections not understood", "sezioni non capite"), Remedy.OurWork));
            }

            if (waiting > 0)
            {
                reasons.Add(new ReadingReason("new", L.T("new datasets still to look for", "dati nuovi ancora da cercare"), Remedy.OurWork));
            }

            if (notChecked > 0)
            {
                reasons.Add(new ReadingReason("unchecked", L.T("files still to check", "file ancora da controllare"), Remedy.Wait));
            }
        }

        return new Reading
        {
            Score = m,
            Group = group,
            States = states,
            Reasons = reasons,
            Obstacle = reason == Reason.Ok ? null : reasons[0],
            At = attempt?.At,
            Buses = buses ?? [],
            National = lists,
            Services = services ?? [],
            Portals = portals ?? new Dictionary<string, PortalPage>(),
            _hasValidBuses = hasValidBuses,
            OnItsSite = found,
            Waiting = waiting,
            InRankings = sure && waiting == 0 && links > 0 && notChecked == 0 && working * 2 >= links && m.Categories.GetValueOrDefault(Category) is not null,
        };
    }

    /// <summary>
    /// Why nobody has looked for a dataset of the transparency section: what stopped the last attempt, otherwise it is in
    /// the queue. Null for any other state, which says why by itself.
    /// </summary>
    public string? WhyNotSearched(int place) =>
        Score.Datasets[place].Category == Category && States[place] is DatasetState.NotSearched or DatasetState.Unreadable ? Obstacle?.Key ?? Queue : null;

    /// <summary>
    /// Whether the program looks for the dataset on the sites of the municipalities, so that waiting for the next reading helps.
    /// The others come from lists we have to find first, each for a part of Italy: Wi-Fi, defibrillators, markets, car parks.
    /// </summary>
    public static bool IsLookedForOnSites(DatasetScore d) =>
        d.Category == Category || d.Id is WasteCalendars.Dataset or ServicePageFinder.Places or ServicePageFinder.Events;

    /// <summary>Why there is nothing to open for a dataset of this municipality, in words.</summary>
    public string LabelOf(int place)
    {
        var (d, state) = (Score.Datasets[place], States[place]);
        return state != DatasetState.NotSearched ? Label(state)
            : !IsLookedForOnSites(d) ? NoSource
            : Obstacle?.Label ?? L.T("to look for at the next reading", "da cercare alla prossima lettura");
    }

    /// <summary>For what no reading will find, until we have a list that covers the place.</summary>
    public static string NoSource => L.T("no source for this area so far", "nessuna fonte per questa zona, finora");

    private static ReadingGroup GroupOf(Reason reason) => reason switch
    {
        Reason.RobotsTxt or Reason.AntiBot or Reason.Refused or Reason.RateLimited => ReadingGroup.Blocked,
        Reason.Ok or Reason.NoAdapter or Reason.UnknownPlatform => ReadingGroup.NotYetRead,
        _ => ReadingGroup.NoAnswer,
    };

    private static DatasetState StateOf(DatasetScore d, string? finding, bool onlyIfAny)
    {
        if (d.AvailableAnywhere)
        {
            return DatasetState.Available;
        }

        if (onlyIfAny && (d.Status is "missing" or "to_verify") && (finding is "section_empty" or "nothing_recent"))
        {
            return finding == "nothing_recent" ? DatasetState.NothingRecent : DatasetState.MayBeNone;
        }

        return d.Status switch
        {
            "published" => d.LinkProblems.Any(p => p.Outcome == "not_checked") ? DatasetState.Unchecked : DatasetState.Closed,
            "missing" => DatasetState.Missing,
            "not_applicable" => DatasetState.NotApplicable,
            _ => finding switch
            {
                "found" => DatasetState.NoPeriod,
                "section_empty" or "nothing_recent" => DatasetState.Missing,
                "no_matching_items" => DatasetState.NotRecognised,
                "section_unreadable" => DatasetState.SectionUnreadable,
                "section_not_found" => DatasetState.SectionNotFound,
                _ => d.Status == Scorer.Unreadable ? DatasetState.Unreadable : DatasetState.NotSearched,
            },
        };
    }

    /// <summary>Whether something of the municipality was read.</summary>
    public static bool IsRead(ReadingGroup group) => group is ReadingGroup.Full or ReadingGroup.Partial or ReadingGroup.AlmostNothing;

    /// <summary>A detected format in words a reader knows: "PDF" for PDF-TEXT, "web page" for HTML.</summary>
    public static string Format(string detected) =>
        detected.StartsWith("PDF", StringComparison.Ordinal) ? "PDF" : detected switch { "HTML" => L.T("web page", "pagina web"), "IMAGE" => L.T("image", "immagine"), _ => detected };

    public static string Key(ReadingGroup group) => Yaml.EnumText.ToSnake(group);

    /// <summary>What follows a count when some datasets entered the catalog after the last reading.</summary>
    public static string StillToLookFor(int waiting) => L.T($", {waiting} still to look for", $", {waiting} ancora da cercare");

    public static string Label(ReadingGroup group) => group switch
    {
        ReadingGroup.Full => L.T("Read in full", "Letti per intero"),
        ReadingGroup.Partial => L.T("Read in part", "Letti in parte"),
        ReadingGroup.AlmostNothing => L.T("Read, almost nothing there", "Letti, ma con quasi nulla"),
        ReadingGroup.Blocked => L.T("They block us", "Ci bloccano"),
        ReadingGroup.NoAnswer => L.T("No answer, or an error", "Non rispondono o danno errore"),
        _ => L.T("Not read yet", "Non ancora letti da noi"),
    };

    /// <summary>The label for a single municipality.</summary>
    public static string One(ReadingGroup group) => group switch
    {
        ReadingGroup.Full => L.T("read in full", "letto per intero"),
        ReadingGroup.Partial => L.T("read in part", "letto in parte"),
        ReadingGroup.AlmostNothing => L.T("almost nothing", "quasi nulla"),
        ReadingGroup.Blocked => L.T("blocks us", "ci blocca"),
        ReadingGroup.NoAnswer => L.T("no answer", "non risponde"),
        _ => L.T("not read yet", "non ancora letto"),
    };

    public static string Explain(ReadingGroup group) => group switch
    {
        ReadingGroup.Full => L.T("a sure answer, found or missing, for every mandatory dataset", "una risposta certa, trovato o mancante, per ogni dato obbligatorio"),
        ReadingGroup.Partial => L.T("for some of the mandatory datasets we do not know yet, or have not looked yet", "per alcuni dei dati obbligatori non lo sappiamo ancora, o non li abbiamo ancora cercati"),
        ReadingGroup.AlmostNothing => L.T("at most 2 datasets found; our reader may have missed some", "al massimo 2 dati trovati; al nostro lettore può essere sfuggito qualcosa"),
        ReadingGroup.Blocked => L.T("robots.txt, access denied, anti-bot page, too many requests", "robots.txt, accesso negato, pagina anti-bot, troppe richieste"),
        ReadingGroup.NoAnswer => L.T("the site does not answer our servers, or its address leads nowhere", "il sito non risponde ai nostri server, o l'indirizzo non porta a nulla"),
        _ => L.T("in the queue, or on a platform we cannot read yet", "in coda, o su una piattaforma che non sappiamo ancora leggere"),
    };

    public static string Label(DatasetState state) => state switch
    {
        DatasetState.Available => L.T("available", "disponibile"),
        DatasetState.Unchecked => L.T("found, files still to check", "trovato, file da controllare"),
        DatasetState.Expired => L.T("found, but expired", "trovato, ma scaduto"),
        DatasetState.Closed => L.T("found, but its files do not open", "trovato, ma i file non si aprono"),
        DatasetState.Missing => L.T("looked for, not there", "cercato, non c'è"),
        DatasetState.NoPeriod => L.T("found, but with no file or no clear period", "trovato, ma senza un file o un periodo chiaro"),
        DatasetState.NotRecognised => L.T("nothing recognised in its section", "nella sezione non c'è niente di riconosciuto"),
        DatasetState.SectionUnreadable => L.T("section not readable", "sezione non leggibile"),
        DatasetState.SectionNotFound => L.T("section not found", "sezione non trovata"),
        DatasetState.Unreadable => L.T("not readable: the site is closed", "non leggibile: il sito è chiuso"),
        DatasetState.NotApplicable => L.T("does not apply", "non applicabile"),
        DatasetState.MayBeNone => L.T("empty section: there may be nothing to publish", "sezione vuota: forse non c'è nulla da pubblicare"),
        DatasetState.NothingRecent => L.T("nothing recent", "niente di recente"),
        DatasetState.NotInTimetables => L.T("not in the sources collected so far", "non nelle fonti raccolte finora"),
        DatasetState.NoneListed => L.T("none in the national list", "nulla nell'elenco nazionale"),
        _ => L.T("not searched yet", "non ancora cercato"),
    };

    public static string Who(Remedy remedy) => remedy switch
    {
        Remedy.AskPermission => L.T("the municipality or its vendor must let programs in", "il comune o il fornitore deve aprire ai programmi"),
        Remedy.FixSite => L.T("the municipality must fix its site", "il comune deve correggere il sito"),
        Remedy.OurWork => L.T("our work", "tocca a noi"),
        Remedy.Wait => L.T("nobody: we try again", "nessuno: riproviamo noi"),
        _ => "",
    };
}
