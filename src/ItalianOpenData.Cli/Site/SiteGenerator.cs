using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using ItalianOpenData.Loading;
using ItalianOpenData.Scoring;
using ItalianOpenData.Util;

namespace ItalianOpenData.Site;

/// <summary>
/// Builds the static GitHub Pages site: the page of aggregate statistics, the pages of <see cref="SitePages"/> and the raw data files.
/// No JavaScript framework and no external assets: the page works offline and loads instantly.
/// </summary>
public static class SiteGenerator
{
    private static readonly (string Key, string Label, string Help)[] FormatClassOrder =
    [
        ("machine_readable", "Machine-readable", "CSV, JSON, XML, GeoJSON, GTFS…"),
        ("spreadsheet", "Spreadsheet", "XLSX, ODS, XLS"),
        ("document", "Document", "PDF with text, web page, Word…"),
        ("image", "Image or scan", "scanned PDF, picture"),
        ("none", "Unrecognised", "format not recognised"),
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
        var municipalities = Path.Combine(site, "municipalities");
        Directory.CreateDirectory(data);
        if (Directory.Exists(municipalities))
        {
            Directory.Delete(municipalities, recursive: true); // pages of municipalities no longer in the archive go away
        }

        Directory.CreateDirectory(municipalities);
        var utf8 = new UTF8Encoding(false);

        var written = new List<string>();
        void Save(string relative, string content)
        {
            var path = Path.Combine(site, relative);
            File.WriteAllText(path, content, utf8);
            written.Add(RepoPaths.Relative(root, path));
        }

        Save("index.html", Page(aggregates, input.RepositoryUrl));
        Save(".nojekyll", "");
        Save("municipalities/index.html", SitePages.MunicipalityList(input));
        foreach (var m in input.Scores.Municipalities)
        {
            Save(SitePages.MunicipalityFile(m.IstatCode), SitePages.Municipality(input, m));
        }

        Save("rankings.html", RankingsPage.Page(input));
        Save("survey.html", SitePages.Survey(input));
        Save("discoveries.html", SitePages.Discoveries(input, input.Repository?.Catalog));
        Save("links.html", SitePages.Links(input));

        Save("data/aggregates.json", JsonSerializer.Serialize(aggregates, AppJsonContext.Default.Aggregates) + "\n");
        Save("data/scores.json", JsonSerializer.Serialize(input.Scores, AppJsonContext.Default.ScoresFile) + "\n");
        Save("data/links.json", JsonSerializer.Serialize(input.State, AppJsonContext.Default.StateFile) + "\n");
        if (input.Survey is not null)
        {
            Save("data/survey.json", JsonSerializer.Serialize(input.Survey, AppJsonContext.Default.SurveyFile) + "\n");
        }

        if (input.Discoveries is not null)
        {
            Save("data/discoveries.json", JsonSerializer.Serialize(input.Discoveries, AppJsonContext.Default.DiscoveryFile) + "\n");
        }

        var history = Path.Combine(root, RepoPaths.ScoresHistoryFile);
        if (File.Exists(history))
        {
            Save("data/history.csv", File.ReadAllText(history));
        }

        return written;
    }

    public static string Page(Aggregates a, string? repositoryUrl)
    {
        var b = new StringBuilder();
        SiteLayout.Open(b, "Italian Open Data — statistics", "How Italian municipalities publish open data: availability, formats, timeliness and what is missing.", "", "index.html");
        b.Append("<h1>Italian Open Data</h1>");
        b.Append("<p class=\"sub\">An independent, citizen-built index of the public data published by Italian municipalities: what exists, where it is, in what state, and what is missing.</p>");
        b.Append($"<p class=\"note\">Scoring method v{E(a.MethodVersion)} · catalog v{E(a.CatalogVersion)} · reference date {a.ReferenceDate:yyyy-MM-dd} · links checked {(a.LinksCheckedAt is { } c ? c.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture) : "never")}</p>");

        // Headline numbers
        var working = a.LinksTotal == 0 ? (double?)null : 100.0 * a.LinksWorking / a.LinksTotal;
        var machine = a.LinksWorking == 0 ? (double?)null : 100.0 * a.FormatClasses.GetValueOrDefault("machine_readable") / a.LinksWorking;
        b.Append("<div class=\"kpis\">");
        Kpi(b, "Municipalities", a.Municipalities.ToString(CultureInfo.InvariantCulture), $"{a.DatasetsInCatalog} datasets expected each");
        Kpi(b, "Census progress", Pct(a.CensusProgress), $"{a.Published} published · {a.Missing} missing · {a.ToVerify} to research");
        Kpi(b, "Working links", Pct(working), $"{a.LinksWorking} of {a.LinksTotal} checked");
        Kpi(b, "Machine-readable", Pct(machine), "share of working links");
        b.Append("</div>");

        // Municipalities: meter list per index
        b.Append("<section class=\"card\"><h2>Municipalities</h2>");
        b.Append("<p class=\"note\">Municipalities of different size are not directly comparable: compare each with itself over time, or with municipalities of the same size.</p>");
        b.Append("<div class=\"table-wrap\"><table><thead><tr><th>Municipality</th><th>Size</th><th>Publication index</th><th>Coverage index</th><th>Census</th><th class=\"num\">Links</th></tr></thead><tbody>");
        foreach (var m in a.MunicipalityScores.OrderBy(m => m.Name, StringComparer.Ordinal))
        {
            b.Append($"<tr><td><a href=\"{SitePages.MunicipalityFile(m.IstatCode)}\">{E(m.Name)}</a><br><small class=\"sub\">{E(m.Province)} · ISTAT {E(m.IstatCode)}</small></td><td>{E(m.SizeClass)}</td>");
            Meter(b, m.PublicationIndex, $"{m.Name}: publication index", "/ 100");
            Meter(b, m.CoverageIndex, $"{m.Name}: coverage index", "%");
            Meter(b, m.CensusProgress, $"{m.Name}: census progress", "%");
            b.Append($"<td class=\"num\">{m.LinksWorking} / {m.LinksTotal}</td></tr>");
        }

        b.Append("</tbody></table></div>");
        b.Append("<p class=\"note\"><b>Publication index</b>: how well the municipality publishes the data it is responsible for. <b>Coverage index</b>: share of researched datasets a citizen can find somewhere. <b>Census</b>: share of the catalog researched so far.</p></section>");

        // Formats of working links
        b.Append("<section class=\"card\"><h2>How reusable is the data?</h2><p class=\"note\">Working links by the format actually found in the file, not the one declared.</p>");
        if (a.LinksWorking == 0)
        {
            b.Append("<p class=\"empty\">No working link yet.</p>");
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
        b.Append("<section class=\"card\"><h2>Link health</h2><p class=\"note\">Result of the last check of every link in the archive.</p>");
        if (a.LinksTotal == 0)
        {
            b.Append("<p class=\"empty\">No link checked yet.</p>");
        }
        else
        {
            b.Append("<div class=\"bars\">");
            var max = a.Outcomes.Values.Max();
            foreach (var (outcome, count) in a.Outcomes.OrderByDescending(o => o.Value).ThenBy(o => o.Key, StringComparer.Ordinal))
            {
                Bar(b, OutcomeLabel(outcome), null, count, max, a.LinksTotal);
            }

            b.Append("</div>");
        }

        b.Append("</section>");

        // Most often missing
        b.Append("<section class=\"card\"><h2>Most often missing</h2><p class=\"note\">Datasets that researched municipalities do not publish.</p>");
        if (a.MostOftenMissing.Count == 0)
        {
            b.Append("<p class=\"empty\">Nothing missing among the datasets researched so far.</p>");
        }
        else
        {
            b.Append("<table><thead><tr><th>Code</th><th>Dataset</th><th class=\"num\">Missing in</th></tr></thead><tbody>");
            foreach (var m in a.MostOftenMissing)
            {
                b.Append($"<tr><td>{E(m.Id)}</td><td>{E(m.Title)}</td><td class=\"num\">{m.MissingIn} of {m.ResearchedIn}</td></tr>");
            }

            b.Append("</tbody></table>");
        }

        b.Append("</section>");

        // Trend
        b.Append("<section class=\"card\"><h2>Publication index over time</h2>");
        TrendChart(b, a);
        b.Append("</section>");

        // Data and footer
        b.Append("<section class=\"card\"><h2>Download the data</h2><p>Everything on this page is open data (CC BY 4.0):</p><ul>");
        b.Append("<li><a href=\"data/aggregates.json\">aggregates.json</a> — the statistics on this page</li>");
        b.Append("<li><a href=\"data/scores.json\">scores.json</a> — every score, dataset by dataset, with the actions that would raise it</li>");
        b.Append("<li><a href=\"data/history.csv\">history.csv</a> — every index over time</li>");
        b.Append("<li><a href=\"data/links.json\">links.json</a> — the last check of every link: outcome, format found, size, since when it fails</li>");
        b.Append("<li><a href=\"data/survey.json\">survey.json</a> — the platform of every municipality (<a href=\"survey.html\">as a page</a>)</li>");
        b.Append("<li><a href=\"data/discoveries.json\">discoveries.json</a> — what the adapters found (<a href=\"discoveries.html\">as a page</a>)</li>");
        if (repositoryUrl is not null)
        {
            b.Append($"<li><a href=\"{E(repositoryUrl)}\">The repository</a> — catalog, records, the full log of observations and the source code</li>");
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
            b.Append("<p class=\"empty\">The trend appears after at least two weekly runs.</p>");
            return;
        }

        // Colour slot follows the municipality (fixed order by ISTAT code), never how many have data.
        var ordered = a.MunicipalityScores.OrderBy(m => m.IstatCode, StringComparer.Ordinal).ToList();
        if (ordered.Count > Series.Length)
        {
            b.Append("<p class=\"empty\">Too many municipalities for one chart: see <a href=\"data/history.csv\">history.csv</a>.</p>");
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
        b.Append($"<div class=\"table-wrap\"><svg viewBox=\"0 0 {width} {height}\" width=\"100%\" style=\"min-width:480px\" role=\"img\" aria-label=\"Publication index over time, by municipality\">");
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
                var tip = $"{m.Name} · {p.Date:yyyy-MM-dd} · {p.Value.ToString("0.#", CultureInfo.InvariantCulture)}";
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
            b.Append($"<td><div class=\"meter\" tabindex=\"0\" data-tip=\"{E(name)}: not assessed yet\"><div class=\"track\" style=\"background:var(--grid)\"></div><span class=\"fig\">–</span></div></td>");
            return;
        }

        var text = value.Value.ToString("0.#", CultureInfo.InvariantCulture);
        b.Append($"<td><div class=\"meter\" tabindex=\"0\" data-tip=\"{E(name)}: {text} {E(unit)}\" role=\"meter\" aria-valuemin=\"0\" aria-valuemax=\"100\" aria-valuenow=\"{text}\" aria-label=\"{E(name)}\"><div class=\"track\"><div class=\"fill\" style=\"width:{F(Math.Clamp(value.Value, 0, 100))}%\"></div></div><span class=\"fig\">{text}</span></div></td>");
    }

    private static void Bar(StringBuilder b, string label, string? help, int count, int max, int total)
    {
        var share = total == 0 ? 0 : 100.0 * count / total;
        var width = max == 0 ? 0 : 100.0 * count / max;
        var shareText = share.ToString("0.#", CultureInfo.InvariantCulture);
        var tip = $"{label}: {count} ({shareText}%)";
        b.Append($"<div class=\"row\" tabindex=\"0\" data-tip=\"{E(tip)}\"><div class=\"name\">{E(label)}{(help is null ? "" : $"<small>{E(help)}</small>")}</div>");
        b.Append($"<div data-tip=\"{E(tip)}\"><div class=\"bar\" style=\"width:{F(width)}%\"></div></div><div class=\"fig\">{count} · {shareText}%</div></div>");
    }

    private static string OutcomeLabel(string outcome) => outcome switch
    {
        "ok" => "Working",
        "not_modified" => "Working, unchanged",
        "broken_link" => "Broken link (4xx)",
        "server_error" => "Server error (5xx)",
        "timeout" => "No answer (timeout)",
        "network_error" => "Unreachable",
        "blocked_by_robots" => "Excluded by robots.txt",
        "too_large" => "Too large to check",
        "corrupted" => "Corrupted or wrong content",
        _ => outcome,
    };

    private static string Pct(double? value) => value is null ? "–" : value.Value.ToString("0.#", CultureInfo.InvariantCulture) + "%";

    private static string F(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
