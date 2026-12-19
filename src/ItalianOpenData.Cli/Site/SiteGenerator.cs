using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.Scoring;
using ItalianOpenData.Util;

namespace ItalianOpenData.Site;

/// <summary>
/// Builds the static GitHub Pages site: the page of aggregate statistics, the pages of <see cref="SitePages"/> and the raw data files.
/// No JavaScript framework and no external assets: the page works offline and loads instantly.
/// </summary>
public static class SiteGenerator
{
    private static IEnumerable<(string Key, string Label, string Help)> FormatClassOrder =>
    [
        ("machine_readable", L.T("Machine-readable", "Leggibile da macchina"), "CSV, JSON, XML, GeoJSON, GTFS…"),
        ("spreadsheet", L.T("Spreadsheet", "Foglio di calcolo"), "XLSX, ODS, XLS"),
        ("document", L.T("Document", "Documento"), L.T("PDF with text, web page, Word…", "PDF con testo, pagina web, Word…")),
        ("image", L.T("Image or scan", "Immagine o scansione"), L.T("scanned PDF, picture", "PDF scansionato, immagine")),
        ("none", L.T("Unrecognised", "Non riconosciuto"), L.T("format not recognised", "formato non riconosciuto")),
    ];

    // Categorical slots 1–8 (light, dark), in fixed order: colour follows the municipality, never its rank.
    private static readonly (string Light, string Dark)[] Series =
    [
        ("#257de0", "#338ced"), ("#f47230", "#e76624"), ("#00b894", "#00a888"), ("#f2a600", "#d28e05"),
        ("#ee7fac", "#e24d8b"), ("#008a17", "#0aac23"), ("#6a4ce2", "#9887ef"), ("#ec4647", "#eb6263"),
    ];

    public static IReadOnlyList<string> Write(string root, Aggregates aggregates, SitePages.Inputs input)
    {
        var site = Path.Combine(root, RepoPaths.SiteDir);
        var data = Path.Combine(site, "data");
        Directory.CreateDirectory(data);
        foreach (var code in L.Languages)
        {
            var municipalities = Path.Combine(site, L.Folder(code), "municipalities");
            if (Directory.Exists(municipalities))
            {
                Directory.Delete(municipalities, recursive: true); // pages of municipalities no longer in the archive go away
            }

            Directory.CreateDirectory(municipalities);
        }

        var utf8 = new UTF8Encoding(false);

        var written = new List<string>();
        void Save(string relative, string content)
        {
            var path = Path.Combine(site, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content, utf8);
            written.Add(RepoPaths.Relative(root, path));
        }

        // Every page twice: English at the root, Italian under it/. The data files are shared.
        foreach (var code in L.Languages)
        {
            L.Set(code);
            var folder = L.Folder(code);
            Save(folder + "index.html", Page(aggregates, input.RepositoryUrl, input.Repository?.Catalog));
            Save(folder + "municipalities/index.html", SitePages.MunicipalityList(input));
            foreach (var m in input.Scores.Municipalities)
            {
                Save(folder + SitePages.MunicipalityFile(m.IstatCode), SitePages.Municipality(input, m));
            }

            Save(folder + "rankings.html", RankingsPage.Page(input));
            Save(folder + "survey.html", SitePages.Survey(input));
            Save(folder + "discoveries.html", SitePages.Discoveries(input, input.Repository?.Catalog));
            Save(folder + "links.html", SitePages.Links(input));
            Save(folder + "reasons.html", ReasonsPage.Page(input));
        }

        L.Set("en");
        Save(".nojekyll", "");

        Save("data/aggregates.json", JsonSerializer.Serialize(aggregates, AppJsonContext.Default.Aggregates) + "\n");
        // Scores, links, discoveries and history are not copied here: with all of Italy they would take the site past
        // what GitHub Pages accepts (1 GB). The download list points to them in the repository.
        if (input.Survey is not null)
        {
            Save("data/survey.json", JsonSerializer.Serialize(input.Survey, AppJsonContext.Default.SurveyFile) + "\n");
        }

        return written;
    }

    /// <summary>A folder of the repository, as a link when its address is known.</summary>
    internal static string Repo(string? repositoryUrl, string folder) =>
        repositoryUrl is null ? $"<code>{folder}/</code>" : $"<a href=\"{E(repositoryUrl)}/tree/main/{folder}\"><code>{folder}/</code></a>";

    public static string Page(Aggregates a, string? repositoryUrl, Catalog? catalog = null)
    {
        var b = new StringBuilder();
        var data = L.Shared("") + "data/";
        SiteLayout.Open(b, L.T("Italian Open Data — statistics", "Italian Open Data — statistiche"), L.T("How Italian municipalities publish open data: availability, formats, timeliness and what is missing.", "Come i comuni italiani pubblicano i dati aperti: disponibilità, formati, tempestività e cosa manca."), "", "index.html");
        b.Append("<h1>Italian Open Data</h1>");
        b.Append(L.T(
            "<p class=\"sub\">An independent, citizen-built index of the public data published by Italian municipalities: what exists, where it is, in what state, and what is missing. Data count only if a program can read them.</p>",
            "<p class=\"sub\">Un indice indipendente, costruito da cittadini, dei dati pubblici dei comuni italiani: cosa esiste, dove si trova, in che stato è e cosa manca. Un dato conta solo se un programma riesce a leggerlo.</p>"));
        var checkedAt = a.LinksCheckedAt is { } c ? c.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture) : L.T("never", "mai");
        b.Append($"<p class=\"note\">{L.T("Scoring method", "Metodo di punteggio")} v{E(a.MethodVersion)} · {L.T("catalog", "catalogo")} v{E(a.CatalogVersion)} · {L.T("reference date", "data di riferimento")} {a.ReferenceDate:yyyy-MM-dd} · {L.T("links checked", "link controllati")} {checkedAt}</p>");

        // Headline numbers
        var working = a.LinksTotal == 0 ? (double?)null : 100.0 * a.LinksWorking / a.LinksTotal;
        var machine = a.LinksWorking == 0 ? (double?)null : 100.0 * a.FormatClasses.GetValueOrDefault("machine_readable") / a.LinksWorking;
        b.Append("<div class=\"kpis\">");
        Kpi(b, L.T("Municipalities", "Comuni"), a.Municipalities.ToString(CultureInfo.InvariantCulture), L.T($"{a.DatasetsInCatalog} datasets expected each", $"{a.DatasetsInCatalog} dati attesi per ciascuno"));
        var closed = a.MunicipalityScores.Count(m => m.Access is not null);
        Kpi(b, L.T("Closed to robots", "Chiusi ai robot"), $"{closed}", L.T($"of {a.Municipalities} municipalities: their data score 0", $"comuni su {a.Municipalities}: i loro dati valgono 0"));
        Kpi(b, L.T("Census progress", "Censimento"), Pct(a.CensusProgress), L.T($"{a.Published} published · {a.Missing} missing · {a.Unreadable} closed to robots · {a.ToVerify} to research", $"{a.Published} pubblicati · {a.Missing} mancanti · {a.Unreadable} chiusi ai robot · {a.ToVerify} da censire"));
        Kpi(b, L.T("Working links", "Link funzionanti"), Pct(working), L.T($"{a.LinksWorking} of {a.LinksTotal} checked", $"{a.LinksWorking} su {a.LinksTotal} controllati"));
        Kpi(b, L.T("Machine-readable", "Leggibili da macchina"), Pct(machine), L.T("share of working links", "quota dei link funzionanti"));
        b.Append("</div>");

        // Municipalities: meter list per index
        b.Append($"<section class=\"card\"><h2>{L.T("Municipalities", "Comuni")}</h2>");
        b.Append(L.T(
            "<p class=\"note\">Municipalities of different size are not directly comparable: compare each with itself over time, or with municipalities of the same size (see the <a href=\"rankings.html\">rankings</a>).</p>",
            "<p class=\"note\">Comuni di dimensioni diverse non sono direttamente confrontabili: confronta ciascuno con se stesso nel tempo, o con comuni della stessa dimensione (vedi le <a href=\"rankings.html\">classifiche</a>).</p>"));
        b.Append($"<div class=\"table-wrap\"><table><thead><tr><th>{L.T("Municipality", "Comune")}</th><th>{L.T("Size", "Dimensione")}</th><th>{L.T("Publication index", "Indice di pubblicazione")}</th><th>{L.T("Coverage index", "Indice di copertura")}</th><th>{L.T("Census", "Censimento")}</th><th class=\"num\">Link</th></tr></thead><tbody>");
        foreach (var m in a.MunicipalityScores.OrderBy(m => m.Name, StringComparer.Ordinal))
        {
            var access = m.Access is { } x ? $"<br><span class=\"badge st-unreadable\">{E(L.T("closed to robots", "chiuso ai robot"))}: {E(L.AccessReason(x.Reason))}</span>" : "";
            b.Append($"<tr><td><a href=\"{SitePages.MunicipalityFile(m.IstatCode)}\">{E(m.Name)}</a><br><small class=\"sub\">{E(m.Province)} · ISTAT {E(m.IstatCode)}</small>{access}</td><td>{E(L.Size(m.SizeClass))}</td>");
            Meter(b, m.PublicationIndex, $"{m.Name}: {L.T("publication index", "indice di pubblicazione")}", "/ 100");
            Meter(b, m.CoverageIndex, $"{m.Name}: {L.T("coverage index", "indice di copertura")}", "%");
            Meter(b, m.CensusProgress, $"{m.Name}: {L.T("census progress", "avanzamento del censimento")}", "%");
            b.Append($"<td class=\"num\">{m.LinksWorking} / {m.LinksTotal}</td></tr>");
        }

        b.Append("</tbody></table></div>");
        b.Append(L.T(
            "<p class=\"note\"><b>Publication index</b>: how well the municipality publishes the data it is responsible for. <b>Coverage index</b>: share of researched datasets a citizen can find somewhere. <b>Census</b>: share of the catalog researched so far. <b>Closed to robots</b>: the website, or its Amministrazione trasparente, does not let programs read it, so its data score 0.</p></section>",
            "<p class=\"note\"><b>Indice di pubblicazione</b>: quanto bene il comune pubblica i dati di cui è responsabile. <b>Indice di copertura</b>: quota dei dati censiti che un cittadino trova da qualche parte. <b>Censimento</b>: quota del catalogo già censita. <b>Chiuso ai robot</b>: il sito, o la sua Amministrazione trasparente, non si lascia leggere dai programmi, quindi i suoi dati valgono 0.</p></section>"));

        // Formats of working links
        b.Append($"<section class=\"card\"><h2>{L.T("How reusable is the data?", "Quanto sono riusabili i dati?")}</h2><p class=\"note\">{L.T("Working links by the format actually found in the file, not the one declared.", "Link funzionanti per formato realmente trovato nel file, non quello dichiarato.")}</p>");
        if (a.LinksWorking == 0)
        {
            b.Append($"<p class=\"empty\">{L.T("No working link yet.", "Ancora nessun link funzionante.")}</p>");
        }
        else
        {
            b.Append("<div class=\"bars\">");
            var max = FormatClassOrder.Max(f => a.FormatClasses.GetValueOrDefault(f.Key));
            foreach (var (key, label, help) in FormatClassOrder)
            {
                var count = a.FormatClasses.GetValueOrDefault(key);
                if (key == "none" && count == 0)
                {
                    continue;
                }

                Bar(b, label, help, count, max, a.LinksWorking);
            }

            b.Append("</div>");
        }

        b.Append("</section>");

        // Link health
        b.Append($"<section class=\"card\"><h2>{L.T("Link health", "Stato dei link")}</h2><p class=\"note\">{L.T("Result of the last check of every link in the archive.", "Esito dell'ultimo controllo di ogni link dell'archivio.")}</p>");
        if (a.LinksTotal == 0)
        {
            b.Append($"<p class=\"empty\">{L.T("No link checked yet.", "Ancora nessun link controllato.")}</p>");
        }
        else
        {
            b.Append("<div class=\"bars\">");
            var max = a.Outcomes.Values.Max();
            foreach (var (outcome, count) in a.Outcomes.OrderByDescending(o => o.Value).ThenBy(o => o.Key, StringComparer.Ordinal))
            {
                Bar(b, L.Outcome(outcome), null, count, max, a.LinksTotal);
            }

            b.Append("</div>");
        }

        b.Append("</section>");

        // Most often missing
        b.Append($"<section class=\"card\"><h2>{L.T("Most often missing", "Mancano più spesso")}</h2><p class=\"note\">{L.T("Datasets that researched municipalities do not publish.", "Dati che i comuni censiti non pubblicano.")}</p>");
        if (a.MostOftenMissing.Count == 0)
        {
            b.Append($"<p class=\"empty\">{L.T("Nothing missing among the datasets researched so far.", "Non manca nulla tra i dati censiti finora.")}</p>");
        }
        else
        {
            b.Append($"<table><thead><tr><th>{L.T("Code", "Codice")}</th><th>{L.T("Dataset", "Dato")}</th><th class=\"num\">{L.T("Missing in", "Manca in")}</th></tr></thead><tbody>");
            foreach (var m in a.MostOftenMissing)
            {
                var title = L.It ? catalog?.Dataset(m.Id)?.TitleIt ?? m.Title : m.Title;
                b.Append($"<tr><td>{E(m.Id)}</td><td>{E(title)}</td><td class=\"num\">{m.MissingIn} {L.T("of", "su")} {m.ResearchedIn}</td></tr>");
            }

            b.Append("</tbody></table>");
        }

        b.Append("</section>");

        // Trend
        b.Append($"<section class=\"card\"><h2>{L.T("Publication index over time", "Indice di pubblicazione nel tempo")}</h2>");
        TrendChart(b, a);
        b.Append("</section>");

        // Data and footer
        b.Append($"<section class=\"card\"><h2>{L.T("Download the data", "Scarica i dati")}</h2><p>{L.T("Everything on this page is open data (CC BY 4.0):", "Tutto ciò che è in questa pagina è un dato aperto (CC BY 4.0):")}</p><ul>");
        b.Append($"<li><a href=\"{data}aggregates.json\">aggregates.json</a> — {L.T("the statistics on this page", "le statistiche di questa pagina")}</li>");
        b.Append($"<li>{Repo(repositoryUrl, "scores/latest")} — {L.T("every score, dataset by dataset, with the actions that would raise it; one file per province, by its ISTAT code", "ogni punteggio, dato per dato, con le azioni che lo alzerebbero; un file per provincia, col suo codice ISTAT")}</li>");
        b.Append($"<li>{Repo(repositoryUrl, "scores/history")} — {L.T("every index over time, one file per day", "ogni indice nel tempo, un file per giorno")}</li>");
        b.Append($"<li>{Repo(repositoryUrl, "state/latest")} — {L.T("the last check of every link: outcome, format found, size, since when it fails", "l'ultimo controllo di ogni link: esito, formato trovato, dimensione, da quando non funziona")}</li>");
        b.Append($"<li><a href=\"{data}survey.json\">survey.json</a> — {L.T("the platform of every municipality", "la piattaforma di ogni comune")} (<a href=\"survey.html\">{L.T("as a page", "come pagina")}</a>)</li>");
        b.Append($"<li>{Repo(repositoryUrl, "discoveries/latest")} — {L.T("what the adapters found, one file per province", "cosa hanno trovato gli adattatori, un file per provincia")} (<a href=\"discoveries.html\">{L.T("as a page", "come pagina")}</a>)</li>");
        if (repositoryUrl is not null)
        {
            b.Append($"<li><a href=\"{E(repositoryUrl)}\">{L.T("The repository", "Il repository")}</a> — {L.T("catalog, records, the full log of observations and the source code", "catalogo, schede, il registro completo delle osservazioni e il codice sorgente")}</li>");
        }

        b.Append("</ul></section>");
        SiteLayout.Close(b);
        return b.ToString();
    }

    private static void TrendChart(StringBuilder b, Aggregates a)
    {
        var dates = a.PublicationIndexHistory.Select(p => p.Date).Distinct().Order().ToList();
        if (dates.Count < 2)
        {
            b.Append($"<p class=\"empty\">{L.T("The trend appears after at least two runs.", "L'andamento compare dopo almeno due giri.")}</p>");
            return;
        }

        // Colour slot follows the municipality (fixed order by ISTAT code), never how many have data.
        var ordered = a.MunicipalityScores.OrderBy(m => m.IstatCode, StringComparer.Ordinal).ToList();
        if (ordered.Count > Series.Length)
        {
            b.Append($"<p class=\"empty\">{L.T("Too many municipalities for one chart: the history is in the repository, one file per day (scores/history/).", "Troppi comuni per un solo grafico: la storia è nel repository, un file per giorno (scores/history/).")}</p>");
            return;
        }

        const int width = 640, height = 240, left = 36, right = 110, top = 12, bottom = 28;
        double X(DateOnly d) => left + ((width - left - right) * (d.DayNumber - dates[0].DayNumber) / (double)Math.Max(1, dates[^1].DayNumber - dates[0].DayNumber));
        double Y(double v) => top + ((height - top - bottom) * (1 - (v / 100)));

        var withData = a.PublicationIndexHistory.Select(p => p.IstatCode).ToHashSet(StringComparer.Ordinal);
        var municipalities = ordered.Select((m, slot) => (m, slot)).Where(x => withData.Contains(x.m.IstatCode)).ToList();
        var style = new StringBuilder();
        foreach (var (m, slot) in municipalities)
        {
            style.Append($".s{slot}{{--c:{Series[slot].Light}}}@media (prefers-color-scheme:dark){{.s{slot}{{--c:{Series[slot].Dark}}}}}");
        }

        // A legend only when there is more than one line; lines are also named at their ends.
        if (municipalities.Count > 1)
        {
            b.Append("<div class=\"legend\">");
            foreach (var (m, slot) in municipalities)
            {
                b.Append($"<span class=\"s{slot}\"><i style=\"background:var(--c)\"></i>{E(m.Name)}</span>");
            }

            b.Append("</div>");
        }

        b.Append($"<style>{style}</style>");
        b.Append($"<div class=\"table-wrap\"><svg viewBox=\"0 0 {width} {height}\" width=\"100%\" style=\"min-width:480px\" role=\"img\" aria-label=\"{L.T("Publication index over time, by municipality", "Indice di pubblicazione nel tempo, per comune")}\">");
        foreach (var tick in new[] { 0, 25, 50, 75, 100 })
        {
            var y = F(Y(tick));
            b.Append($"<line x1=\"{left}\" x2=\"{width - right}\" y1=\"{y}\" y2=\"{y}\" stroke=\"var({(tick == 0 ? "--axis" : "--grid")})\" stroke-width=\"1\"/>");
            b.Append($"<text x=\"{left - 6}\" y=\"{y}\" text-anchor=\"end\" dominant-baseline=\"middle\">{tick}</text>");
        }

        b.Append($"<text x=\"{left}\" y=\"{height - 6}\">{dates[0]:yyyy-MM-dd}</text>");
        b.Append($"<text x=\"{width - right}\" y=\"{height - 6}\" text-anchor=\"end\">{dates[^1]:yyyy-MM-dd}</text>");

        foreach (var (m, i) in municipalities)
        {
            var points = a.PublicationIndexHistory.Where(p => p.IstatCode == m.IstatCode).OrderBy(p => p.Date).ToList();
            if (points.Count == 0)
            {
                continue;
            }

            b.Append($"<g class=\"s{i}\">");
            b.Append($"<polyline fill=\"none\" stroke=\"var(--c)\" stroke-width=\"2\" stroke-linejoin=\"round\" points=\"{string.Join(' ', points.Select(p => $"{F(X(p.Date))},{F(Y(p.Value))}"))}\"/>");
            foreach (var p in points)
            {
                var tip = $"{m.Name} · {p.Date:yyyy-MM-dd} · {L.N(p.Value, "0.#")}";
                b.Append($"<circle cx=\"{F(X(p.Date))}\" cy=\"{F(Y(p.Value))}\" r=\"4\" fill=\"var(--c)\" stroke=\"var(--surface)\" stroke-width=\"2\"/>");
                b.Append($"<circle cx=\"{F(X(p.Date))}\" cy=\"{F(Y(p.Value))}\" r=\"12\" fill=\"transparent\" tabindex=\"0\" data-tip=\"{E(tip)}\"/>");
            }

            var last = points[^1];
            b.Append($"<text x=\"{F(X(last.Date) + 10)}\" y=\"{F(Y(last.Value))}\" dominant-baseline=\"middle\" style=\"fill:var(--ink)\">{E(m.Name)}</text>");
            b.Append("</g>");
        }

        b.Append("</svg></div>");
    }

    private static void Kpi(StringBuilder b, string label, string value, string detail) =>
        b.Append($"<div class=\"kpi\"><div class=\"label\">{E(label)}</div><div class=\"value\">{E(value)}</div><div class=\"detail\">{E(detail)}</div></div>");

    private static void Meter(StringBuilder b, double? value, string name, string unit)
    {
        if (value is null)
        {
            b.Append($"<td><div class=\"meter\" tabindex=\"0\" data-tip=\"{E(name)}: {L.T("not assessed yet", "non ancora valutato")}\"><div class=\"track\" style=\"background:var(--grid)\"></div><span class=\"fig\">–</span></div></td>");
            return;
        }

        var text = L.N(value.Value, "0.#");
        var raw = value.Value.ToString("0.#", CultureInfo.InvariantCulture);
        b.Append($"<td><div class=\"meter\" tabindex=\"0\" data-tip=\"{E(name)}: {text} {E(unit)}\" role=\"meter\" aria-valuemin=\"0\" aria-valuemax=\"100\" aria-valuenow=\"{raw}\" aria-label=\"{E(name)}\"><div class=\"track\"><div class=\"fill\" style=\"width:{F(Math.Clamp(value.Value, 0, 100))}%\"></div></div><span class=\"fig\">{text}</span></div></td>");
    }

    private static void Bar(StringBuilder b, string label, string? help, int count, int max, int total)
    {
        var share = total == 0 ? 0 : 100.0 * count / total;
        var width = max == 0 ? 0 : 100.0 * count / max;
        var shareText = L.N(share, "0.#");
        var tip = $"{label}: {count} ({shareText}%)";
        b.Append($"<div class=\"row\" tabindex=\"0\" data-tip=\"{E(tip)}\"><div class=\"name\">{E(label)}{(help is null ? "" : $"<small>{E(help)}</small>")}</div>");
        b.Append($"<div data-tip=\"{E(tip)}\"><div class=\"bar\" style=\"width:{F(width)}%\"></div></div><div class=\"fig\">{count} · {shareText}%</div></div>");
    }

    private static string Pct(double? value) => value is null ? "–" : L.N(value.Value, "0.#") + "%";

    private static string F(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
