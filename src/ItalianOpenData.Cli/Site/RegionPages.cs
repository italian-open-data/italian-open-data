using System.Globalization;
using System.Net;
using System.Text;
using ItalianOpenData.Discovery;
using ItalianOpenData.Loading;
using ItalianOpenData.Scoring;

namespace ItalianOpenData.Site;

/// <summary>
/// The discoveries and the broken links, one page per region: all of Italy in one page weighed 72 and 23 MB. The first
/// page of each has the totals and leads to the regions; the details of a municipality are on its own page.
/// </summary>
public static class RegionPages
{
    public const string DiscoveriesIndex = "discoveries.html";
    public const string LinksIndex = "links.html";

    /// <summary>The files of a kind of page: its first page and one per region, from the root of the language.</summary>
    public static IEnumerable<(string File, string Html)> All(SitePages.Inputs input)
    {
        yield return (DiscoveriesIndex, Discoveries(input));
        yield return (LinksIndex, Links(input));
        foreach (var region in input.Scores.Municipalities.Select(m => m.Region).Distinct(StringComparer.Ordinal))
        {
            yield return (DiscoveriesFile(region), Discoveries(input, region));
            yield return (LinksFile(region), Links(input, region));
        }
    }

    public static string DiscoveriesFile(string region) => $"discoveries/{Slugs.OfArea(region)}.html";

    public static string LinksFile(string region) => $"links/{Slugs.OfArea(region)}.html";

    // ---- Discoveries ----

    public static string Discoveries(SitePages.Inputs input)
    {
        var b = new StringBuilder();
        SiteLayout.Open(b, L.T("Discoveries — Italian Open Data", "Scoperte — Italian Open Data"), L.T("What the platform adapters found by themselves in each municipality's Amministrazione trasparente, region by region.", "Cosa hanno trovato da soli gli adattatori nell'Amministrazione trasparente di ogni comune, regione per regione."), "", DiscoveriesIndex);
        b.Append($"<h1>{L.T("Discoveries", "Scoperte")}</h1>");
        if (input.Discoveries is not { } file || file.Municipalities.Count == 0)
        {
            b.Append($"<p class=\"empty\">{L.T("No discoveries yet: run", "Ancora nessuna scoperta: esegui")} <span class=\"mono\">iod discover</span>.</p>");
            SiteLayout.Close(b);
            return b.ToString();
        }

        b.Append(L.T(
            "<p class=\"sub\">What the platform adapters found, without any human help, in each municipality's <i>Amministrazione trasparente</i>. These are <b>proposals</b>: they become records marked “to review”, and a person checks them.</p>",
            "<p class=\"sub\">Cosa hanno trovato gli adattatori, senza alcun aiuto umano, nell'<i>Amministrazione trasparente</i> di ogni comune. Sono <b>proposte</b>: diventano schede segnate “da rivedere”, e una persona le controlla.</p>"));
        b.Append(CultureInfo.InvariantCulture, $"<p class=\"note\">{L.T("Updated", "Aggiornato il")} {file.UpdatedAt:yyyy-MM-dd HH:mm} UTC</p>");

        var byRegion = file.Municipalities.ToLookup(d => RegionOf(input, d.IstatCode), StringComparer.Ordinal);
        b.Append($"<section class=\"card\"><h2>{L.T("Choose a region", "Scegli una regione")}</h2><div class=\"table-wrap\"><table><thead><tr><th>{L.T("Region", "Regione")}</th><th class=\"num\">{L.T("Municipalities", "Comuni")}</th><th class=\"num\">{L.T("Section opened", "Sezione aperta")}</th><th class=\"num\">{L.T("Datasets found", "Dati trovati")}</th></tr></thead><tbody>");
        var totals = (All: 0, Opened: 0, Found: 0);
        foreach (var region in input.Scores.Municipalities.GroupBy(m => m.Region, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var opened = byRegion[region.Key].Count(d => d.Datasets.Count > 0);
            var found = byRegion[region.Key].Sum(d => d.Datasets.Count(x => x.Outcome == "found"));
            var all = region.Count();
            totals = (totals.All + all, totals.Opened + opened, totals.Found + found);
            b.Append($"<tr><td><a href=\"{DiscoveriesFile(region.Key)}\">{E(region.Key)}</a></td><td class=\"num\">{Num(all)}</td><td class=\"num\">{Num(opened)}</td><td class=\"num\">{Num(found)}</td></tr>");
        }

        b.Append($"</tbody><tfoot><tr><th>{L.T("Italy", "Italia")}</th><th class=\"num\">{Num(totals.All)}</th><th class=\"num\">{Num(totals.Opened)}</th><th class=\"num\">{Num(totals.Found)}</th></tr></tfoot></table></div></section>");
        SiteLayout.Close(b);
        return b.ToString();
    }

    public static string Discoveries(SitePages.Inputs input, string region)
    {
        var catalog = input.Repository?.Catalog;
        var b = new StringBuilder();
        SiteLayout.Open(b, $"{L.T("Discoveries", "Scoperte")}: {region} — Italian Open Data", L.T($"What the platform adapters found in the municipalities of {region}.", $"Cosa hanno trovato gli adattatori nei comuni di questa regione: {region}."), "../", DiscoveriesIndex);
        Heading(b, DiscoveriesIndex, L.T("Discoveries", "Scoperte"), region);
        var municipalities = (input.Discoveries?.Municipalities ?? []).Where(d => RegionOf(input, d.IstatCode) == region).OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (municipalities.Count == 0)
        {
            b.Append($"<section class=\"card\"><p class=\"empty\">{L.T("No municipality of this region has been read yet.", "Nessun comune di questa regione è stato ancora letto.")} <a href=\"../municipalities/index.html#region={Uri.EscapeDataString(region)}\">{L.T("Why", "Perché")}</a></p></section>");
            SiteLayout.Close(b);
            return b.ToString();
        }

        b.Append($"<section class=\"card\"><h2>{L.T("Latest period found", "Ultimo periodo trovato")}</h2>");
        b.Append(L.T(
            "<p class=\"note\">Each cell shows the latest period found; the name of a municipality leads to the details. ∅ the section is empty · ≠ it lists publications, none of this dataset · ? the page could not be read · – no section with that name · * one publication for the whole year where quarters are expected.</p>",
            "<p class=\"note\">Ogni cella mostra l'ultimo periodo trovato; il nome del comune porta ai dettagli. ∅ la sezione è vuota · ≠ elenca pubblicazioni, nessuna di questo dato · ? la pagina non si è potuta leggere · – nessuna sezione con quel nome · * una pubblicazione per l'intero anno dove si attendono i trimestri.</p>"));
        SiteLayout.Filter(b, "#discoveries tbody tr", L.T("Filter by municipality", "Filtra per comune"));
        var ids = municipalities.SelectMany(m => m.Datasets).Select(d => d.Dataset).Distinct().Order(StringComparer.Ordinal).ToList();
        b.Append($"<div class=\"table-wrap\"><table class=\"matrix\" id=\"discoveries\"><thead><tr><th>{L.T("Municipality", "Comune")}</th>");
        foreach (var id in ids)
        {
            b.Append($"<th data-tip=\"{E(SitePages.DatasetTitle(catalog, id))}\" tabindex=\"0\">{E(id)}</th>");
        }

        b.Append("</tr></thead><tbody>");
        foreach (var m in municipalities)
        {
            b.Append($"<tr><td><a href=\"../{SitePages.MunicipalityFile(m.IstatCode)}\">{E(m.Name)}</a></td>");
            if (m.Datasets.Count == 0)
            {
                b.Append($"<td colspan=\"{ids.Count}\" class=\"sub\" style=\"text-align:left\">{E(ReasonsPage.ReasonLabel(m.Attempt().Reason))}</td></tr>");
                continue;
            }

            var datasets = m.Datasets.ToLookup(d => d.Dataset, StringComparer.Ordinal);
            foreach (var id in ids)
            {
                b.Append(datasets[id].FirstOrDefault() is { } d ? Cell(d, SitePages.DatasetTitle(catalog, id)) : "<td>–</td>");
            }

            b.Append("</tr>");
        }

        b.Append("</tbody></table></div></section>");
        SiteLayout.Close(b);
        return b.ToString();
    }

    private static string Cell(DatasetDiscovery d, string title)
    {
        if (d.Outcome == "found")
        {
            if (d.Editions.FirstOrDefault() is not { } latest)
            {
                return $"<td data-tip=\"{E($"{title}: {L.T("found, but the titles do not say the period", "trovato, ma i titoli non dicono il periodo")}")}\">{L.T("(no period)", "(senza periodo)")}</td>";
            }

            var formats = latest.Withheld
                ? d.WithheldFormats.Where(f => f != "?")
                : latest.Items.SelectMany(i => i.Documents).Select(x => x.Format).OfType<string>().Distinct().Order(StringComparer.Ordinal);
            var joined = string.Join("+", formats);
            var period = latest.WholeYear ? $"{latest.Period}*" : latest.Period;
            return $"<td data-tip=\"{E(title)}\"><b>{E(period)}</b>{(joined.Length > 0 ? $"<br><small>{E(joined)}</small>" : "")}</td>";
        }

        var (symbol, meaning) = d.Outcome switch
        {
            "section_empty" => ("∅", L.T("the section exists but is empty", "la sezione esiste ma è vuota")),
            "nothing_recent" => ("∅", L.T("the section lists only old publications", "la sezione elenca solo pubblicazioni vecchie")),
            "no_matching_items" => ("≠", L.T("the section lists publications, none of this dataset", "la sezione elenca pubblicazioni, nessuna di questo dato")),
            "section_unreadable" => ("?", L.T("the section page could not be read", "la pagina della sezione non si è potuta leggere")),
            _ => ("–", L.T("no section with that name", "nessuna sezione con quel nome")),
        };
        return $"<td class=\"sub\" data-tip=\"{E($"{title}: {meaning}")}\">{symbol}</td>";
    }

    // ---- Broken links ----

    /// <summary>The links of one municipality that did not work: broken, closed to programs, still to check.</summary>
    private sealed record Problems(MunicipalityScore Municipality, List<(DatasetScore Dataset, LinkProblem Problem)> Broken, int Forbidden, int NotChecked);

    private static List<Problems> ProblemsOf(IEnumerable<MunicipalityScore> municipalities) =>
        municipalities.Select(m =>
        {
            var all = m.Datasets.SelectMany(d => d.LinkProblems.Select(p => (Dataset: d, Problem: p))).ToList();
            return new Problems(
                m,
                all.Where(x => x.Problem.Outcome is not ("blocked_by_robots" or "not_checked")).ToList(),
                all.Count(x => x.Problem.Outcome == "blocked_by_robots"),
                all.Count(x => x.Problem.Outcome == "not_checked"));
        }).OrderBy(p => p.Municipality.Name, StringComparer.OrdinalIgnoreCase).ToList();

    public static string Links(SitePages.Inputs input)
    {
        var b = new StringBuilder();
        SiteLayout.Open(b, L.T("Broken links — Italian Open Data", "Link rotti — Italian Open Data"), L.T("Links to municipal open data that did not work at the last check, region by region.", "Link ai dati aperti dei comuni che non funzionavano all'ultimo controllo, regione per regione."), "", LinksIndex);
        b.Append($"<h1>{L.T("Broken links", "Link rotti")}</h1>");
        b.Append($"<p class=\"sub\">{L.T("Links that did not work at the last check. A link that stops working is often a file moved by a new version of the website: the record needs the new address. Files forbidden by robots.txt may well open in a browser, but a program may not read them.", "Link che non funzionavano all'ultimo controllo. Un link che smette di funzionare è spesso un file spostato da una nuova versione del sito: la scheda ha bisogno del nuovo indirizzo. I file vietati dal robots.txt possono aprirsi dal browser, ma un programma non può leggerli.")}</p>");
        b.Append($"<section class=\"card\"><h2>{L.T("Choose a region", "Scegli una regione")}</h2><div class=\"table-wrap\"><table><thead><tr><th>{L.T("Region", "Regione")}</th><th class=\"num\">{L.T("Links", "Link")}</th><th class=\"num\">{L.T("Broken", "Rotti")}</th><th class=\"num\">{L.T("Forbidden by robots.txt", "Vietati dal robots.txt")}</th><th class=\"num\">{L.T("Still to check", "Da controllare")}</th></tr></thead><tbody>");
        var totals = (All: 0, Broken: 0, Forbidden: 0, NotChecked: 0);
        foreach (var region in input.Scores.Municipalities.GroupBy(m => m.Region, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var problems = ProblemsOf(region);
            var (all, broken, forbidden, notChecked) = (region.Sum(m => m.LinksTotal), problems.Sum(p => p.Broken.Count), problems.Sum(p => p.Forbidden), problems.Sum(p => p.NotChecked));
            totals = (totals.All + all, totals.Broken + broken, totals.Forbidden + forbidden, totals.NotChecked + notChecked);
            b.Append($"<tr><td><a href=\"{LinksFile(region.Key)}\">{E(region.Key)}</a></td><td class=\"num\">{Num(all)}</td><td class=\"num\">{Num(broken)}</td><td class=\"num\">{Num(forbidden)}</td><td class=\"num\">{Num(notChecked)}</td></tr>");
        }

        b.Append($"</tbody><tfoot><tr><th>{L.T("Italy", "Italia")}</th><th class=\"num\">{Num(totals.All)}</th><th class=\"num\">{Num(totals.Broken)}</th><th class=\"num\">{Num(totals.Forbidden)}</th><th class=\"num\">{Num(totals.NotChecked)}</th></tr></tfoot></table></div></section>");
        SiteLayout.Close(b);
        return b.ToString();
    }

    public static string Links(SitePages.Inputs input, string region)
    {
        var problems = ProblemsOf(input.Scores.Municipalities.Where(m => m.Region == region));
        var broken = problems.SelectMany(p => p.Broken.Select(x => (p.Municipality, x.Dataset, x.Problem))).ToList();
        var forbidden = problems.Where(p => p.Forbidden > 0).ToList();
        var b = new StringBuilder();
        SiteLayout.Open(b, $"{L.T("Broken links", "Link rotti")}: {region} — Italian Open Data", L.T($"Links to the data of the municipalities of {region} that did not work at the last check.", $"Link ai dati dei comuni di questa regione che non funzionavano all'ultimo controllo: {region}."), "../", LinksIndex);
        Heading(b, LinksIndex, L.T("Broken links", "Link rotti"), region);

        b.Append($"<section class=\"card\"><h2>{L.T("Broken", "Rotti")} · {Num(broken.Count)}</h2>");
        if (broken.Count == 0)
        {
            b.Append($"<p class=\"empty\">{L.T("None.", "Nessuno.")}</p>");
        }
        else
        {
            SiteLayout.Filter(b, "#links tbody tr", L.T("Filter by municipality, dataset or problem", "Filtra per comune, dato o problema"));
            b.Append($"<div class=\"table-wrap\"><table id=\"links\"><thead><tr><th>{L.T("Municipality", "Comune")}</th><th>{L.T("Dataset", "Dato")}</th><th>Link</th><th>{L.T("Problem", "Problema")}</th><th>{L.T("Since", "Dal")}</th></tr></thead><tbody>");
            foreach (var (m, d, p) in broken)
            {
                var state = input.State.Urls.GetValueOrDefault(p.Url);
                var what = state?.HttpStatus is { } status ? $"{status} · {L.Outcome(p.Outcome)}" : L.Outcome(p.Outcome);
                b.Append($"<tr><td><a href=\"../{SitePages.MunicipalityFile(m.IstatCode)}\">{E(m.Name)}</a></td><td data-tip=\"{E(SitePages.Title(d))}\" tabindex=\"0\">{E(d.Id)}</td>");
                b.Append($"<td><a class=\"mono\" href=\"{E(p.Url)}\">{E(SitePages.FileName(p.Url))}</a><br><small>{E(SitePages.Host(p.Url))}</small></td>");
                b.Append(CultureInfo.InvariantCulture, $"<td>{E(what)}{(p.Problem is null ? "" : $"<br><small>{E(p.Problem)}</small>")}</td><td class=\"nowrap\">{(p.FailingSince is { } since ? since.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "–")}</td></tr>");
            }

            b.Append("</tbody></table></div>");
        }

        b.Append($"</section><section class=\"card\"><h2>{L.T("Forbidden by robots.txt", "Vietati dal robots.txt")} · {Num(forbidden.Sum(p => p.Forbidden))}</h2>");
        if (forbidden.Count == 0)
        {
            b.Append($"<p class=\"empty\">{L.T("None.", "Nessuno.")}</p>");
        }
        else
        {
            b.Append($"<p class=\"note\">{L.T("One line in robots.txt closes all of them at once: the files are listed on the page of each municipality.", "Una riga nel robots.txt li chiude tutti insieme: i file sono elencati nella pagina di ogni comune.")}</p>");
            SiteLayout.Filter(b, "#forbidden tbody tr", L.T("Filter by municipality or province", "Filtra per comune o provincia"));
            b.Append($"<div class=\"table-wrap\"><table id=\"forbidden\"><thead><tr><th>{L.T("Municipality", "Comune")}</th><th>{L.T("Province", "Provincia")}</th><th class=\"num\">{L.T("Forbidden files", "File vietati")}</th></tr></thead><tbody>");
            foreach (var p in forbidden)
            {
                b.Append($"<tr><td><a href=\"../{SitePages.MunicipalityFile(p.Municipality.IstatCode)}\">{E(p.Municipality.Name)}</a></td><td>{E(p.Municipality.Province)}</td><td class=\"num\">{Num(p.Forbidden)} {L.T("of", "su")} {Num(p.Municipality.LinksTotal)}</td></tr>");
            }

            b.Append("</tbody></table></div>");
        }

        b.Append("</section>");
        SiteLayout.Close(b);
        return b.ToString();
    }

    private static void Heading(StringBuilder b, string index, string title, string region) =>
        b.Append($"<p class=\"crumbs\"><a href=\"../{index}\">{E(title)}</a> › {E(region)}</p><h1>{E(title)}: {E(region)}</h1>");

    private static string? RegionOf(SitePages.Inputs input, string istatCode) => input.Readings.GetValueOrDefault(istatCode)?.Score.Region;

    private static string Num(int value) => L.N(value, "#,0");

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
