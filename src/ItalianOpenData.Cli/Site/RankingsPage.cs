using System.Globalization;
using System.Net;
using System.Text;
using ItalianOpenData.Model;
using ItalianOpenData.Scoring;
using ItalianOpenData.Survey;

namespace ItalianOpenData.Site;

/// <summary>
/// The rankings page: who publishes best, compared fairly. Only category A counts (the datasets every
/// municipality must publish in "Amministrazione Trasparente"), only municipalities whose category A has
/// been researched in full, and only against municipalities of the same size class.
/// </summary>
public static class RankingsPage
{
    /// <summary>A size class is ranked only from this many comparable municipalities; fewer are shown without a rank.</summary>
    public const int MinimumToRank = 3;

    private const string Category = "A";

    private static IEnumerable<(string Key, string Label, string Range)> SizeClasses =>
    [
        ("small", L.T("Small municipalities", "Comuni piccoli"), L.T("under 10,000 inhabitants", "sotto i 10.000 abitanti")),
        ("medium", L.T("Medium municipalities", "Comuni medi"), L.T("10,000 to 100,000 inhabitants", "da 10.000 a 100.000 abitanti")),
        ("large", L.T("Large municipalities", "Comuni grandi"), L.T("over 100,000 inhabitants", "oltre i 100.000 abitanti")),
    ];

    /// <summary>Format classes from the most to the least reusable, with the ordinal ramp step that draws them.</summary>
    private static IEnumerable<(string Key, string Label, string Css)> Formats =>
    [
        ("machine_readable", L.T("Machine-readable", "Leggibile da macchina"), "f1"),
        ("spreadsheet", L.T("Spreadsheet", "Foglio di calcolo"), "f2"),
        ("document", L.T("Document (PDF, Word, page)", "Documento (PDF, Word, pagina)"), "f3"),
        ("image", L.T("Scan or image", "Scansione o immagine"), "f4"),
        ("none", L.T("No file a program can read", "Nessun file leggibile da un programma"), "f0"),
    ];

    private static IEnumerable<(string Label, Func<DatasetScore, ScoreComponent?> Get)> Components =>
    [
        (L.T("Availability", "Disponibilità"), d => d.Availability),
        (L.T("Format", "Formato"), d => d.Format),
        (L.T("Timeliness", "Tempestività"), d => d.Timeliness),
        (L.T("Historical completeness", "Completezza storica"), d => d.Completeness),
        (L.T("License and documentation", "Licenza e documentazione"), d => d.License),
    ];

    /// <summary>One municipality's category A, as the page sees it.</summary>
    public sealed record Entry(MunicipalityScore Score, double? Value, int Researched, int Total, int Published, int Missing, int? Population)
    {
        public bool Comparable => Value is not null && Researched == Total && Total > 0;
    }

    public static IReadOnlyList<Entry> Entries(SitePages.Inputs input) =>
        input.Scores.Municipalities.Select(m =>
        {
            var a = m.Datasets.Where(d => d.Category == Category && d.Status != "not_applicable").ToList();
            var population = input.Repository?.Municipalities.FirstOrDefault(x => x.Info.IstatCode == m.IstatCode)?.Info.Population?.Value;
            return new Entry(
                m,
                m.Categories.GetValueOrDefault(Category),
                a.Count(d => d.Status != "to_verify"),
                a.Count,
                a.Count(d => d.Status == "published"),
                a.Count(d => d.Status == "missing"),
                population);
        }).ToList();

    public static string Page(SitePages.Inputs input)
    {
        var entries = Entries(input);
        var comparable = entries.Where(e => e.Comparable).ToList();
        var closed = entries.Where(e => e.Score.Access is not null).ToList();
        var b = new StringBuilder();
        SiteLayout.Open(b, L.T("Rankings — Italian Open Data", "Classifiche — Italian Open Data"), L.T("Which municipalities publish their mandatory transparency data best, compared with municipalities of the same size.", "Quali comuni pubblicano meglio i dati obbligatori della trasparenza, confrontati con comuni della stessa dimensione."), "", "rankings.html");
        b.Append($"<h1>{L.T("Rankings", "Classifiche")}</h1>");
        b.Append(L.T(
            "<p class=\"sub\">Who publishes the data every municipality must publish, how well, and in a way a program can read. The best and the worst, compared fairly: same datasets, same size, full research only.</p>",
            "<p class=\"sub\">Chi pubblica i dati che ogni comune deve pubblicare, quanto bene, e in modo che un programma possa leggerli. I migliori e i peggiori, confrontati in modo equo: stessi dati, stessa dimensione, solo a censimento completo.</p>"));
        var methodology = Doc(input, L.It ? "docs/it/METODOLOGIA.md" : "docs/METHODOLOGY.md");
        b.Append(CultureInfo.InvariantCulture, $"<p class=\"note\">{L.T("Scoring method", "Metodo di punteggio")} v{E(input.Scores.MethodVersion)} · {L.T("reference date", "data di riferimento")} {input.Scores.ReferenceDate:yyyy-MM-dd} · {L.T("how the score is computed", "come si calcola il punteggio")}: <a href=\"{E(methodology)}\">{L.T("methodology", "metodologia")}</a></p>");

        // Headline numbers
        b.Append("<div class=\"kpis\">");
        Kpi(b, L.T("Comparable", "Confrontabili"), L.T($"{comparable.Count} of {entries.Count}", $"{comparable.Count} su {entries.Count}"), L.T("municipalities whose category A is fully researched", "comuni con la categoria A censita per intero"));
        Kpi(b, L.T("Closed to robots", "Chiusi ai robot"), L.T($"{closed.Count} of {entries.Count}", $"{closed.Count} su {entries.Count}"), L.T("their data cannot be read by a program: 0 points", "i loro dati non sono leggibili da un programma: 0 punti"));
        foreach (var (key, label, _) in SizeClasses)
        {
            var best = comparable.Where(e => e.Score.SizeClass == key).OrderByDescending(e => e.Value).ThenBy(e => e.Score.Name, StringComparer.Ordinal).FirstOrDefault();
            if (best is not null && best.Value > 0)
            {
                Kpi(b, L.T($"Best {L.Size(key)}", $"Miglior comune {L.Size(key)}"), Num(best.Value), best.Score.Name);
            }
        }

        b.Append("</div>");

        // How to read
        b.Append($"<section class=\"card\"><h2>{L.T("How this ranking works", "Come funziona questa classifica")}</h2><ul>");
        b.Append(L.T(
            "<li><b>Only category A</b>: the 12 datasets every municipality must publish in “Amministrazione Trasparente” (budgets, payments, staff, public works…). Datasets that depend on local services, or that other bodies publish, are left out: they would not compare like with like.</li>",
            "<li><b>Solo la categoria A</b>: i 12 dati che ogni comune deve pubblicare in “Amministrazione Trasparente” (bilanci, pagamenti, personale, opere pubbliche…). I dati che dipendono dai servizi locali, o che pubblicano altri enti, restano fuori: non si confronterebbero cose uguali.</li>"));
        b.Append(L.T(
            "<li><b>Only what a program can read</b>: the goal is data anyone can reuse automatically, easily and quickly. A dataset none of whose files a program can open (robots.txt forbids it, an anti-bot page, a server that refuses the connection) scores 0, and so does a whole municipality whose site is closed to robots.</li>",
            "<li><b>Solo ciò che un programma può leggere</b>: l'obiettivo sono dati che chiunque possa riusare in modo automatico, facile e veloce. Un dato di cui un programma non può aprire nessun file (lo vieta il robots.txt, una pagina anti-bot, un server che rifiuta la connessione) vale 0, e così un intero comune il cui sito è chiuso ai robot.</li>"));
        b.Append(L.T(
            "<li><b>Only full research</b>: a municipality enters the ranking once all its category A datasets have been researched (found, confirmed missing, or closed to robots). A partial score could be too kind or too harsh.</li>",
            "<li><b>Solo a censimento completo</b>: un comune entra in classifica quando tutti i suoi dati di categoria A sono stati censiti (trovati, confermati mancanti o chiusi ai robot). Un punteggio parziale potrebbe essere troppo generoso o troppo severo.</li>"));
        b.Append(L.T(
            "<li><b>Only the same size</b>: a town of 2,000 people is not ranked against a city of 150,000.</li>",
            "<li><b>Solo la stessa dimensione</b>: un paese di 2.000 abitanti non va in classifica con una città di 150.000.</li>"));
        b.Append(L.T(
            "<li><b>The score</b> (0–100) is the average of the dataset scores, weighted by priority (high 3, medium 2, low 1). Each dataset scores on availability (30), format (25), timeliness (25), historical completeness (10) and license and documentation (10). A missing dataset scores 0.</li>",
            "<li><b>Il punteggio</b> (0–100) è la media dei punteggi dei dati, pesata per priorità (alta 3, media 2, bassa 1). Ogni dato è valutato su disponibilità (30), formato (25), tempestività (25), completezza storica (10) e licenza e documentazione (10). Un dato mancante vale 0.</li>"));
        b.Append("</ul></section>");

        // One ranking per size class
        foreach (var (key, label, range) in SizeClasses)
        {
            var rows = comparable.Where(e => e.Score.SizeClass == key).OrderByDescending(e => e.Value).ThenBy(e => e.Score.Name, StringComparer.Ordinal).ToList();
            var waiting = entries.Count(e => e.Score.SizeClass == key && !e.Comparable);
            if (rows.Count == 0 && waiting == 0)
            {
                continue;
            }

            var closedHere = rows.Count(e => e.Score.Access is not null);
            b.Append(CultureInfo.InvariantCulture, $"<section class=\"card\"><h2>{E(label)}</h2><p class=\"note\">{E(range)} · {L.T($"{rows.Count} comparable", rows.Count == 1 ? "1 confrontabile" : $"{rows.Count} confrontabili")}");
            if (closedHere > 0)
            {
                b.Append(CultureInfo.InvariantCulture, $", {L.T($"of which {closedHere} closed to robots", $"di cui {closedHere} chiusi ai robot")}");
            }

            if (waiting > 0)
            {
                b.Append(CultureInfo.InvariantCulture, $", {L.T($"{waiting} not yet comparable", $"{waiting} non ancora confrontabili")}");
            }

            b.Append("</p>");
            if (rows.Count == 0)
            {
                b.Append($"<p class=\"empty\">{L.T("No municipality of this size is fully researched yet.", "Nessun comune di questa dimensione è ancora censito per intero.")}</p></section>");
                continue;
            }

            var ranked = rows.Count >= MinimumToRank;
            if (!ranked)
            {
                b.Append(CultureInfo.InvariantCulture, $"<p class=\"note\">{L.T($"Fewer than {MinimumToRank} comparable municipalities: shown without a rank until there are more.", $"Meno di {MinimumToRank} comuni confrontabili: mostrati senza posizione finché non ce ne saranno di più.")}</p>");
            }

            Ranking(b, rows, ranked);
            b.Append("</section>");
        }

        // Closed to robots
        if (closed.Count > 0)
        {
            b.Append($"<section class=\"card\"><h2>{L.T("Closed to robots", "Chiusi ai robot")}</h2>");
            b.Append(L.T(
                $"<p class=\"note\">{closed.Count} of {entries.Count} municipalities do not let a program read their website or their Amministrazione trasparente. We never get around a block: their data score 0 until they open, and the next survey reads them again.</p>",
                $"<p class=\"note\">{closed.Count} comuni su {entries.Count} non lasciano leggere a un programma il sito o l'Amministrazione trasparente. Non aggiriamo mai un blocco: i loro dati valgono 0 finché non aprono, e il censimento successivo li rilegge.</p>"));
            b.Append("<div class=\"bars\">");
            var reasons = closed.GroupBy(e => e.Score.Access!.Reason).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).ToList();
            var most = reasons.Max(g => g.Count());
            foreach (var g in reasons)
            {
                var names = string.Join(", ", g.Select(e => e.Score.Name).Order(StringComparer.Ordinal));
                b.Append(CultureInfo.InvariantCulture, $"<div class=\"row\" tabindex=\"0\" data-tip=\"{E(names)}\"><span class=\"name\">{E(L.AccessReason(g.Key))}</span>");
                b.Append(CultureInfo.InvariantCulture, $"<span><span class=\"bar\" style=\"display:block;width:{Width(100.0 * g.Count() / most)}%\"></span></span><span class=\"fig\">{g.Count()}</span></div>");
            }

            b.Append("</div>");
            b.Append(L.T(
                "<p class=\"note\">What would change it: allowing automated clients in robots.txt (with a reasonable pace), serving the pages without anti-bot challenges, and accepting connections from data-centre addresses. A platform vendor can do it for all its municipalities at once.</p></section>",
                "<p class=\"note\">Cosa cambierebbe le cose: consentire i client automatici nel robots.txt (con un ritmo ragionevole), servire le pagine senza verifiche anti-bot e accettare le connessioni dagli indirizzi dei data center. Un fornitore di piattaforma può farlo per tutti i suoi comuni in una volta.</p></section>"));
        }

        // Where points are lost
        b.Append($"<section class=\"card\"><h2>{L.T("Where the points are lost", "Dove si perdono i punti")}</h2>");
        b.Append(L.T(
            "<p class=\"note\">Share of the available points obtained in each part of the score, over the published category A datasets of the comparable municipalities.</p>",
            "<p class=\"note\">Quota dei punti disponibili ottenuta in ogni parte del punteggio, sui dati di categoria A pubblicati dai comuni confrontabili.</p>"));
        ComponentBars(b, comparable);
        b.Append("</section>");

        // Formats
        var published = entries.SelectMany(e => e.Score.Datasets.Where(d => d.Category == Category && d.Status == "published")).ToList();
        b.Append($"<section class=\"card\"><h2>{L.T("In what format?", "In che formato?")}</h2>");
        b.Append(CultureInfo.InvariantCulture, $"<p class=\"note\">{L.T($"Best format actually found in the latest edition of each published category A dataset, across all {entries.Count} municipalities ({published.Count} datasets).", $"Miglior formato realmente trovato nell'ultima edizione di ogni dato di categoria A pubblicato, in tutti i {entries.Count} comuni ({published.Count} dati).")}</p>");
        FormatMix(b, published);
        Champions(b, entries);
        b.Append("</section>");

        // Not yet comparable
        var others = entries.Where(e => !e.Comparable).OrderByDescending(e => e.Researched).ThenBy(e => e.Score.Name, StringComparer.Ordinal).ToList();
        if (others.Count > 0)
        {
            b.Append($"<section class=\"card\"><h2>{L.T("Not yet comparable", "Non ancora confrontabili")}</h2>");
            b.Append(L.T(
                "<p class=\"note\">The partial score counts only the datasets researched so far: it is shown for information, not for ranking.</p>",
                "<p class=\"note\">Il punteggio parziale conta solo i dati censiti finora: è mostrato per informazione, non per la classifica.</p>"));
            b.Append($"<div class=\"table-wrap\"><table><thead><tr><th>{L.T("Municipality", "Comune")}</th><th>{L.T("Size", "Dimensione")}</th><th class=\"num\">{L.T("Researched", "Censiti")}</th><th class=\"num\">{L.T("Partial score", "Punteggio parziale")}</th><th>{L.T("Why", "Perché")}</th></tr></thead><tbody>");
            foreach (var e in others)
            {
                b.Append(CultureInfo.InvariantCulture, $"<tr><td><a href=\"{SitePages.MunicipalityFile(e.Score.IstatCode)}\">{E(e.Score.Name)}</a></td><td>{E(L.Size(e.Score.SizeClass))}</td>");
                b.Append(CultureInfo.InvariantCulture, $"<td class=\"num nowrap\">{e.Researched} / {e.Total}</td><td class=\"num sub\">{Num(e.Value)}</td><td>{E(Why(input, e))}</td></tr>");
            }

            b.Append("</tbody></table></div></section>");
        }

        b.Append(CultureInfo.InvariantCulture, $"<section class=\"card\"><h2>{L.T("Download", "Scarica")}</h2><p>{L.T("The numbers on this page come from", "I numeri di questa pagina vengono da")} {SiteGenerator.Repo(input.RepositoryUrl, "scores/latest")}, {L.T("which holds every score dataset by dataset, with the actions that would raise it, one file per province.", "che contiene ogni punteggio dato per dato, con le azioni che lo alzerebbero, un file per provincia.")}</p></section>");
        SiteLayout.Close(b);
        return b.ToString();
    }

    /// <summary>Why a municipality is not comparable yet, in words a reader can act on.</summary>
    public static string Why(SitePages.Inputs input, Entry e)
    {
        var left = e.Total - e.Researched;
        var survey = input.Survey?.Municipalities.FirstOrDefault(x => x.IstatCode == e.Score.IstatCode);
        var platform = survey?.TransparencyPlatform is { } id
            ? input.Platforms?.Platforms.FirstOrDefault(p => p.Kind == PlatformKind.Transparency && p.Id == id)
            : null;
        var still = L.T($"{left} of {e.Total} datasets still to research", $"{left} dati su {e.Total} ancora da censire");
        if (platform is not null && platform.Adapter != AdapterStatus.Available)
        {
            return L.T($"{still}: no automatic reader yet for its platform ({platform.Name})", $"{still}: ancora nessun lettore automatico per la sua piattaforma ({platform.Name})");
        }

        return L.T($"{still} by hand", $"{still} a mano");
    }

    private static void Ranking(StringBuilder b, List<Entry> rows, bool ranked)
    {
        b.Append("<ol class=\"rank\">");
        var position = 0;
        double? previous = null;
        for (var i = 0; i < rows.Count; i++)
        {
            var e = rows[i];
            if (e.Value != previous)
            {
                position = i + 1; // ties share a position
                previous = e.Value;
            }

            var population = e.Population is { } p ? $"{L.N(p, "#,0")} {L.T("inhabitants", "abitanti")}" : "";
            string tip;
            if (e.Score.Access is { } access)
            {
                population += $" · {L.T("closed to robots", "chiuso ai robot")}: {L.AccessReason(access.Reason)}";
                tip = $"{e.Score.Name}: {Num(e.Value)} / 100 · " + L.T(
                    $"{L.AccessScope(access.Scope)} cannot be read by a program ({L.AccessReason(access.Reason)})",
                    $"{L.AccessScope(access.Scope)} non è leggibile da un programma ({L.AccessReason(access.Reason)})");
            }
            else
            {
                tip = $"{e.Score.Name}: {Num(e.Value)} / 100 · " + L.T($"{e.Published} of {e.Total} published, {e.Missing} missing", $"{e.Published} su {e.Total} pubblicati, {e.Missing} mancanti") + " · "
                    + string.Join(" · ", ComponentShares(e).Select(c => $"{c.Label} {Pct(c.Share)}"));
            }
            b.Append(CultureInfo.InvariantCulture, $"<li class=\"row\" tabindex=\"0\" data-tip=\"{E(tip)}\">");
            b.Append(ranked ? string.Create(CultureInfo.InvariantCulture, $"<span class=\"pos{(position <= 3 ? " top" : "")}\">{position}</span>") : "<span class=\"pos\"></span>");
            b.Append(CultureInfo.InvariantCulture, $"<span class=\"name\"><a href=\"{SitePages.MunicipalityFile(e.Score.IstatCode)}\">{E(e.Score.Name)}</a><small>{E(population)}</small><span class=\"mbar\" style=\"width:{Width(e.Value ?? 0)}%\"></span></span>");
            b.Append(CultureInfo.InvariantCulture, $"<span class=\"track\"><span class=\"bar\" style=\"width:{Width(e.Value ?? 0)}%\"></span></span><span class=\"fig\">{Num(e.Value)}</span></li>");
        }

        b.Append("</ol>");
    }

    /// <summary>Points obtained ÷ points available, per component, over the published category A datasets.</summary>
    public static IEnumerable<(string Label, double? Share)> ComponentShares(Entry e) => Shares([e]);

    private static IEnumerable<(string Label, double? Share)> Shares(IEnumerable<Entry> entries)
    {
        var datasets = entries.SelectMany(e => e.Score.Datasets.Where(d => d.Category == Category && d.Status == "published")).ToList();
        foreach (var (label, get) in Components)
        {
            var parts = datasets.Select(get).Where(c => c is { Max: > 0 }).ToList();
            yield return (label, parts.Count == 0 ? null : 100.0 * parts.Sum(c => c!.Points) / parts.Sum(c => c!.Max));
        }
    }

    private static void ComponentBars(StringBuilder b, List<Entry> comparable)
    {
        if (comparable.Count == 0)
        {
            b.Append($"<p class=\"empty\">{L.T("No comparable municipality yet.", "Ancora nessun comune confrontabile.")}</p>");
            return;
        }

        b.Append("<div class=\"bars\">");
        foreach (var (label, share) in Shares(comparable))
        {
            b.Append(CultureInfo.InvariantCulture, $"<div class=\"row\" tabindex=\"0\" data-tip=\"{E($"{label}: {Pct(share)} {L.T("of the available points", "dei punti disponibili")}")}\"><span class=\"name\">{E(label)}</span>");
            b.Append(CultureInfo.InvariantCulture, $"<span><span class=\"bar\" style=\"display:block;width:{Width(share ?? 0)}%\"></span></span><span class=\"fig\">{Pct(share)}</span></div>");
        }

        b.Append("</div>");
    }

    private static void FormatMix(StringBuilder b, List<DatasetScore> published)
    {
        if (published.Count == 0)
        {
            b.Append($"<p class=\"empty\">{L.T("No published dataset yet.", "Ancora nessun dato pubblicato.")}</p>");
            return;
        }

        var counts = Formats.Select(f => (f.Key, f.Label, f.Css, Count: published.Count(d => (d.FormatClass ?? "none") == f.Key))).Where(f => f.Count > 0).ToList();
        b.Append("<div class=\"stack\" role=\"img\" aria-label=\"").Append(E(string.Join(", ", counts.Select(c => $"{c.Label} {c.Count}")))).Append("\">");
        foreach (var c in counts)
        {
            var share = 100.0 * c.Count / published.Count;
            b.Append(CultureInfo.InvariantCulture, $"<span class=\"{c.Css}\" style=\"flex-grow:{c.Count}\" tabindex=\"0\" data-tip=\"{E($"{c.Label}: {c.Count} {L.T("of", "su")} {published.Count} ({Pct(share)})")}\"></span>");
        }

        b.Append("</div><div class=\"legend\">");
        foreach (var c in counts)
        {
            b.Append(CultureInfo.InvariantCulture, $"<span><i class=\"sw {c.Css}\"></i>{E(c.Label)} {c.Count} ({Pct(100.0 * c.Count / published.Count)})</span>");
        }

        b.Append("</div>");
    }

    /// <summary>The municipalities that publish some category A data in a reusable format: the good examples.</summary>
    private static void Champions(StringBuilder b, IReadOnlyList<Entry> entries)
    {
        var rows = entries
            .Select(e => (e.Score, Machine: Count(e, "machine_readable"), Sheet: Count(e, "spreadsheet")))
            .Where(r => r.Machine + r.Sheet > 0)
            .OrderByDescending(r => r.Machine).ThenByDescending(r => r.Sheet).ThenBy(r => r.Score.Name, StringComparer.Ordinal)
            .ToList();
        b.Append($"<h2 style=\"margin-top:20px\">{L.T("Good examples", "Buoni esempi")}</h2>");
        if (rows.Count == 0)
        {
            b.Append($"<p class=\"empty\">{L.T("No municipality publishes category A data in a reusable format yet.", "Ancora nessun comune pubblica dati di categoria A in un formato riusabile.")}</p>");
            return;
        }

        b.Append(L.T(
            "<p class=\"note\">Municipalities that publish at least one category A dataset as data (CSV, JSON, XML…) or as a spreadsheet, so it can be reused without copying numbers out of a PDF.</p>",
            "<p class=\"note\">Comuni che pubblicano almeno un dato di categoria A come dato vero (CSV, JSON, XML…) o come foglio di calcolo, così che si possa riusare senza ricopiare i numeri da un PDF.</p>"));
        b.Append($"<div class=\"table-wrap\"><table><thead><tr><th>{L.T("Municipality", "Comune")}</th><th>{L.T("Size", "Dimensione")}</th><th class=\"num\">{L.T("Machine-readable", "Leggibili da macchina")}</th><th class=\"num\">{L.T("Spreadsheet", "Fogli di calcolo")}</th></tr></thead><tbody>");
        foreach (var (score, machine, sheet) in rows)
        {
            b.Append(CultureInfo.InvariantCulture, $"<tr><td><a href=\"{SitePages.MunicipalityFile(score.IstatCode)}\">{E(score.Name)}</a></td><td>{E(L.Size(score.SizeClass))}</td><td class=\"num\">{machine}</td><td class=\"num\">{sheet}</td></tr>");
        }

        b.Append("</tbody></table></div>");

        static int Count(Entry e, string format) =>
            e.Score.Datasets.Count(d => d.Category == Category && d.Status == "published" && d.FormatClass == format);
    }

    private static void Kpi(StringBuilder b, string label, string value, string detail) =>
        b.Append(CultureInfo.InvariantCulture, $"<div class=\"kpi\"><div class=\"label\">{E(label)}</div><div class=\"value\">{E(value)}</div><div class=\"detail\">{E(detail)}</div></div>");

    private static string Doc(SitePages.Inputs input, string path) =>
        input.RepositoryUrl is { } url ? $"{url}/blob/main/{path}" : path;

    private static string Width(double value) => Math.Clamp(value, 0, 100).ToString("0.#", CultureInfo.InvariantCulture);

    private static string Num(double? value) => value is null ? "–" : L.N(value.Value, "0.0");

    private static string Pct(double? value) => value is null ? "–" : L.N(value.Value, "0") + "%";

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
