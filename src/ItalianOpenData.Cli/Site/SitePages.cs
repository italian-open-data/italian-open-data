using System.Globalization;
using System.Net;
using System.Text;
using ItalianOpenData.Checks;
using ItalianOpenData.Database;
using ItalianOpenData.Discovery;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.National;
using ItalianOpenData.Scoring;
using ItalianOpenData.Services;
using ItalianOpenData.Survey;
using ItalianOpenData.Transit;
using ItalianOpenData.Util;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Site;

/// <summary>
/// The pages that make the archive readable without opening JSON or YAML: one per municipality, the list of
/// municipalities, the platform survey, the discoveries of the adapters and the links that do not work.
/// </summary>
public static class SitePages
{
    /// <summary>Everything the pages are built from; survey and discoveries are optional.</summary>
    public sealed record Inputs(
        ScoresFile Scores,
        Repository? Repository,
        StateFile State,
        SurveyFile? Survey,
        DiscoveryFile? Discoveries,
        PlatformCatalog? Platforms,
        string? RepositoryUrl,
        IReadOnlySet<string>? LowestChecked = null,
        TransitFile? Transit = null,
        NationalFile? National = null,
        ServiceFile? Services = null)
    {
        /// <summary>The websites people have corrected, by ISTAT code: shown at once, before the next survey opens them.</summary>
        public IReadOnlyDictionary<string, string> CorrectedWebsites { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>The national portals the pages lead to; null for none.</summary>
        public PortalCatalog? Portals { get; init; }

        /// <summary>Where a person reads each bus timetable, by its id (catalog/transit-feeds.yaml).</summary>
        public IReadOnlyDictionary<string, string> TimetablePages { get; init; } = new Dictionary<string, string>();

        /// <summary>How much those portals have for each municipality.</summary>
        public PortalFile? PortalFigures { get; init; }

        /// <summary>The website and the transparency section to show for a municipality.</summary>
        public (string? Website, string? Section) Addresses(string istatCode, Model.Municipality? record) =>
            OfficialAddress.ToShow(record, Survey?.Municipalities.FirstOrDefault(e => e.IstatCode == istatCode), CorrectedWebsites.GetValueOrDefault(istatCode));

        private readonly Dictionary<string, IReadOnlyDictionary<string, Reading>> _readings = new(StringComparer.Ordinal);

        /// <summary>How the reading of every municipality ended, by ISTAT code, in the language of the page being written.</summary>
        public IReadOnlyDictionary<string, Reading> Readings => _readings.TryGetValue(L.Code, out var r) ? r : _readings[L.Code] = Reading.All(this);

        private readonly Dictionary<string, string> _detailScripts = new(StringComparer.Ordinal);

        /// <summary>The script that shows the datasets of a municipality, in the language of the page being written.</summary>
        public string DetailScript => _detailScripts.TryGetValue(L.Code, out var s) ? s : _detailScripts[L.Code] = MunicipalityDetail.Script(Scores.Municipalities.FirstOrDefault()?.Datasets ?? []);

        private readonly Dictionary<string, string> _detailVersions = new(StringComparer.Ordinal);

        public string DetailScriptVersion => _detailVersions.TryGetValue(L.Code, out var v) ? v : _detailVersions[L.Code] = MunicipalityDetail.Version(DetailScript);
    }

    public static string MunicipalityFile(string istatCode) => $"municipalities/{istatCode}.html";

    // ---- Municipalities ----

    public static string Municipality(Inputs input, MunicipalityScore m)
    {
        var entry = input.Repository?.Municipalities.FirstOrDefault(x => x.Info.IstatCode == m.IstatCode);
        var info = entry?.Info;
        var survey = input.Survey?.Municipalities.FirstOrDefault(x => x.IstatCode == m.IstatCode);
        var b = new StringBuilder();
        SiteLayout.Open(b, $"{m.Name} — Italian Open Data", L.T($"Open data published by the municipality of {m.Name}: what exists, where it is, in what state.", $"I dati aperti pubblicati dal comune di {m.Name}: cosa esiste, dove si trova, in che stato è."), "../", null);
        b.Append($"<p class=\"crumbs\"><a href=\"index.html\">{L.T("Municipalities", "Comuni")}</a> › <a href=\"../{RegionSummary.File(m.Region)}\">").Append(E(m.Region)).Append("</a> › ").Append(E(m.Province)).Append("</p>");
        b.Append("<h1>").Append(E(m.Name)).Append("</h1>");
        // The official count when we have it; the one of the index can be an estimate.
        var people = NationalLists.ResidentsOf(input.Readings[m.IstatCode]) ?? (info?.Population is { } p ? (p.Value, p.Year) : null);
        var population = people is { } count ? $" · {L.N(count.People, "#,0")} {L.T("residents", "abitanti")} ({count.Year})" : "";
        b.Append(CultureInfo.InvariantCulture, $"<p class=\"sub\">ISTAT {E(m.IstatCode)} · {L.T($"{L.Size(m.SizeClass)} municipality", $"comune {L.Size(m.SizeClass)}")}{E(population)}</p>");

        var links = new List<string>();
        var addresses = input.Addresses(m.IstatCode, info);
        if (addresses.Website is { } website)
        {
            links.Add($"<a href=\"{E(website)}\">{L.T("Website", "Sito")}</a>");
        }

        if (addresses.Section is { } transparency)
        {
            links.Add($"<a href=\"{E(transparency)}\">Amministrazione trasparente</a>");
        }

        if (info?.OpenDataPortal is { } portal)
        {
            links.Add($"<a href=\"{E(portal)}\">{L.T("Open data portal", "Portale open data")}</a>");
        }

        if (input.RepositoryUrl is not null && entry is not null)
        {
            links.Add($"<a href=\"{E(input.RepositoryUrl)}/blob/main/{L.T("CONTRIBUTING.md", "docs/it/CONTRIBUIRE.md")}\">{L.T("Correct these data", "Correggi questi dati")}</a>");
        }

        if (survey?.TransparencyPlatform is { } platform)
        {
            links.Add($"{L.T("platform", "piattaforma")}: {E(PlatformName(input.Platforms, PlatformKind.Transparency, platform))}");
        }

        if (links.Count > 0)
        {
            b.Append("<p class=\"note\">").Append(string.Join(" · ", links)).Append("</p>");
        }

        if (m.Access is { } access)
        {
            var seen = access.SurveyedAt is { } at ? at.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "?";
            b.Append($"<section class=\"card\"><p><span class=\"badge st-unreadable\">{E(L.T("closed to robots", "chiuso ai robot"))}</span> ");
            b.Append(E(L.T(
                $"On {seen}, {L.AccessScope(access.Scope)} of this municipality could not be read by a program: {L.AccessReason(access.Reason)}. Data that a program cannot read cannot be reused, and nobody could look for the datasets here.",
                $"Il {seen} {L.AccessScope(access.Scope)} di questo comune non era leggibile da un programma: {L.AccessReason(access.Reason)}. Un dato che un programma non può leggere non si può riusare, e qui nessuno ha potuto cercare i dati.")));
            if (access.Problem is not null)
            {
                b.Append($" <small class=\"sub\">{E(access.Problem)}</small>");
            }

            b.Append("</p>");
            var unreadable = m.Datasets.Where(d => d.Status == Scorer.Unreadable).ToList();
            if (unreadable.Count > 0)
            {
                b.Append($"<p><b>{L.T("What would fix it", "Cosa risolverebbe")}</b>: {E(L.Action(unreadable[0].Actions.FirstOrDefault() ?? "", unreadable[0]))}</p>");
                b.Append($"<p class=\"note\">{L.T($"{unreadable.Count} datasets closed to robots", $"{unreadable.Count} dati chiusi ai robot")}: {E(string.Join(", ", unreadable.Select(d => d.Id)))}</p>");
            }

            b.Append("</section>");
        }

        ReadingCard(b, input, m);
        BusTimetables.Card(b, input, input.Readings[m.IstatCode]);
        NationalLists.Card(b, input, input.Readings[m.IstatCode]);

        b.Append("<div class=\"kpis\">");
        if (ScoreDisplay.Shown)
        {
            Kpi(b, L.T("Publication index", "Indice di pubblicazione"), Index(m.PublicationIndex), L.T("0–100, datasets the municipality is responsible for", "0–100, dati di cui il comune è responsabile"));
            Kpi(b, L.T("Coverage index", "Indice di copertura"), Pct(m.CoverageIndex), L.T("researched datasets findable somewhere", "dati censiti reperibili da qualche parte"));
        }

        Kpi(b, L.T("Files that open", "File che si aprono"), m.LinksTotal == 0 ? "–" : L.T($"{Count(m.LinksWorking)} of {Count(m.LinksTotal)}", $"{Count(m.LinksWorking)} su {Count(m.LinksTotal)}"), L.T("of those we found and checked: it says nothing of the data that are missing", "tra quelli trovati e controllati: non dice quanti dati mancano"));

        static string Count(int value) => L.N(value, "#,0");
        b.Append("</div>");

        var machine = MachineProposals(input.Repository, m.IstatCode);
        if (machine > 0)
        {
            b.Append(CultureInfo.InvariantCulture, $"<section class=\"card\"><p><span class=\"badge st-machine\">{L.T("to review", "da rivedere")}</span> ");
            b.Append(L.T(
                $"{machine} records of this municipality were found automatically by the platform adapters and have not been reviewed by a person yet. They are marked below; reviewing one means opening its links, checking the periods and writing it, with your name, in <span class=\"mono\">corrections/{E(m.IstatCode)}.yaml</span>.</p></section>",
                $"{machine} schede di questo comune sono state trovate in automatico dagli adattatori e non sono ancora state riviste da una persona. Sono segnate qui sotto; rivederne una vuol dire aprirne i link, controllare i periodi e scriverla, con il proprio nome, in <span class=\"mono\">corrections/{E(m.IstatCode)}.yaml</span>.</p></section>"));
        }

        // What to fix, as in the municipality's README
        var todo = m.Datasets
            .Where(d => d.CountsForPublicationIndex && d.Score is not null && d.Actions.Count > 0 && d.Status != Scorer.Unreadable)
            .OrderBy(d => PriorityRank(d.Priority)).ThenBy(d => d.Score).ThenBy(d => d.Id, StringComparer.Ordinal)
            .ToList();
        if (todo.Count > 0)
        {
            b.Append($"<section class=\"card\"><h2>{L.T("What is missing and how to fix it", "Cosa manca e come rimediare")}</h2>");
            foreach (var d in todo)
            {
                b.Append(CultureInfo.InvariantCulture, $"<p><b>{E(d.Id)} · {E(Title(d))}</b> <small class=\"sub\">{(ScoreDisplay.Shown ? $"{L.T("score", "punteggio")} {Index(d.Score)}, " : "")}{L.T($"{L.Priority(d.Priority)} priority", $"priorità {L.Priority(d.Priority)}")}</small></p><ul>");
                foreach (var action in d.Actions)
                {
                    b.Append("<li>").Append(E(L.Action(action, d))).Append("</li>");
                }

                b.Append("</ul>");
            }

            b.Append("</section>");
        }

        MunicipalityDetail.Section(b, m.IstatCode, input.DetailScriptVersion);
        SiteLayout.Close(b);
        return b.ToString();
    }

    /// <summary>At a glance: the data the municipality has, how its reading ended and why.</summary>
    private static void ReadingCard(StringBuilder b, Inputs input, MunicipalityScore m)
    {
        var reading = input.Readings[m.IstatCode];
        var records = input.Repository?.Municipalities.FirstOrDefault(x => x.Info.IstatCode == m.IstatCode)?.Datasets;
        var sections = (input.Discoveries?.Municipalities.FirstOrDefault(x => x.IstatCode == m.IstatCode)?.Datasets ?? [])
            .GroupBy(x => x.Dataset, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().SectionUrls.FirstOrDefault(), StringComparer.Ordinal);
        b.Append($"<section class=\"card\"><h2>{L.T("What there is", "Che cosa c'è")}</h2><p><span class=\"badge g-{Reading.Key(reading.Group)}\">{E(Reading.One(reading.Group))}</span> ");
        b.Append(E(L.T($"mandatory datasets that can be opened: {reading.MandatoryOpen} of {reading.MandatoryTotal}", $"dati obbligatori che si aprono: {reading.MandatoryOpen} su {reading.MandatoryTotal}")));
        if (Reading.IsRead(reading.Group))
        {
            b.Append(E(L.T($"; on its own site we found {reading.OnItsSite}", $"; sul suo sito ne abbiamo trovati {reading.OnItsSite}")));
            if (reading.Waiting > 0)
            {
                b.Append(E(Reading.StillToLookFor(reading.Waiting)));
            }
        }

        if (reading.At is { } at)
        {
            b.Append(CultureInfo.InvariantCulture, $" <small class=\"sub\">· {L.T("last try", "ultimo tentativo")} {at:yyyy-MM-dd}</small>");
        }

        b.Append("</p>");
        if (reading.Reasons.Count > 0)
        {
            b.Append("<ul>");
            foreach (var reason in reading.Reasons)
            {
                b.Append($"<li><b>{E(reason.Label)}</b> <small class=\"sub\">· {L.T("who must act", "chi deve agire")}: {E(Reading.Who(reason.Remedy))}</small></li>");
            }

            b.Append("</ul>");
        }

        b.Append($"<p class=\"note\">{L.T("Each label is a source and opens it; click a name to see them all.", "Ogni etichetta è una fonte, e la apre; un clic sul nome le mostra tutte.")} {L.T("The count is of the data with at least one source, whoever publishes them.", "Il conteggio è dei dati con almeno una fonte, chiunque li pubblichi.")}{(input.Portals is { Links.Count: > 0 } portals ? " " + Site.Portals.Note(portals) : "")}</p><div class=\"boxes\">");
        foreach (var theme in Themes.Of(input.Repository?.Catalog, m.Datasets))
        {
            var count = Themes.Count(theme, reading.Seen);
            Themes.Heading(b, theme, count.Css, count.NothingKnown ? "–" : theme.Optional ? $"{count.Open} {(count.Open == 1 ? L.T("found", "trovato") : L.T("found", "trovati"))}" : $"{count.Open} {L.T("of", "su")} {count.Total}", $" data-theme=\"{(theme.Id.Length == 0 ? "none" : E(theme.Id))}\" data-file=\"../{MunicipalityDetail.File(m.IstatCode)}\"");
            var rest = new List<(string Label, string Name)>();
            foreach (var place in theme.Places)
            {
                var (d, state, record) = (m.Datasets[place], reading.States[place], records?.GetValueOrDefault(m.Datasets[place].Id));
                var sources = Sources.Of(input, reading, place, record, sections.GetValueOrDefault(d.Id));
                var looked = DirectLink.Of(input, reading, place, record, sections.GetValueOrDefault(d.Id))?.Url;
                var why = reading.LabelOf(place);
                if (sources.Count == 0)
                {
                    // Nothing to open: said once for all those with the same reason, each with the page where we looked.
                    var only = Site.Portals.IsOnly(d, state) && input.Portals?.Links.ContainsKey(d.Id) == true;
                    var name = E(DatasetNames.Short(d));
                    rest.Add((only ? Reading.Label(DatasetState.NoneListed) : why, looked is null ? name : $"<a href=\"{E(looked)}\" target=\"_blank\" rel=\"noopener noreferrer\">{name}</a>"));
                    continue;
                }

                // What the site of the municipality says of it, when it is not among the sources.
                var own = d.Holder != "municipality" || sources.Any(s => s.Kind == "municipality") ? "" : $" data-own=\"{E(!Themes.IsFound(state) ? why : reading.Service(d.Id)?.ReadAt is null ? L.T("not looked for on its site", "non cercato sul suo sito") : L.T("not found on its site", "non trovato sul suo sito"))}\"";
                b.Append($"<li><button type=\"button\" class=\"n\" data-d=\"{E(d.Id)}\"{own} data-tip=\"{E(Title(d))}\" aria-expanded=\"false\">{E(DatasetNames.Short(d))}</button>");
                Sources.Labels(b, sources);
                b.Append("</li>");
            }

            b.Append("</ul>");
            if (theme.Places.Any(p => m.Datasets[p].Id == WasteCalendars.Dataset) && ServiceLists.Places(reading.Service(WasteCalendars.Dataset)).ToList() is { Count: > 0 } waste)
            {
                b.Append($"<p class=\"rest\"><b>{L.T("Waste, on its site", "Rifiuti, sul sito del comune")}</b>: {string.Join(", ", waste.Select(l => $"<a href=\"{E(l.Url)}\" target=\"_blank\" rel=\"noopener noreferrer\">{E(l.Place?.Text ?? l.Text!)}</a>{(l.Year is { } of ? $" ({of})" : "")}"))}</p>");
            }

            foreach (var group in rest.GroupBy(r => r.Label, StringComparer.Ordinal))
            {
                b.Append($"<p class=\"rest\"><b>{E(char.ToUpper(group.Key[0], CultureInfo.InvariantCulture) + group.Key[1..])}</b>: {string.Join(", ", group.Select(r => r.Name))}</p>");
            }

            b.Append("</div>");
        }

        b.Append("</div></section>");
    }

    // ---- Platform survey ----

    public static string Survey(Inputs input)
    {
        var b = new StringBuilder();
        SiteLayout.Open(b, L.T("Platform survey — Italian Open Data", "Piattaforme — Italian Open Data"), L.T("Which software each municipality uses for its website and its Amministrazione trasparente.", "Quale software usa ogni comune per il sito e per l'Amministrazione trasparente."), "", "survey.html");
        b.Append($"<h1>{L.T("Platform survey", "Censimento delle piattaforme")}</h1>");
        if (input.Survey is not { } file)
        {
            b.Append($"<p class=\"empty\">{L.T("No survey yet: run", "Ancora nessun censimento: esegui")} <span class=\"mono\">iod survey</span>.</p>");
            SiteLayout.Close(b);
            return b.ToString();
        }

        var all = file.Municipalities.OrderBy(e => e.Name, StringComparer.Ordinal).ToList();
        b.Append(L.T(
            "<p class=\"sub\">Which software each municipality uses for its website and its <i>Amministrazione trasparente</i>. One adapter per platform lets the tool read every municipality that uses it.</p>",
            "<p class=\"sub\">Quale software usa ogni comune per il sito e per l'<i>Amministrazione trasparente</i>. Un adattatore per piattaforma permette allo strumento di leggere tutti i comuni che la usano.</p>"));
        b.Append(CultureInfo.InvariantCulture, $"<p class=\"note\">{L.T("Updated", "Aggiornato il")} {file.UpdatedAt:yyyy-MM-dd HH:mm} UTC · {all.Count} {L.T("municipalities", "comuni")} · {L.T("platforms catalog", "catalogo delle piattaforme")} v{E(file.PlatformsVersion ?? "?")} · {L.T("list of municipalities from", "elenco dei comuni da")} {E(file.Source)}</p>");

        b.Append($"<section class=\"card\"><h2>{L.T("Summary", "Riepilogo")}</h2><div class=\"bars\">");
        var counts = Enum.GetValues<SurveyClass>().Select(c => (Class: c, Count: all.Count(e => e.Result == EnumText.ToSnake(c)))).ToList();
        var max = counts.Max(c => c.Count);
        foreach (var (c, n) in counts)
        {
            Bar(b, SurveyClassLabel(c), n, max, all.Count);
        }

        b.Append("</div></section>");

        b.Append($"<section class=\"card\"><h2>{L.T("Transparency platforms", "Piattaforme della trasparenza")}</h2>");
        PlatformTable(b, all, input.Platforms, PlatformKind.Transparency, e => e.TransparencyPlatform);
        b.Append("</section>");

        b.Append($"<section class=\"card\"><h2>{L.T("All municipalities", "Tutti i comuni")}</h2>");
        SiteLayout.Filter(b, "#survey tbody tr", L.T("Filter by name, platform or result", "Filtra per nome, piattaforma o esito"));
        b.Append($"<div class=\"table-wrap\"><table id=\"survey\"><thead><tr><th>{L.T("Municipality", "Comune")}</th><th>{L.T("Result", "Esito")}</th><th>{L.T("Transparency", "Trasparenza")}</th><th>{L.T("Website", "Sito")}</th><th>{L.T("Notes", "Note")}</th></tr></thead><tbody>");
        var indexed = input.Scores.Municipalities.Select(m => m.IstatCode).ToHashSet(StringComparer.Ordinal);
        foreach (var e in all)
        {
            var name = indexed.Contains(e.IstatCode) ? $"<a href=\"{MunicipalityFile(e.IstatCode)}\">{E(e.Name)}</a>" : E(e.Name);
            var transparency = e.TransparencyPlatform is null ? "–" : E(PlatformName(input.Platforms, PlatformKind.Transparency, e.TransparencyPlatform));
            if (e.TransparencyUrl is not null)
            {
                transparency = $"<a href=\"{E(e.TransparencyUrl)}\">{transparency}</a>";
            }

            var adapter = e.TransparencyPlatform is null ? null
                : input.Platforms?.Platforms.FirstOrDefault(p => p.Kind == PlatformKind.Transparency && p.Id == e.TransparencyPlatform) is { } known ? EnumText.ToSnake(known.Adapter)
                : e.Adapter;
            if (adapter == "available")
            {
                transparency += $" <span class=\"badge st-published\" data-tip=\"{L.T("The tool reads this platform by itself", "Lo strumento legge questa piattaforma da solo")}\">{L.T("adapter", "adattatore")}</span>";
            }

            var site = e.WebsitePlatform is null ? "–" : E(PlatformName(input.Platforms, PlatformKind.Website, e.WebsitePlatform));
            if (input.Addresses(e.IstatCode, null).Website is { } url)
            {
                site = $"<a href=\"{E(url)}\">{site}</a>";
            }

            var notes = e.Problem ?? (e.WebsiteServer is null ? null : $"server: {e.WebsiteServer}");
            b.Append(CultureInfo.InvariantCulture, $"<tr><td>{name}<br><small>ISTAT {E(e.IstatCode)}</small></td><td>{SurveyBadge(e.Result)}</td><td>{transparency}</td><td>{site}</td><td><small>{E(notes ?? "")}</small></td></tr>");
        }

        b.Append("</tbody></table></div>");
        b.Append(L.T(
            "<p class=\"note\">Sites whose robots.txt forbids automated access are reported, never read: we do not try to get around it. \"Unreachable\" sites may only refuse connections from cloud servers. Either way, a program cannot read them, and nobody can reuse their data automatically.</p></section>",
            "<p class=\"note\">I siti il cui robots.txt vieta l'accesso automatico vengono segnalati, mai letti: non proviamo ad aggirarlo. I siti \"irraggiungibili\" potrebbero rifiutare solo le connessioni dai server cloud. In ogni caso un programma non può leggerli, e nessuno può riusare i loro dati in automatico.</p></section>"));
        SiteLayout.Close(b);
        return b.ToString();
    }

    private static void PlatformTable(StringBuilder b, List<SurveyEntry> all, PlatformCatalog? platforms, PlatformKind kind, Func<SurveyEntry, string?> select)
    {
        var groups = all.GroupBy(e => select(e) ?? "").OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).ToList();
        b.Append($"<table><thead><tr><th>{L.T("Platform", "Piattaforma")}</th><th class=\"num\">{L.T("Municipalities", "Comuni")}</th><th>{L.T("Adapter", "Adattatore")}</th></tr></thead><tbody>");
        foreach (var g in groups)
        {
            var platform = platforms?.Platforms.FirstOrDefault(p => p.Kind == kind && p.Id == g.Key);
            var label = g.Key.Length == 0 ? $"<i>{L.T("not recognised", "non riconosciuta")}</i>" : E(platform?.Name ?? g.Key);
            var adapter = platform is null ? "–" : platform.Adapter switch
            {
                AdapterStatus.Available => L.T("available", "disponibile"),
                AdapterStatus.Planned => L.T("planned", "previsto"),
                _ => L.T("none", "nessuno"),
            };
            b.Append(CultureInfo.InvariantCulture, $"<tr><td>{label}</td><td class=\"num\">{g.Count()}</td><td>{E(adapter)}</td></tr>");
        }

        b.Append("</tbody></table>");
    }

    private static string SurveyBadge(string result)
    {
        var (css, label) = result switch
        {
            "known_platform" => ("st-published", L.T("known platform", "piattaforma nota")),
            "unknown_platform" => ("st-to_verify", L.T("unknown platform", "piattaforma sconosciuta")),
            "no_transparency_link" => ("st-to_verify", L.T("no transparency link", "nessun link alla trasparenza")),
            "robots_blocked" => ("st-missing", L.T("robots.txt forbids", "vietato dal robots.txt")),
            _ => ("st-not_applicable", L.T("unreachable", "irraggiungibile")),
        };
        return $"<span class=\"badge {css}\">{E(label)}</span>";
    }

    // ---- Helpers ----

    private static int MachineProposals(Repository? repository, string istatCode) =>
        repository?.Municipalities.FirstOrDefault(x => x.Info.IstatCode == istatCode)?.Datasets.Values
            .Count(r => r.Curation?.VerifiedBy == DiscoveryApplier.MachineCurator && r.Status != DatasetStatus.ToVerify) ?? 0;

    private static string StatusBadge(string status) => $" <span class=\"badge st-{E(status)}\">{E(L.Status(status))}</span>";

    internal static string OutcomeLabel(string outcome) => L.Outcome(outcome);

    /// <summary>A dataset's title in the page's language.</summary>
    internal static string Title(DatasetScore d) => L.It ? d.TitleIt ?? d.Title : d.Title;

    private static string SurveyClassLabel(SurveyClass c) => c switch
    {
        SurveyClass.KnownPlatform => L.T("Known platform", "Piattaforma nota"),
        SurveyClass.UnknownPlatform => L.T("Unknown platform", "Piattaforma sconosciuta"),
        SurveyClass.NoTransparencyLink => L.T("No transparency link on the home page", "Nessun link alla trasparenza in home page"),
        SurveyClass.RobotsBlocked => L.T("robots.txt forbids automated access", "Il robots.txt vieta l'accesso automatico"),
        SurveyClass.WebsiteUnreachable => L.T("Website unreachable", "Sito irraggiungibile"),
        _ => SurveyWriter.Describe(c),
    };

    /// <summary>How far the program got in the section of a dataset.</summary>
    internal static string DiscoveryOutcomeLabel(string outcome) => outcome switch
    {
        "found" => L.T("found", "trovato"),
        "section_empty" => L.T("section empty", "sezione vuota"),
        "nothing_recent" => L.T("nothing recent", "niente di recente"),
        "no_matching_items" => L.T("no matching publication", "nessuna pubblicazione corrispondente"),
        "section_unreadable" => L.T("section unreadable", "sezione illeggibile"),
        "section_not_found" => L.T("section not found", "sezione non trovata"),
        _ => outcome.Replace('_', ' '),
    };

    private static string PlatformName(PlatformCatalog? platforms, PlatformKind kind, string id) =>
        platforms?.Platforms.FirstOrDefault(p => p.Kind == kind && p.Id == id)?.Name ?? id;

    internal static string DatasetTitle(Catalog? catalog, string id) => catalog?.Dataset(id) is { } d ? (L.It ? d.TitleIt ?? d.Title : d.Title) : id;

    private static void Kpi(StringBuilder b, string label, string value, string detail) =>
        b.Append(CultureInfo.InvariantCulture, $"<div class=\"kpi\"><div class=\"label\">{E(label)}</div><div class=\"value\">{E(value)}</div><div class=\"detail\">{E(detail)}</div></div>");

    private static void Bar(StringBuilder b, string label, int count, int max, int total)
    {
        var share = total == 0 ? 0 : 100.0 * count / total;
        var width = max == 0 ? 0 : 100.0 * count / max;
        var shareText = L.N(share, "0");
        var tip = $"{label}: {count} ({shareText}%)";
        b.Append(CultureInfo.InvariantCulture, $"<div class=\"row\" tabindex=\"0\" data-tip=\"{E(tip)}\"><div class=\"name\">{E(label)}</div>");
        b.Append(CultureInfo.InvariantCulture, $"<div><div class=\"bar\" style=\"width:{width.ToString("0.##", CultureInfo.InvariantCulture)}%\"></div></div><div class=\"fig\">{count} · {shareText}%</div></div>");
    }

    private static int PriorityRank(string priority) => priority switch
    {
        "high" => 0,
        "medium" => 1,
        _ => 2,
    };

    internal static string FileName(string url)
    {
        var path = url.Split('?', '#')[0].TrimEnd('/');
        var name = path[(path.LastIndexOf('/') + 1)..];
        name = Uri.UnescapeDataString(name);

        // Escapes left after UTF-8 decoding are Latin-1 (the Parsec repository): "%E0" is "à".
        name = System.Text.RegularExpressions.Regex.Replace(name, "%([0-9A-Fa-f]{2})", x => ((char)Convert.ToByte(x.Groups[1].Value, 16)).ToString());

        return name.Length == 0 ? url : name;
    }

    private static string Short(string url) => url.Length <= 80 ? url : url[..77] + "…";

    internal static string Host(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : "";

    private static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => L.N(bytes / 1024.0, "0") + " KB",
        _ => L.N(bytes / 1024.0 / 1024.0, "0.0") + " MB",
    };

    private static string Index(double? value) => value is null ? "–" : L.N(value.Value, "0.#");

    private static string Pct(double? value) => value is null ? "–" : L.N(value.Value, "0.#") + "%";

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
