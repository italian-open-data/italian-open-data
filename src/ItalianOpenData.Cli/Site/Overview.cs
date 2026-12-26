using System.Globalization;
using System.Net;
using System.Text;

namespace ItalianOpenData.Site;

/// <summary>
/// The top of the main page, to understand at a glance: how many municipalities we could read, which data they have,
/// and, when <see cref="ScoreDisplay"/> allows it, the highest and lowest municipalities and regions.
/// </summary>
public static class Overview
{
    /// <summary>How many municipalities and regions the podiums show.</summary>
    public const int Podium = 3;

    /// <summary>A region is compared only from this many municipalities in the rankings.</summary>
    public const int MinimumPerRegion = 20;

    public sealed record RegionAverage(string Region, double Average, int Municipalities);

    public static void Write(StringBuilder b, SitePages.Inputs input)
    {
        var readings = input.Scores.Municipalities.Select(m => input.Readings[m.IstatCode]).ToList();
        if (readings.Count == 0)
        {
            return;
        }

        Groups(b, readings, "", null);
        Datasets(b, input, readings, "", null);
        if (ScoreDisplay.Shown)
        {
            Podiums(b, input, readings);
        }
    }

    /// <summary>The six groups of Italy, or of a region.</summary>
    /// <param name="prefix">The way back to the root of the language: "" or "../".</param>
    internal static void Groups(StringBuilder b, List<Reading> readings, string prefix, string? region)
    {
        var groups = Enum.GetValues<ReadingGroup>().Select(g => (Group: g, Count: readings.Count(r => r.Group == g))).ToList();
        b.Append($"<section class=\"card\"><p class=\"hero\"><b>{Num(readings.Count)}</b> {(region is null ? L.T("Italian municipalities: how many can we read?", "comuni italiani: quanti ne riusciamo a leggere?") : L.T("municipalities: how many can we read?", "comuni: quanti ne riusciamo a leggere?"))}</p>");
        Stack(b, readings, "stack tall");
        b.Append("<table class=\"groups\"><tbody>");
        foreach (var (group, count) in groups)
        {
            b.Append($"<tr><td><i class=\"sw b-{Reading.Key(group)}\"></i></td><td><a href=\"{E(MunicipalitiesPage.Link(prefix, ("region", region), ("group", Reading.Key(group))))}\">{E(Reading.Label(group))}</a><small>{E(Reading.Explain(group))}</small></td>");
            b.Append($"<td class=\"num\"><b>{Num(count)}</b></td><td class=\"num\">{Share(count, readings.Count)}</td></tr>");
        }

        b.Append("</tbody></table>");
        var complete = readings.Count(r => r.IsComplete);
        b.Append(L.T(
            $"<p>All the mandatory datasets found in <b>{Num(complete)}</b> {(complete == 1 ? "municipality" : "municipalities")}.</p>",
            $"<p>Tutti i dati obbligatori trovati in <b>{Num(complete)}</b> {(complete == 1 ? "comune" : "comuni")}.</p>"));
        if (readings.Count(r => Reading.IsRead(r.Group) && r.Waiting > 0) is > 0 and var waiting)
        {
            b.Append($"<p class=\"note\">{L.T($"In {Num(waiting)} municipalities already read, the datasets we added to the catalog later are still to look for: it happens at their next reading.", $"In {Num(waiting)} comuni già letti restano da cercare i dati che abbiamo aggiunto dopo al catalogo: succede alla loro prossima lettura.")}</p>");
        }
        if (region is null)
        {
            b.Append($"<p class=\"note\"><a href=\"municipalities/index.html\">{L.T("All the municipalities, with the data of each and the reasons", "Tutti i comuni, con i dati di ognuno e i motivi")}</a> · <a href=\"{RegionSummary.Index}\">{L.T("Region by region", "Regione per regione")}</a></p>");
        }

        b.Append("</section>");
    }

    /// <summary>The six groups as a bar.</summary>
    internal static void Stack(StringBuilder b, List<Reading> readings, string css)
    {
        var groups = Enum.GetValues<ReadingGroup>().Select(g => (Group: g, Count: readings.Count(r => r.Group == g))).Where(g => g.Count > 0).ToList();
        b.Append($"<div class=\"{css}\" role=\"img\" aria-label=\"").Append(E(string.Join(", ", groups.Select(g => $"{Reading.Label(g.Group)} {Num(g.Count)}")))).Append("\">");
        foreach (var (group, count) in groups)
        {
            b.Append(CultureInfo.InvariantCulture, $"<span class=\"b-{Reading.Key(group)}\" style=\"flex-grow:{count}\" data-tip=\"{E($"{Reading.Label(group)}: {Num(count)} ({Share(count, readings.Count)})")}\"></span>");
        }

        b.Append("</div>");
    }

    /// <summary>In how many municipalities each dataset can be opened, theme by theme.</summary>
    internal static void Datasets(StringBuilder b, SitePages.Inputs input, List<Reading> readings, string prefix, string? region)
    {
        var datasets = readings[0].Score.Datasets;
        b.Append($"<section class=\"card\"><h2>{L.T("Which data can be opened", "Quali dati si possono aprire")}</h2>");
        b.Append($"<p class=\"note\">{L.T($"In how many municipalities at least one file of the dataset opens{(region is null ? "" : ", and in how many its section is empty")}. ", $"In quanti comuni si apre almeno un file di quel dato{(region is null ? "" : ", e in quanti la sua sezione è vuota")}. ")}{BusTimetables.WhereServicesComeFrom(input)}{(input.Portals is { Links.Count: > 0 } portals ? " " + Portals.Note(portals) : "")}</p>");
        b.Append("<div class=\"boxes\">");
        foreach (var theme in Themes.Of(input.Repository?.Catalog, datasets))
        {
            Themes.Heading(b, theme, "full", null);
            foreach (var place in theme.Places)
            {
                var d = datasets[place];
                var count = readings.Count(r => r.States[place] == DatasetState.Available);
                var portal = input.Portals?.Links.GetValueOrDefault(d.Id);
                var also = portal is null ? "" : $"<span class=\"e\">{E(L.T($"also on {portal.Portal.Name}", $"anche su {portal.Portal.Name}"))}</span>";
                var missing = region is null ? 0 : readings.Count(r => r.States[place] == DatasetState.Missing);
                if (portal is not null && readings.All(r => Portals.IsOnly(d, r.States[place])))
                {
                    b.Append($"<li><span class=\"name\">{E(DatasetNames.Short(d))}</span><span class=\"e\">{E(L.T($"on {portal.Portal.Name}", $"su {portal.Portal.Name}"))}</span></li>"); // we do not look for it: a list of who has it would be empty
                    continue;
                }

                b.Append($"<li><a href=\"{E(MunicipalitiesPage.Link(prefix, ("region", region), ("has", d.Id)))}\" data-tip=\"{E(SitePages.Title(d))}\">{E(DatasetNames.Short(d))}</a>");
                if (readings.All(r => r.States[place] is DatasetState.NotSearched or DatasetState.Unreadable))
                {
                    b.Append($"<span>{L.T("still to look for", "ancora da cercare")}</span></li>"); // new in the catalog: a zero would accuse
                    continue;
                }

                b.Append($"<span>{Num(count)} {(count == 1 ? L.T("municipality", "comune") : L.T("municipalities", "comuni"))}{(missing == 0 ? "" : L.T($", missing in {Num(missing)}", $", manca in {Num(missing)}"))}{also}</span></li>");
            }

            b.Append("</ul></div>");
        }

        b.Append("</div></section>");
    }

    private static void Podiums(StringBuilder b, SitePages.Inputs input, List<Reading> readings)
    {
        var ranked = Ranked(readings);
        b.Append($"<section class=\"card\"><h2>{L.T("Highest and lowest scores", "I punteggi più alti e più bassi")}</h2>");
        b.Append(L.T(
            $"<p class=\"note\">From 0 to 100, over the mandatory datasets. Only {Num(ranked.Count)} municipalities count, those with a sure answer for every dataset, every file checked and at least half of them open. <a href=\"rankings.html\">Rankings by size</a>.</p>",
            $"<p class=\"note\">Da 0 a 100, sui dati obbligatori. Contano solo {Num(ranked.Count)} comuni, quelli con una risposta certa per ogni dato, tutti i file controllati e almeno metà apribili. <a href=\"rankings.html\">Classifiche per dimensione</a>.</p>"));
        b.Append("<div class=\"podiums\">");

        List(b, L.T("Highest municipalities", "Comuni più alti"), ranked.Take(Podium).Select(Municipality));
        if (Lowest(ranked, input.LowestChecked) is { } lowest)
        {
            List(b, L.T("Lowest municipalities", "Comuni più bassi"), lowest.Select(Municipality));
        }
        else
        {
            b.Append($"<div><h3>{L.T("Lowest municipalities", "Comuni più bassi")}</h3><p class=\"empty\">{L.T("Being verified: we name them only after a person has checked that the low score is not a mistake of our reader.", "In verifica: li nominiamo solo dopo che una persona ha controllato che il punteggio basso non sia un errore del nostro lettore.")}</p></div>");
        }

        var regions = Regions(ranked);
        if (regions.Count >= Podium * 2)
        {
            List(b, L.T("Highest regions", "Regioni più alte"), regions.Take(Podium).Select(Region));
            List(b, L.T("Lowest regions", "Regioni più basse"), regions.AsEnumerable().Reverse().Take(Podium).Select(Region));
        }

        b.Append("</div>");
        b.Append(L.T(
            $"<p class=\"note\">Regions: average of their municipalities in the rankings, only with at least {MinimumPerRegion} of them ({regions.Count} regions today). The number says how many: it is not a judgement on the whole region.</p></section>",
            $"<p class=\"note\">Regioni: media dei loro comuni in classifica, solo se sono almeno {MinimumPerRegion} (oggi {regions.Count} regioni). Il numero accanto dice quanti sono: non è un giudizio su tutta la regione.</p></section>"));

        static (string, string, double) Municipality(Reading r) => (
            $"<a href=\"{SitePages.MunicipalityFile(r.Score.IstatCode)}\">{E(r.Score.Name)}</a>",
            $"{r.Score.Province} · {L.T($"{L.Size(r.Score.SizeClass)} municipality", $"comune {L.Size(r.Score.SizeClass)}")}",
            r.CategoryScore!.Value);
        static (string, string, double) Region(RegionAverage r) => (E(r.Region), $"{Num(r.Municipalities)} {L.T("municipalities", "comuni")}", r.Average);
    }

    /// <summary>The municipalities in the rankings, the highest first; ties by name.</summary>
    public static List<Reading> Ranked(IEnumerable<Reading> readings) =>
        readings.Where(r => r.InRankings).OrderByDescending(r => r.CategoryScore).ThenBy(r => r.Score.Name, StringComparer.Ordinal).ThenBy(r => r.Score.IstatCode, StringComparer.Ordinal).ToList();

    /// <summary>
    /// The lowest municipalities, the lowest first; null until a person has checked each of them
    /// (catalog/lowest-checked.txt), or when they would overlap the highest.
    /// </summary>
    public static List<Reading>? Lowest(List<Reading> ranked, IReadOnlySet<string>? confirmed)
    {
        var lowest = ranked.AsEnumerable().Reverse().Take(Podium).ToList();
        return ranked.Count >= Podium * 2 && confirmed is not null && lowest.All(r => confirmed.Contains(r.Score.IstatCode)) ? lowest : null;
    }

    /// <summary>The regions with enough municipalities in the rankings, the highest average first.</summary>
    public static List<RegionAverage> Regions(IEnumerable<Reading> ranked) =>
        ranked.GroupBy(r => r.Score.Region, StringComparer.Ordinal)
            .Where(g => g.Count() >= MinimumPerRegion)
            .Select(g => new RegionAverage(g.Key, g.Average(r => r.CategoryScore!.Value), g.Count()))
            .OrderByDescending(r => r.Average).ThenBy(r => r.Region, StringComparer.Ordinal)
            .ToList();

    /// <summary>The ISTAT codes at the start of the lines of catalog/lowest-checked.txt; "#" starts a comment.</summary>
    public static IReadOnlySet<string> ReadChecked(string root)
    {
        var path = Path.Combine(root, "catalog", "lowest-checked.txt");
        return File.Exists(path)
            ? File.ReadLines(path).Select(l => l.Split('#')[0].Trim()).Where(l => l.Length > 0).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
    }

    private static void List(StringBuilder b, string title, IEnumerable<(string Name, string Detail, double Score)> rows)
    {
        b.Append($"<div><h3>{E(title)}</h3><ol>");
        foreach (var (name, detail, score) in rows)
        {
            b.Append($"<li><span>{name}<small>{E(detail)}</small></span><b>{L.N(score, "0.0")}</b></li>");
        }

        b.Append("</ol></div>");
    }

    private static string Num(int value) => L.N(value, "#,0");

    /// <summary>A share without decimals, except below 1%: a few are not none.</summary>
    internal static string Share(int count, int total) => L.N(100.0 * count / total, count > 0 && 100.0 * count / total < 1 ? "0.0" : "0") + "%";

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
