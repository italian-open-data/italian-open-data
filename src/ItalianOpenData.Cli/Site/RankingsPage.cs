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

    private static readonly (string Key, string Label, string Range)[] SizeClasses =
    [
        ("small", "Small municipalities", "under 10,000 inhabitants"),
        ("medium", "Medium municipalities", "10,000 to 100,000 inhabitants"),
        ("large", "Large municipalities", "over 100,000 inhabitants"),
    ];

    /// <summary>Format classes from the most to the least reusable, with the ordinal ramp step that draws them.</summary>
    private static readonly (string Key, string Label, string Css)[] Formats =
    [
        ("machine_readable", "Machine-readable", "f1"),
        ("spreadsheet", "Spreadsheet", "f2"),
        ("document", "Document (PDF, Word, page)", "f3"),
        ("image", "Scan or image", "f4"),
        ("none", "No working file", "f0"),
    ];

    private static readonly (string Label, Func<DatasetScore, ScoreComponent?> Get)[] Components =
    [
        ("Availability", d => d.Availability),
        ("Format", d => d.Format),
        ("Timeliness", d => d.Timeliness),
        ("Historical completeness", d => d.Completeness),
        ("License and documentation", d => d.License),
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
        var b = new StringBuilder();
        SiteLayout.Open(b, "Rankings — Italian Open Data", "Which municipalities publish their mandatory transparency data best, compared with municipalities of the same size.", "", "rankings.html");
        b.Append("<h1>Rankings</h1>");
        b.Append("<p class=\"sub\">Who publishes the data every municipality must publish, and how well. Compared fairly: same datasets, same size, full research only.</p>");
        b.Append(CultureInfo.InvariantCulture, $"<p class=\"note\">Scoring method v{E(input.Scores.MethodVersion)} · reference date {input.Scores.ReferenceDate:yyyy-MM-dd} · how the score is computed: <a href=\"{E(Doc(input, "docs/METHODOLOGY.md"))}\">methodology</a></p>");

        // Headline numbers
        b.Append("<div class=\"kpis\">");
        Kpi(b, "Comparable", $"{comparable.Count} of {entries.Count}", "municipalities whose category A is fully researched");
        foreach (var (key, label, _) in SizeClasses)
        {
            var best = comparable.Where(e => e.Score.SizeClass == key).OrderByDescending(e => e.Value).ThenBy(e => e.Score.Name, StringComparer.Ordinal).FirstOrDefault();
            if (best is not null)
            {
                Kpi(b, $"Best {label.Split(' ')[0].ToLowerInvariant()}", Num(best.Value), best.Score.Name);
            }
        }

        b.Append("</div>");

        // How to read
        b.Append("<section class=\"card\"><h2>How this ranking works</h2><ul>");
        b.Append("<li><b>Only category A</b>: the 12 datasets every municipality must publish in “Amministrazione Trasparente” (budgets, payments, staff, public works…). Datasets that depend on local services, or that other bodies publish, are left out: they would not compare like with like.</li>");
        b.Append("<li><b>Only full research</b>: a municipality enters the ranking once all its category A datasets have been researched (found or confirmed missing). A partial score could be too kind or too harsh.</li>");
        b.Append("<li><b>Only the same size</b>: a town of 2,000 people is not ranked against a city of 150,000.</li>");
        b.Append("<li><b>The score</b> (0–100) is the average of the dataset scores, weighted by priority (high 3, medium 2, low 1). Each dataset scores on availability (30), format (25), timeliness (25), historical completeness (10) and license and documentation (10). A missing dataset scores 0.</li>");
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

            b.Append(CultureInfo.InvariantCulture, $"<section class=\"card\"><h2>{E(label)}</h2><p class=\"note\">{E(range)} · {rows.Count} comparable");
            if (waiting > 0)
            {
                b.Append(CultureInfo.InvariantCulture, $", {waiting} not yet comparable");
            }

            b.Append("</p>");
            if (rows.Count == 0)
            {
                b.Append("<p class=\"empty\">No municipality of this size is fully researched yet.</p></section>");
                continue;
            }

            var ranked = rows.Count >= MinimumToRank;
            if (!ranked)
            {
                b.Append(CultureInfo.InvariantCulture, $"<p class=\"note\">Fewer than {MinimumToRank} comparable municipalities: shown without a rank until there are more.</p>");
            }

            Ranking(b, rows, ranked);
            b.Append("</section>");
        }

        // Where points are lost
        b.Append("<section class=\"card\"><h2>Where the points are lost</h2>");
        b.Append("<p class=\"note\">Share of the available points obtained in each part of the score, over the published category A datasets of the comparable municipalities.</p>");
        ComponentBars(b, comparable);
        b.Append("</section>");

        // Formats
        var published = entries.SelectMany(e => e.Score.Datasets.Where(d => d.Category == Category && d.Status == "published")).ToList();
        b.Append("<section class=\"card\"><h2>In what format?</h2>");
        b.Append(CultureInfo.InvariantCulture, $"<p class=\"note\">Best format actually found in the latest edition of each published category A dataset, across all {entries.Count} municipalities ({published.Count} datasets).</p>");
        FormatMix(b, published);
        Champions(b, entries);
        b.Append("</section>");

        // Not yet comparable
        var others = entries.Where(e => !e.Comparable).OrderByDescending(e => e.Researched).ThenBy(e => e.Score.Name, StringComparer.Ordinal).ToList();
        if (others.Count > 0)
        {
            b.Append("<section class=\"card\"><h2>Not yet comparable</h2>");
            b.Append("<p class=\"note\">The partial score counts only the datasets researched so far: it is shown for information, not for ranking.</p>");
            b.Append("<div class=\"table-wrap\"><table><thead><tr><th>Municipality</th><th>Size</th><th class=\"num\">Researched</th><th class=\"num\">Partial score</th><th>Why</th></tr></thead><tbody>");
            foreach (var e in others)
            {
                b.Append(CultureInfo.InvariantCulture, $"<tr><td><a href=\"{SitePages.MunicipalityFile(e.Score.IstatCode)}\">{E(e.Score.Name)}</a></td><td>{E(e.Score.SizeClass)}</td>");
                b.Append(CultureInfo.InvariantCulture, $"<td class=\"num nowrap\">{e.Researched} / {e.Total}</td><td class=\"num sub\">{Num(e.Value)}</td><td>{E(Why(input, e))}</td></tr>");
            }

            b.Append("</tbody></table></div></section>");
        }

        b.Append("<section class=\"card\"><h2>Download</h2><p>The numbers on this page come from <a href=\"data/scores.json\">scores.json</a>, which holds every score dataset by dataset, with the actions that would raise it.</p></section>");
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
        var still = $"{left} of {e.Total} datasets still to research";
        if (survey?.Result == "robots_blocked")
        {
            return $"{still}: its website forbids automated reading (robots.txt)";
        }

        if (survey?.Result == "website_unreachable")
        {
            return $"{still}: its website does not answer automated requests";
        }

        if (platform is not null && platform.Adapter != AdapterStatus.Available)
        {
            return $"{still}: no automatic reader yet for its platform ({platform.Name})";
        }

        return $"{still} by hand";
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

            var tip = $"{e.Score.Name}: {Num(e.Value)} / 100 · {e.Published} of {e.Total} published, {e.Missing} missing · " + string.Join(" · ", ComponentShares(e).Select(c => $"{c.Label} {Pct(c.Share)}"));
            var population = e.Population is { } p ? $"{p.ToString("#,0", CultureInfo.InvariantCulture)} inhabitants" : "";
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
            b.Append("<p class=\"empty\">No comparable municipality yet.</p>");
            return;
        }

        b.Append("<div class=\"bars\">");
        foreach (var (label, share) in Shares(comparable))
        {
            b.Append(CultureInfo.InvariantCulture, $"<div class=\"row\" tabindex=\"0\" data-tip=\"{E($"{label}: {Pct(share)} of the available points")}\"><span class=\"name\">{E(label)}</span>");
            b.Append(CultureInfo.InvariantCulture, $"<span><span class=\"bar\" style=\"display:block;width:{Width(share ?? 0)}%\"></span></span><span class=\"fig\">{Pct(share)}</span></div>");
        }

        b.Append("</div>");
    }

    private static void FormatMix(StringBuilder b, List<DatasetScore> published)
    {
        if (published.Count == 0)
        {
            b.Append("<p class=\"empty\">No published dataset yet.</p>");
            return;
        }

        var counts = Formats.Select(f => (f.Key, f.Label, f.Css, Count: published.Count(d => (d.FormatClass ?? "none") == f.Key))).Where(f => f.Count > 0).ToList();
        b.Append("<div class=\"stack\" role=\"img\" aria-label=\"").Append(E(string.Join(", ", counts.Select(c => $"{c.Label} {c.Count}")))).Append("\">");
        foreach (var c in counts)
        {
            var share = 100.0 * c.Count / published.Count;
            b.Append(CultureInfo.InvariantCulture, $"<span class=\"{c.Css}\" style=\"flex-grow:{c.Count}\" tabindex=\"0\" data-tip=\"{E($"{c.Label}: {c.Count} of {published.Count} ({Pct(share)})")}\"></span>");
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
        b.Append("<h2 style=\"margin-top:20px\">Good examples</h2>");
        if (rows.Count == 0)
        {
            b.Append("<p class=\"empty\">No municipality publishes category A data in a reusable format yet.</p>");
            return;
        }

        b.Append("<p class=\"note\">Municipalities that publish at least one category A dataset as data (CSV, JSON, XML…) or as a spreadsheet, so it can be reused without copying numbers out of a PDF.</p>");
        b.Append("<div class=\"table-wrap\"><table><thead><tr><th>Municipality</th><th>Size</th><th class=\"num\">Machine-readable</th><th class=\"num\">Spreadsheet</th></tr></thead><tbody>");
        foreach (var (score, machine, sheet) in rows)
        {
            b.Append(CultureInfo.InvariantCulture, $"<tr><td><a href=\"{SitePages.MunicipalityFile(score.IstatCode)}\">{E(score.Name)}</a></td><td>{E(score.SizeClass)}</td><td class=\"num\">{machine}</td><td class=\"num\">{sheet}</td></tr>");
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

    private static string Num(double? value) => value is null ? "–" : value.Value.ToString("0.0", CultureInfo.InvariantCulture);

    private static string Pct(double? value) => value is null ? "–" : value.Value.ToString("0", CultureInfo.InvariantCulture) + "%";

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
