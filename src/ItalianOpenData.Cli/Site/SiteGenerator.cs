using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using ItalianOpenData.Loading;
using ItalianOpenData.Scoring;
using ItalianOpenData.Util;

namespace ItalianOpenData.Site;

/// <summary>
/// Builds the static GitHub Pages site: one page of aggregate statistics plus the raw data files.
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

    public static IReadOnlyList<string> Write(string root, ScoresFile scores, Aggregates aggregates, string? repositoryUrl)
    {
        var site = Path.Combine(root, RepoPaths.SiteDir);
        var data = Path.Combine(site, "data");
        Directory.CreateDirectory(data);
        var utf8 = new UTF8Encoding(false);

        var written = new List<string>();
        void Save(string relative, string content)
        {
            var path = Path.Combine(site, relative);
            File.WriteAllText(path, content, utf8);
            written.Add(RepoPaths.Relative(root, path));
        }

        Save("index.html", Page(aggregates, repositoryUrl));
        Save(".nojekyll", "");
        Save("data/aggregates.json", JsonSerializer.Serialize(aggregates, AppJsonContext.Default.Aggregates) + "\n");
        Save("data/scores.json", JsonSerializer.Serialize(scores, AppJsonContext.Default.ScoresFile) + "\n");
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
        b.Append("""
            <!DOCTYPE html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>Italian Open Data — statistics</title>
            <meta name="description" content="How Italian municipalities publish open data: availability, formats, timeliness and what is missing.">
            <style>
            :root{color-scheme:light;--surface:#ffffff;--page:#f9f9f9;--ink:#191919;--ink-2:#666666;--grid:#e7e7e7;--axis:#c2c2c2;--border:rgba(11,11,11,.10);--accent:#257de0;--track:#cce3fd;--link:#1b64be}
            @media (prefers-color-scheme:dark){:root{color-scheme:dark;--surface:#191919;--page:#0b0b0b;--ink:#efefef;--ink-2:#9c9c9c;--grid:#303030;--axis:#474747;--border:rgba(255,255,255,.10);--accent:#338ced;--track:#0e3d7e;--link:#6aabf1}}
            *{box-sizing:border-box}
            body{margin:0;background:var(--page);color:var(--ink);font:16px/1.5 system-ui,-apple-system,"Segoe UI",sans-serif}
            .viz-root{background:var(--page);min-height:100vh}
            main{max-width:960px;margin:0 auto;padding:32px 20px 64px}
            a{color:var(--link)}
            h1{font-size:28px;margin:0 0 4px}
            h2{font-size:20px;margin:0 0 4px}
            .sub,.note{color:var(--ink-2)}
            .note{font-size:14px;margin:8px 0 0}
            section.card{background:var(--surface);border:1px solid var(--border);border-radius:12px;padding:20px;margin-top:20px}
            .kpis{display:grid;grid-template-columns:repeat(auto-fit,minmax(160px,1fr));gap:12px;margin-top:20px}
            .kpi{background:var(--surface);border:1px solid var(--border);border-radius:12px;padding:16px}
            .kpi .label{color:var(--ink-2);font-size:14px}
            .kpi .value{font-size:32px;font-weight:600;line-height:1.2}
            .kpi .detail{color:var(--ink-2);font-size:13px}
            .table-wrap{overflow-x:auto;-webkit-overflow-scrolling:touch}
            table{width:100%;border-collapse:collapse;font-variant-numeric:tabular-nums}
            th,td{text-align:left;padding:8px 8px 8px 0;border-bottom:1px solid var(--grid);vertical-align:middle}
            th{color:var(--ink-2);font-weight:500;font-size:14px}
            td.num,th.num{text-align:right}
            .meter{display:flex;align-items:center;gap:8px;min-width:140px}
            .meter .track{flex:1;height:8px;border-radius:4px;background:var(--track);overflow:hidden}
            .meter .fill{height:100%;border-radius:4px;background:var(--accent)}
            .meter .fig{width:3.2em;text-align:right}
            .bars{display:grid;grid-template-columns:minmax(96px,auto) minmax(60px,1fr) auto;gap:10px 12px;align-items:center;margin-top:12px}
            .bars .name small{display:block;color:var(--ink-2);font-size:12px}
            .bars .bar{height:12px;border-radius:0 4px 4px 0;background:var(--accent);min-width:2px}
            .bars .row{display:contents}
            .bars .fig{font-variant-numeric:tabular-nums;text-align:right;white-space:nowrap}
            .empty{color:var(--ink-2);font-style:italic;margin:12px 0 0}
            .legend{display:flex;flex-wrap:wrap;gap:12px;margin:8px 0;color:var(--ink-2);font-size:14px}
            .legend i{display:inline-block;width:12px;height:2px;vertical-align:middle;margin-right:6px}
            svg text{fill:var(--ink-2);font-size:12px}
            [data-tip]{cursor:default}
            [data-tip]:focus-visible{outline:2px solid var(--accent);outline-offset:2px}
            #tip{position:fixed;z-index:10;pointer-events:none;background:var(--surface);color:var(--ink);border:1px solid var(--border);border-radius:8px;padding:6px 10px;font-size:13px;box-shadow:0 4px 16px rgba(0,0,0,.15);max-width:320px}
            footer{color:var(--ink-2);font-size:14px;margin-top:32px}
            </style>
            </head>
            <body>
            <div class="viz-root">
            <main>
            """);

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
            b.Append($"<tr><td>{E(m.Name)}<br><small class=\"sub\">{E(m.Province)} · ISTAT {E(m.IstatCode)}</small></td><td>{E(m.SizeClass)}</td>");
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
        if (repositoryUrl is not null)
        {
            b.Append($"<li><a href=\"{E(repositoryUrl)}\">The repository</a> — catalog, records, the full log of observations and the source code</li>");
        }

        b.Append("</ul></section>");
        b.Append("<footer><p>Italian Open Data is a civic, independent project. It is not affiliated with any public administration. Data is linked from its official sources; we only store descriptions, check results and file fingerprints.</p></footer>");

        b.Append("""
            </main>
            </div>
            <div id="tip" role="tooltip" hidden></div>
            <script>
            (()=>{const tip=document.getElementById('tip');
            const show=(el,x,y)=>{tip.textContent=el.dataset.tip;tip.hidden=false;place(x,y)};
            const place=(x,y)=>{const w=tip.offsetWidth,h=tip.offsetHeight;tip.style.left=Math.min(x+14,innerWidth-w-8)+'px';tip.style.top=Math.min(y+14,innerHeight-h-8)+'px'};
            document.addEventListener('pointerover',e=>{const el=e.target.closest('[data-tip]');if(el)show(el,e.clientX,e.clientY);else tip.hidden=true});
            document.addEventListener('pointermove',e=>{if(!tip.hidden)place(e.clientX,e.clientY)});
            document.addEventListener('focusin',e=>{const el=e.target.closest('[data-tip]');if(el){const r=el.getBoundingClientRect();show(el,r.left,r.bottom)}else tip.hidden=true});
            document.addEventListener('focusout',()=>{tip.hidden=true});})();
            </script>
            </body>
            </html>

            """);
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
