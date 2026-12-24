using System.Net;
using System.Text;
using ItalianOpenData.Loading;
using ItalianOpenData.Util;

namespace ItalianOpenData.Site;

/// <summary>
/// One summary page per region, and the page that leads to them: how many municipalities we can read, which data they
/// have and which are missing, province by province, and why not the rest. Facts only, in alphabetical order.
/// </summary>
public static class RegionSummary
{
    public const string Index = "regions.html";

    public static string File(string region) => $"regions/{Slugs.OfArea(region)}.html";

    public static IEnumerable<(string File, string Html)> All(SitePages.Inputs input)
    {
        yield return (Index, Page(input));
        foreach (var region in ByRegion(input))
        {
            yield return (File(region.Key), Page(input, region.Key));
        }
    }

    private static IEnumerable<IGrouping<string, Reading>> ByRegion(SitePages.Inputs input) =>
        input.Scores.Municipalities.Select(m => input.Readings[m.IstatCode]).GroupBy(r => r.Score.Region, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal);

    public static string Page(SitePages.Inputs input)
    {
        var b = new StringBuilder();
        SiteLayout.Open(b, L.T("Regions — Italian Open Data", "Regioni — Italian Open Data"), L.T("Region by region: how many municipalities we can read and which data they have.", "Regione per regione: quanti comuni riusciamo a leggere e quali dati hanno."), "", Index);
        b.Append($"<h1>{L.T("Regions", "Regioni")}</h1><p class=\"sub\">{L.T("How many municipalities we can read in each region. Open one to see its provinces, its data and what is missing.", "Quanti comuni riusciamo a leggere in ogni regione. Aprine una per vedere le sue province, i suoi dati e che cosa manca.")}</p>");
        b.Append("<section class=\"card\">");
        Legend(b);
        Places(b, L.T("Region", "Regione"), ByRegion(input).Select(g => (g.Key, File(g.Key), g.ToList())));
        b.Append("</section>");
        SiteLayout.Close(b);
        return b.ToString();
    }

    public static string Page(SitePages.Inputs input, string region)
    {
        var readings = input.Scores.Municipalities.Where(m => m.Region == region).Select(m => input.Readings[m.IstatCode]).ToList();
        var b = new StringBuilder();
        SiteLayout.Open(b, $"{region} — Italian Open Data", L.T($"The data of the municipalities of {region}: what there is, what is missing and why.", $"I dati dei comuni di questa regione ({region}): che cosa c'è, che cosa manca e perché."), "../", Index, File(region));
        b.Append($"<p class=\"crumbs\"><a href=\"../{Index}\">{L.T("Regions", "Regioni")}</a> › {E(region)}</p><h1>{E(region)}</h1>");
        b.Append($"<p class=\"note\"><a href=\"{MunicipalitiesPage.Link("../", ("region", region))}\">{L.T("All its municipalities", "Tutti i suoi comuni")}</a> · <a href=\"../{RegionPages.DiscoveriesFile(region)}\">{L.T("Discoveries", "Scoperte")}</a> · <a href=\"../{RegionPages.LinksFile(region)}\">{L.T("Broken links", "Link rotti")}</a></p>");

        Overview.Groups(b, readings, "../", region);

        b.Append($"<section class=\"card\"><h2>{L.T("Province by province", "Provincia per provincia")}</h2>");
        Legend(b);
        Places(b, L.T("Province", "Provincia"), readings.GroupBy(r => r.Score.Province, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => (g.Key, MunicipalitiesPage.Link("../", ("region", region), ("province", g.Key)), g.ToList())));
        b.Append("</section>");

        Overview.Datasets(b, input, readings, "../", region);
        Why(b, readings, region);
        SiteLayout.Close(b);
        return b.ToString();
    }

    /// <summary>One row per place, with its six groups as a bar: the numbers are in the columns and in the tooltip.</summary>
    private static void Places(StringBuilder b, string title, IEnumerable<(string Name, string Link, List<Reading> Readings)> places)
    {
        b.Append($"<div class=\"table-wrap\"><table class=\"places\"><thead><tr><th>{E(title)}</th><th>{L.T("Outcome of the reading", "Esito della lettura")}</th><th class=\"num\">{L.T("Municipalities", "Comuni")}</th><th class=\"num\">{L.T("Read", "Letti")}</th><th class=\"num\">{L.T("All 12 datasets", "Tutti i 12 dati")}</th></tr></thead><tbody>");
        foreach (var (name, link, readings) in places)
        {
            var read = readings.Count(r => Reading.IsRead(r.Group));
            b.Append($"<tr><td><a href=\"{E(link)}\">{E(name)}</a></td><td class=\"wide\">");
            Overview.Stack(b, readings, "stack thin");
            b.Append($"</td><td class=\"num\">{Num(readings.Count)}</td><td class=\"num nowrap\">{Num(read)} · {Overview.Share(read, readings.Count)}</td><td class=\"num\">{Num(readings.Count(r => r.IsComplete))}</td></tr>");
        }

        b.Append("</tbody></table></div>");
    }

    private static void Legend(StringBuilder b)
    {
        b.Append("<div class=\"legend\">");
        foreach (var group in Enum.GetValues<ReadingGroup>())
        {
            b.Append($"<span><i class=\"sw b-{Reading.Key(group)}\"></i>{E(Reading.Label(group))}</span>");
        }

        b.Append("</div>");
    }

    /// <summary>What stops us, the most common first; a municipality can have more than one reason.</summary>
    private static void Why(StringBuilder b, List<Reading> readings, string region)
    {
        var reasons = readings.SelectMany(r => r.Reasons).GroupBy(r => r.Key, StringComparer.Ordinal)
            .Select(g => (g.Key, g.First().Label, Count: g.Count(), Remedies: g.GroupBy(r => r.Remedy).OrderByDescending(x => x.Count()).Select(x => x.Key).ToList()))
            .OrderByDescending(r => r.Count).ThenBy(r => r.Label, StringComparer.Ordinal).ToList();
        b.Append($"<section class=\"card\"><h2>{L.T("Why not everything was read", "Perché non si è letto tutto")}</h2>");
        if (reasons.Count == 0)
        {
            b.Append($"<p class=\"empty\">{L.T("Everything was read.", "Si è letto tutto.")}</p></section>");
            return;
        }

        b.Append($"<p class=\"note\">{L.T("A municipality can have more than one reason.", "Un comune può avere più di un motivo.")}</p><table><thead><tr><th>{L.T("Reason", "Motivo")}</th><th>{L.T("Who must act", "Chi deve agire")}</th><th class=\"num\">{L.T("Municipalities", "Comuni")}</th></tr></thead><tbody>");
        foreach (var (key, label, count, remedies) in reasons)
        {
            b.Append($"<tr><td><a href=\"{E(MunicipalitiesPage.Link("../", ("region", region), ("why", key)))}\">{E(label)}</a></td><td><small>{E(string.Join(L.T("; or ", "; oppure "), remedies.Where(r => r != Remedy.None).Select(Reading.Who)))}</small></td><td class=\"num\">{Num(count)}</td></tr>");
        }

        b.Append("</tbody></table></section>");
    }

    private static string Num(int value) => L.N(value, "#,0");

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
