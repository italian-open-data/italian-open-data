using System.Globalization;
using System.Net;
using System.Text;
using ItalianOpenData.Checks;
using ItalianOpenData.Database;
using ItalianOpenData.Discovery;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.Scoring;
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
        TransitFile? Transit = null)
    {
        private readonly Dictionary<string, IReadOnlyDictionary<string, Reading>> _readings = new(StringComparer.Ordinal);

        /// <summary>How the reading of every municipality ended, by ISTAT code, in the language of the page being written.</summary>
        public IReadOnlyDictionary<string, Reading> Readings => _readings.TryGetValue(L.Code, out var r) ? r : _readings[L.Code] = Reading.All(this);
    }

    public static string MunicipalityFile(string istatCode) => $"municipalities/{istatCode}.html";

    // ---- Municipalities ----

    public static string Municipality(Inputs input, MunicipalityScore m)
    {
        var entry = input.Repository?.Municipalities.FirstOrDefault(x => x.Info.IstatCode == m.IstatCode);
        var info = entry?.Info;
        var survey = input.Survey?.Municipalities.FirstOrDefault(x => x.IstatCode == m.IstatCode);
        var b = new StringBuilder();
        SiteLayout.Open(b, $"{m.Name} — Italian Open Data", L.T($"Open data published by the municipality of {m.Name}: what exists, where it is, in what state.", $"I dati aperti pubblicati dal comune di {m.Name}: cosa esiste, dove si trova, in che stato è."), "../", null, MunicipalityFile(m.IstatCode));
        b.Append($"<p class=\"crumbs\"><a href=\"index.html\">{L.T("Municipalities", "Comuni")}</a> › <a href=\"../{RegionSummary.File(m.Region)}\">").Append(E(m.Region)).Append("</a> › ").Append(E(m.Province)).Append("</p>");
        b.Append("<h1>").Append(E(m.Name)).Append("</h1>");
        var population = info?.Population is { } p ? $" · {L.N(p.Value, "#,0")} {L.T("residents", "abitanti")} ({p.Year})" : "";
        b.Append(CultureInfo.InvariantCulture, $"<p class=\"sub\">ISTAT {E(m.IstatCode)} · {L.T($"{L.Size(m.SizeClass)} municipality", $"comune {L.Size(m.SizeClass)}")}{E(population)}</p>");

        var links = new List<string>();
        if (info?.Website is { } website)
        {
            links.Add($"<a href=\"{E(website)}\">{L.T("Website", "Sito")}</a>");
        }

        if (info?.TransparencySection is { } transparency)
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

        b.Append("<div class=\"kpis\">");
        if (ScoreDisplay.Shown)
        {
            Kpi(b, L.T("Publication index", "Indice di pubblicazione"), Index(m.PublicationIndex), L.T("0–100, datasets the municipality is responsible for", "0–100, dati di cui il comune è responsabile"));
            Kpi(b, L.T("Coverage index", "Indice di copertura"), Pct(m.CoverageIndex), L.T("researched datasets findable somewhere", "dati censiti reperibili da qualche parte"));
        }

        Kpi(b, L.T("Census", "Censimento"), Pct(m.CensusProgress), L.T($"{m.DatasetsTotal - m.ToVerify} of {m.DatasetsTotal} datasets researched", $"{m.DatasetsTotal - m.ToVerify} dati su {m.DatasetsTotal} censiti"));
        Kpi(b, L.T("Working links", "Link funzionanti"), $"{m.LinksWorking} / {m.LinksTotal}", L.T("at the last check", "all'ultimo controllo"));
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

        // Every dataset, with its editions and links
        var discovery = input.Discoveries?.Municipalities.FirstOrDefault(x => x.IstatCode == m.IstatCode);
        b.Append($"<section class=\"card\"><h2>{L.T("Datasets", "Dati")}</h2><p class=\"note\">{L.T("Open a dataset to see its editions, the files and the result of the last check of each link.", "Apri un dato per vederne le edizioni, i file e l'esito dell'ultimo controllo di ogni link.")}</p>");
        foreach (var d in m.Datasets)
        {
            var record = entry?.Datasets.GetValueOrDefault(d.Id) is { } r && !DatabaseBuilder.IsTemplate(r) ? r : null; // nobody has filled a template in
            var byMachine = record?.Curation?.VerifiedBy == DiscoveryApplier.MachineCurator;
            b.Append(CultureInfo.InvariantCulture, $"<details id=\"{E(d.Id)}\"><summary><b>{E(d.Id)}</b> {E(Title(d))}{StatusBadge(d.Status)}");
            if (byMachine)
            {
                b.Append($"<span class=\"badge st-machine\">{L.T("to review", "da rivedere")}</span>");
            }

            if (ScoreDisplay.Shown && d.Score is not null)
            {
                b.Append(CultureInfo.InvariantCulture, $" <small class=\"sub\">{L.T("score", "punteggio")} {Index(d.Score)}</small>");
            }

            b.Append("</summary><div class=\"body\">");
            var other = L.It ? d.Title : d.TitleIt;
            b.Append("<p class=\"note\">");
            if (other is not null)
            {
                b.Append(E(other)).Append(" · ");
            }

            b.Append(E(L.Frequency(d.Frequency))).Append(" · ").Append(E(L.T($"{L.Priority(d.Priority)} priority", $"priorità {L.Priority(d.Priority)}"))).Append(" · ").Append(E(L.T("published by", "pubblicato da"))).Append(' ').Append(E(L.Holder(d.Holder))).Append("</p>");
            if (d.Status == Scorer.Unreadable)
            {
                foreach (var action in d.Actions)
                {
                    b.Append("<p>").Append(E(L.Action(action, d))).Append("</p>");
                }
            }

            var facts = new List<string>();
            if (d.LatestAvailablePeriod is not null)
            {
                facts.Add($"{L.T("latest edition available", "ultima edizione disponibile")}: <b>{E(d.LatestAvailablePeriod)}</b>");
            }

            if (d.ExpectedLatestPeriod is not null)
            {
                facts.Add($"{L.T("expected", "attesa")}: {E(d.ExpectedLatestPeriod)}");
            }

            if (d.BestFormat is not null)
            {
                facts.Add($"{L.T("best format found", "miglior formato trovato")}: {E(d.BestFormat)}");
            }

            if (facts.Count > 0)
            {
                b.Append("<p>").Append(string.Join(" · ", facts)).Append("</p>");
            }

            var finding = discovery?.Datasets.FirstOrDefault(x => x.Dataset == d.Id);
            if (finding is not null)
            {
                DiscoveryDetail(b, finding, withFiles: record is null);
            }

            if (record is null && finding is null)
            {
                b.Append($"<p class=\"empty\">{L.T("No record yet.", "Ancora nessuna scheda.")}</p>");
            }
            else if (record is not null)
            {
                Record(b, record, input.State);
            }

            b.Append("</div></details>");
        }

        b.Append("</section>");
        SiteLayout.Close(b);
        return b.ToString();
    }

    /// <summary>At a glance: the data the municipality has, how its reading ended and why.</summary>
    private static void ReadingCard(StringBuilder b, Inputs input, MunicipalityScore m)
    {
        var reading = input.Readings[m.IstatCode];
        var shown = m.Datasets.Select((d, i) => (Dataset: d, State: reading.States[i])).Where(x => DatasetIcons.HasSlot(x.Dataset)).ToList();
        var records = input.Repository?.Municipalities.FirstOrDefault(x => x.Info.IstatCode == m.IstatCode)?.Datasets;
        var sections = (input.Discoveries?.Municipalities.FirstOrDefault(x => x.IstatCode == m.IstatCode)?.Datasets ?? [])
            .GroupBy(x => x.Dataset, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().SectionUrls.FirstOrDefault(), StringComparer.Ordinal);
        DatasetIcons.Sprite(b, shown.Select(x => x.Dataset.Id));
        b.Append($"<section class=\"card\"><h2>{L.T("What there is", "Che cosa c'è")}</h2><p><span class=\"badge g-{Reading.Key(reading.Group)}\">{E(Reading.One(reading.Group))}</span> ");
        if (Reading.IsRead(reading.Group))
        {
            b.Append(E(L.T($"{reading.Found} of {reading.Expected} mandatory datasets found", $"{reading.Found} dati obbligatori trovati su {reading.Expected}")));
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

        bool? kind = null;
        foreach (var (d, state) in shown.OrderByDescending(x => DatasetIcons.IsMandatory(x.Dataset)))
        {
            if (kind != DatasetIcons.IsMandatory(d))
            {
                b.Append(kind is null ? "" : "</ul>").Append(DatasetIcons.OpenList(DatasetIcons.IsMandatory(d)));
                kind = DatasetIcons.IsMandatory(d);
            }

            var css = state switch
            {
                DatasetState.Available => "o",
                DatasetState.Unchecked or DatasetState.NoPeriod or DatasetState.Expired => "w",
                DatasetState.Closed => "x",
                _ => "n",
            };
            var format = state == DatasetState.Available && DirectLink.Known(reading.BestFormat(d)) is { } f ? $" ({Reading.Format(f)})" : "";
            // The data when there are some; otherwise the section where we looked, so that anybody can check.
            var link = css == "n" ? null : DirectLink.Of(records?.GetValueOrDefault(d.Id), input.State, d.Id == BusTimetables.Dataset ? reading.Buses : [], input.Scores.ReferenceDate);
            if (link is null && sections.GetValueOrDefault(d.Id) is { } section && DirectLink.IsWeb(section))
            {
                link = new DirectLink(section, null, null);
            }

            var (open, close) = link is null ? ("", "") : ($"<a href=\"{E(link.Url)}\" target=\"_blank\" rel=\"noopener noreferrer\" data-tip=\"{E($"{Title(d)} · {link.Says()}")}\">", "</a>");
            b.Append($"<li>{open}<span class=\"ic {css}\">{DatasetIcons.Use(d.Id)}</span><span>{E(DatasetIcons.Short(d.Id, Title(d)))}<small>{E(Reading.Label(state) + format)}</small></span>{close}</li>");
        }

        b.Append(kind is null ? "" : "</ul>").Append("</section>");
    }

    private static void Record(StringBuilder b, DatasetRecord record, StateFile state)
    {
        if (record.LandingPage is not null)
        {
            b.Append(CultureInfo.InvariantCulture, $"<p>{L.T("Page", "Pagina")}: <a href=\"{E(record.LandingPage)}\">{E(Short(record.LandingPage))}</a>{LinkCheck(state, record.LandingPage, quietWhenUnchecked: true)}</p>");
        }

        if (record.License is not null)
        {
            b.Append($"<p>{L.T("License", "Licenza")}: ").Append(E(record.License)).Append("</p>");
        }

        foreach (var edition in record.Editions)
        {
            b.Append(CultureInfo.InvariantCulture, $"<p><b>{E(edition.Period.ToString())}</b>{(edition.Status == DatasetStatus.Published ? "" : StatusBadge(EnumText.ToSnake(edition.Status)))}</p><ul>");
            foreach (var distribution in edition.Distributions)
            {
                b.Append(CultureInfo.InvariantCulture, $"<li><a class=\"mono\" href=\"{E(distribution.Url)}\">{E(FileName(distribution.Url))}</a>{(distribution.DeclaredFormat is null ? "" : $" <small class=\"sub\">{E(distribution.DeclaredFormat)}</small>")}{LinkCheck(state, distribution.Url)}</li>");
            }

            b.Append("</ul>");
        }

        foreach (var other in record.OtherSources)
        {
            b.Append(CultureInfo.InvariantCulture, $"<p>{L.T("Also published by", "Pubblicato anche da")} {E(other.Publisher)}: <a href=\"{E(other.Url)}\">{E(Short(other.Url))}</a>{LinkCheck(state, other.Url)}</p>");
        }

        if (record.Curation is { } curation)
        {
            var who = curation.VerifiedBy == DiscoveryApplier.MachineCurator ? L.T("proposed automatically by iod discover", "proposta in automatico da iod discover") : curation.VerifiedBy is null ? L.T("not verified", "non verificata") : $"{L.T("verified by", "verificata da")} {curation.VerifiedBy}";
            var when = curation.VerifiedOn is { } on ? $" {L.T("on", "il")} {on:yyyy-MM-dd}" : "";
            b.Append("<p class=\"note\">").Append(E(who + when)).Append("</p>");
            if (curation.Notes is not null)
            {
                b.Append("<p class=\"note\">").Append(E(curation.Notes)).Append("</p>");
            }
        }
    }

    /// <summary>" ✓ PDF, 1.2 MB" or " ✗ 404 since 2026-12-01", from the last check of a link.</summary>
    private static string LinkCheck(StateFile state, string url, bool quietWhenUnchecked = false)
    {
        if (!state.Urls.TryGetValue(url, out var s))
        {
            return quietWhenUnchecked ? "" : $" <small class=\"sub\">{L.T("not checked yet", "non ancora controllato")}</small>";
        }

        if (Enum.TryParse<Outcome>(s.Outcome.Replace("_", "", StringComparison.Ordinal), true, out var outcome) && outcome.IsWorking())
        {
            var parts = new List<string>();
            if (s.DetectedFormat is not null)
            {
                parts.Add(s.DetectedFormat);
            }

            if (s.Bytes is { } bytes)
            {
                parts.Add(Size(bytes));
            }

            var tip = L.T($"Working at the last check ({s.LastCheckedAt:yyyy-MM-dd})", $"Funzionante all'ultimo controllo ({s.LastCheckedAt:yyyy-MM-dd})");
            return $" <small class=\"ok\" data-tip=\"{E(tip)}\">✓ {E(string.Join(", ", parts))}</small>";
        }

        var problem = s.HttpStatus is { } status ? status.ToString(CultureInfo.InvariantCulture) : OutcomeLabel(s.Outcome);
        var since = s.FailingSince is { } f ? $" {L.T("since", "dal")} {f:yyyy-MM-dd}" : "";
        return $" <small class=\"bad\" data-tip=\"{E(s.Problem ?? OutcomeLabel(s.Outcome))}\">✗ {E(problem + since)}</small>";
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
            if ((e.Website ?? e.WebsiteListed) is { } url)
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

    // ---- What the program found, on the page of a municipality ----

    /// <param name="withFiles">Whether to link the files: not when the record, just below, lists them.</param>
    private static void DiscoveryDetail(StringBuilder b, DatasetDiscovery d, bool withFiles)
    {
        var section = d.SectionUrls.FirstOrDefault();
        b.Append($"<p><b>{L.T("What the program found", "Che cosa ha trovato il programma")}</b>");
        if (section is not null)
        {
            b.Append(CultureInfo.InvariantCulture, $" · <a href=\"{E(section)}\">{L.T("section", "sezione")}</a>");
        }

        b.Append(CultureInfo.InvariantCulture, $" <small class=\"sub\">{E(DiscoveryOutcome(d.Outcome))}</small></p>");
        var lines = new List<string>();
        foreach (var e in d.Editions)
        {
            var period = e.WholeYear ? $"{e.Period} ({L.T("whole year", "anno intero")})" : e.Period;
            var notLoaded = e.FilesNotLoaded > 0 ? L.T($"; files of {e.FilesNotLoaded} publications not loaded (request budget)", $"; file di {e.FilesNotLoaded} pubblicazioni non caricati (limite di richieste)") : "";
            if (e.Withheld)
            {
                lines.Add($"<b>{E(period)}</b>: {e.ItemCount} {L.T("publications", "pubblicazioni")} <small class=\"sub\">({L.T("titles withheld: they name people", "titoli omessi: nominano persone")})</small>{E(notLoaded)}");
                continue;
            }

            var docs = e.Items.SelectMany(i => i.Documents).ToList();
            var files = !withFiles ? "" : string.Join(", ", docs.Take(3).Select(x => $"<a class=\"mono\" href=\"{E(x.Url)}\">{E(x.Format ?? "file")}</a>"));
            var titles = string.Join(" · ", e.Items.Select(i => i.Title).Distinct().Take(3));
            lines.Add($"<b>{E(period)}</b>: {E(titles)} — {docs.Count} file{(files.Length > 0 ? $" ({files}{(docs.Count > 3 ? ", …" : "")})" : "")}{E(notLoaded)}");
        }

        if (d.WithoutPeriodWithheld > 0)
        {
            lines.Add($"{d.WithoutPeriodWithheld} {L.T("publications without a period in the title", "pubblicazioni senza periodo nel titolo")} <small class=\"sub\">({L.T("titles withheld: they name people", "titoli omessi: nominano persone")})</small>");
        }

        if (d.WithoutPeriod.Count > 0)
        {
            lines.Add($"{L.T("without a period in the title", "senza periodo nel titolo")}: {E(string.Join(" · ", d.WithoutPeriod.Take(3)))}{(d.WithoutPeriod.Count > 3 ? " …" : "")}");
        }

        if (d.Note is not null)
        {
            lines.Add($"{L.T("note", "nota")}: {E(d.Note)}");
        }

        if (lines.Count > 0)
        {
            b.Append("<ul>");
            foreach (var line in lines)
            {
                b.Append("<li>").Append(line).Append("</li>");
            }

            b.Append("</ul>");
        }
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

    private static string DiscoveryOutcome(string outcome) => outcome switch
    {
        "found" => L.T("found", "trovato"),
        "section_empty" => L.T("section empty", "sezione vuota"),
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
