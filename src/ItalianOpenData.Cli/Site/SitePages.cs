using System.Globalization;
using System.Net;
using System.Text;
using ItalianOpenData.Checks;
using ItalianOpenData.Discovery;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.Scoring;
using ItalianOpenData.Survey;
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
        string? RepositoryUrl);

    public static string MunicipalityFile(string istatCode) => $"municipalities/{istatCode}.html";

    // ---- Municipalities ----

    public static string MunicipalityList(Inputs input)
    {
        var b = new StringBuilder();
        SiteLayout.Open(b, "Municipalities — Italian Open Data", "Every municipality in the archive, with its scores and what has been researched.", "../", "municipalities/index.html");
        b.Append("<h1>Municipalities</h1>");
        b.Append(CultureInfo.InvariantCulture, $"<p class=\"sub\">{input.Scores.Municipalities.Count} municipalities in the archive. Open one to see every dataset, its files and the result of the last check.</p>");
        b.Append("<section class=\"card\">");
        SiteLayout.Filter(b, "#municipalities tbody tr", "Filter by name, province or ISTAT code");
        b.Append("<div class=\"table-wrap\"><table id=\"municipalities\"><thead><tr><th>Municipality</th><th>Size</th><th class=\"num\">Publication</th><th class=\"num\">Coverage</th><th class=\"num\">Census</th><th>Datasets</th><th class=\"num\">Links</th></tr></thead><tbody>");
        foreach (var m in input.Scores.Municipalities.OrderBy(m => m.Name, StringComparer.Ordinal))
        {
            var machine = MachineProposals(input.Repository, m.IstatCode);
            b.Append(CultureInfo.InvariantCulture, $"<tr><td><a href=\"{m.IstatCode}.html\">{E(m.Name)}</a><br><small>{E(m.Province)} · ISTAT {E(m.IstatCode)}</small></td><td>{E(m.SizeClass)}</td>");
            b.Append(CultureInfo.InvariantCulture, $"<td class=\"num\">{Index(m.PublicationIndex)}</td><td class=\"num\">{Pct(m.CoverageIndex)}</td><td class=\"num\">{Pct(m.CensusProgress)}</td><td>");
            StatusCounts(b, m);
            if (machine > 0)
            {
                b.Append(CultureInfo.InvariantCulture, $" <span class=\"badge st-machine\" data-tip=\"{machine} records were proposed by the adapters and not reviewed by a person yet\">{machine} to review</span>");
            }

            b.Append(CultureInfo.InvariantCulture, $"</td><td class=\"num nowrap\">{m.LinksWorking} / {m.LinksTotal}</td></tr>");
        }

        b.Append("</tbody></table></div>");
        b.Append("<p class=\"note\"><b>Publication</b>: publication index (0–100). <b>Coverage</b>: share of researched datasets a citizen can find somewhere. <b>Census</b>: share of the catalog researched so far. Municipalities of different size are not directly comparable.</p></section>");
        SiteLayout.Close(b);
        return b.ToString();
    }

    public static string Municipality(Inputs input, MunicipalityScore m)
    {
        var entry = input.Repository?.Municipalities.FirstOrDefault(x => x.Info.IstatCode == m.IstatCode);
        var info = entry?.Info;
        var survey = input.Survey?.Municipalities.FirstOrDefault(x => x.IstatCode == m.IstatCode);
        var b = new StringBuilder();
        SiteLayout.Open(b, $"{m.Name} — Italian Open Data", $"Open data published by the municipality of {m.Name}: what exists, where it is, in what state.", "../", null);
        b.Append("<p class=\"crumbs\"><a href=\"index.html\">Municipalities</a> › ").Append(E(m.Region)).Append(" › ").Append(E(m.Province)).Append("</p>");
        b.Append("<h1>").Append(E(m.Name)).Append("</h1>");
        var population = info?.Population is { } p ? $" · {p.Value.ToString("#,0", CultureInfo.InvariantCulture)} residents ({p.Year})" : "";
        b.Append(CultureInfo.InvariantCulture, $"<p class=\"sub\">ISTAT {E(m.IstatCode)} · {E(m.SizeClass)} municipality{E(population)}</p>");

        var links = new List<string>();
        if (info?.Website is { } website)
        {
            links.Add($"<a href=\"{E(website)}\">Website</a>");
        }

        if (info?.TransparencySection is { } transparency)
        {
            links.Add($"<a href=\"{E(transparency)}\">Amministrazione trasparente</a>");
        }

        if (info?.OpenDataPortal is { } portal)
        {
            links.Add($"<a href=\"{E(portal)}\">Open data portal</a>");
        }

        if (input.RepositoryUrl is not null && entry is not null)
        {
            links.Add($"<a href=\"{E(input.RepositoryUrl)}/tree/main/{E(entry.RelativeDirectory)}\">Records on GitHub</a>");
        }

        if (survey?.TransparencyPlatform is { } platform)
        {
            links.Add($"platform: {E(PlatformName(input.Platforms, PlatformKind.Transparency, platform))}");
        }

        if (links.Count > 0)
        {
            b.Append("<p class=\"note\">").Append(string.Join(" · ", links)).Append("</p>");
        }

        b.Append("<div class=\"kpis\">");
        Kpi(b, "Publication index", Index(m.PublicationIndex), "0–100, datasets the municipality is responsible for");
        Kpi(b, "Coverage index", Pct(m.CoverageIndex), "researched datasets findable somewhere");
        Kpi(b, "Census", Pct(m.CensusProgress), $"{m.DatasetsTotal - m.ToVerify} of {m.DatasetsTotal} datasets researched");
        Kpi(b, "Working links", $"{m.LinksWorking} / {m.LinksTotal}", "at the last check");
        b.Append("</div>");

        var machine = MachineProposals(input.Repository, m.IstatCode);
        if (machine > 0)
        {
            b.Append(CultureInfo.InvariantCulture, $"<section class=\"card\"><p><span class=\"badge st-machine\">to review</span> {machine} records of this municipality were found automatically by the platform adapters and have not been reviewed by a person yet. ");
            b.Append("They are marked below; reviewing one means opening its links, checking the periods and putting your name in <span class=\"mono\">verified_by</span>.</p></section>");
        }

        // What to fix, as in the municipality's README
        var todo = m.Datasets
            .Where(d => d.CountsForPublicationIndex && d.Score is not null && d.Actions.Count > 0)
            .OrderBy(d => PriorityRank(d.Priority)).ThenBy(d => d.Score).ThenBy(d => d.Id, StringComparer.Ordinal)
            .ToList();
        if (todo.Count > 0)
        {
            b.Append("<section class=\"card\"><h2>What is missing and how to fix it</h2>");
            foreach (var d in todo)
            {
                b.Append(CultureInfo.InvariantCulture, $"<p><b>{E(d.Id)} · {E(d.Title)}</b> <small class=\"sub\">score {Index(d.Score)}, {E(d.Priority)} priority</small></p><ul>");
                foreach (var action in d.Actions)
                {
                    b.Append("<li>").Append(E(action)).Append("</li>");
                }

                b.Append("</ul>");
            }

            b.Append("</section>");
        }

        // Every dataset, with its editions and links
        b.Append("<section class=\"card\"><h2>Datasets</h2><p class=\"note\">Open a dataset to see its editions, the files and the result of the last check of each link.</p>");
        foreach (var d in m.Datasets)
        {
            var record = entry?.Datasets.GetValueOrDefault(d.Id);
            var byMachine = record?.Curation?.VerifiedBy == DiscoveryApplier.MachineCurator;
            b.Append(CultureInfo.InvariantCulture, $"<details><summary><b>{E(d.Id)}</b> {E(d.Title)}{StatusBadge(d.Status)}");
            if (byMachine)
            {
                b.Append("<span class=\"badge st-machine\">to review</span>");
            }

            if (d.Score is not null)
            {
                b.Append(CultureInfo.InvariantCulture, $" <small class=\"sub\">score {Index(d.Score)}</small>");
            }

            b.Append("</summary><div class=\"body\">");
            if (d.TitleIt is not null)
            {
                b.Append("<p class=\"note\">").Append(E(d.TitleIt)).Append(" · ").Append(E(d.Frequency)).Append(" · ").Append(E(d.Priority)).Append(" priority · holder: ").Append(E(d.Holder)).Append("</p>");
            }

            var facts = new List<string>();
            if (d.LatestAvailablePeriod is not null)
            {
                facts.Add($"latest edition available: <b>{E(d.LatestAvailablePeriod)}</b>");
            }

            if (d.ExpectedLatestPeriod is not null)
            {
                facts.Add($"expected: {E(d.ExpectedLatestPeriod)}");
            }

            if (d.BestFormat is not null)
            {
                facts.Add($"best format found: {E(d.BestFormat)}");
            }

            if (facts.Count > 0)
            {
                b.Append("<p>").Append(string.Join(" · ", facts)).Append("</p>");
            }

            if (record is null)
            {
                b.Append("<p class=\"empty\">No record yet.</p>");
            }
            else
            {
                Record(b, record, input.State);
            }

            b.Append("</div></details>");
        }

        b.Append("</section>");
        SiteLayout.Close(b);
        return b.ToString();
    }

    private static void Record(StringBuilder b, DatasetRecord record, StateFile state)
    {
        if (record.LandingPage is not null)
        {
            b.Append(CultureInfo.InvariantCulture, $"<p>Page: <a href=\"{E(record.LandingPage)}\">{E(Short(record.LandingPage))}</a>{LinkCheck(state, record.LandingPage, quietWhenUnchecked: true)}</p>");
        }

        if (record.License is not null)
        {
            b.Append("<p>License: ").Append(E(record.License)).Append("</p>");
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
            b.Append(CultureInfo.InvariantCulture, $"<p>Also published by {E(other.Publisher)}: <a href=\"{E(other.Url)}\">{E(Short(other.Url))}</a>{LinkCheck(state, other.Url)}</p>");
        }

        if (record.Curation is { } curation)
        {
            var who = curation.VerifiedBy == DiscoveryApplier.MachineCurator ? "proposed automatically by iod discover" : curation.VerifiedBy is null ? "not verified" : $"verified by {curation.VerifiedBy}";
            var when = curation.VerifiedOn is { } on ? $" on {on:yyyy-MM-dd}" : "";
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
            return quietWhenUnchecked ? "" : " <small class=\"sub\">not checked yet</small>";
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

            var tip = $"Working at the last check ({s.LastCheckedAt:yyyy-MM-dd})";
            return $" <small class=\"ok\" data-tip=\"{E(tip)}\">✓ {E(string.Join(", ", parts))}</small>";
        }

        var problem = s.HttpStatus is { } status ? status.ToString(CultureInfo.InvariantCulture) : OutcomeLabel(s.Outcome);
        var since = s.FailingSince is { } f ? $" since {f:yyyy-MM-dd}" : "";
        return $" <small class=\"bad\" data-tip=\"{E(s.Problem ?? OutcomeLabel(s.Outcome))}\">✗ {E(problem + since)}</small>";
    }

    // ---- Platform survey ----

    public static string Survey(Inputs input)
    {
        var b = new StringBuilder();
        SiteLayout.Open(b, "Platform survey — Italian Open Data", "Which software each municipality uses for its website and its Amministrazione trasparente.", "", "survey.html");
        b.Append("<h1>Platform survey</h1>");
        if (input.Survey is not { } file)
        {
            b.Append("<p class=\"empty\">No survey yet: run <span class=\"mono\">iod survey</span>.</p>");
            SiteLayout.Close(b);
            return b.ToString();
        }

        var all = file.Municipalities.OrderBy(e => e.Name, StringComparer.Ordinal).ToList();
        b.Append(CultureInfo.InvariantCulture, $"<p class=\"sub\">Which software each municipality uses for its website and its <i>Amministrazione trasparente</i>. One adapter per platform lets the tool read every municipality that uses it.</p>");
        b.Append(CultureInfo.InvariantCulture, $"<p class=\"note\">Updated {file.UpdatedAt:yyyy-MM-dd HH:mm} UTC · {all.Count} municipalities · platforms catalog v{E(file.PlatformsVersion ?? "?")} · list of municipalities from {E(file.Source)}</p>");

        b.Append("<section class=\"card\"><h2>Summary</h2><div class=\"bars\">");
        var counts = Enum.GetValues<SurveyClass>().Select(c => (Class: c, Count: all.Count(e => e.Result == EnumText.ToSnake(c)))).ToList();
        var max = counts.Max(c => c.Count);
        foreach (var (c, n) in counts)
        {
            Bar(b, SurveyWriter.Describe(c), n, max, all.Count);
        }

        b.Append("</div></section>");

        b.Append("<section class=\"card\"><h2>Transparency platforms</h2>");
        PlatformTable(b, all, input.Platforms, PlatformKind.Transparency, e => e.TransparencyPlatform);
        b.Append("</section>");

        b.Append("<section class=\"card\"><h2>All municipalities</h2>");
        SiteLayout.Filter(b, "#survey tbody tr", "Filter by name, platform or result");
        b.Append("<div class=\"table-wrap\"><table id=\"survey\"><thead><tr><th>Municipality</th><th>Result</th><th>Transparency</th><th>Website</th><th>Notes</th></tr></thead><tbody>");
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
                transparency += " <span class=\"badge st-published\" data-tip=\"The tool reads this platform by itself\">adapter</span>";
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
        b.Append("<p class=\"note\">Sites whose robots.txt forbids automated access are reported, never read: we do not try to get around it. \"Unreachable\" sites may only refuse connections from cloud servers.</p></section>");
        SiteLayout.Close(b);
        return b.ToString();
    }

    private static void PlatformTable(StringBuilder b, List<SurveyEntry> all, PlatformCatalog? platforms, PlatformKind kind, Func<SurveyEntry, string?> select)
    {
        var groups = all.GroupBy(e => select(e) ?? "").OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).ToList();
        b.Append("<table><thead><tr><th>Platform</th><th class=\"num\">Municipalities</th><th>Adapter</th></tr></thead><tbody>");
        foreach (var g in groups)
        {
            var platform = platforms?.Platforms.FirstOrDefault(p => p.Kind == kind && p.Id == g.Key);
            var label = g.Key.Length == 0 ? "<i>not recognised</i>" : E(platform?.Name ?? g.Key);
            var adapter = platform is null ? "–" : EnumText.ToSnake(platform.Adapter).Replace('_', ' ');
            b.Append(CultureInfo.InvariantCulture, $"<tr><td>{label}</td><td class=\"num\">{g.Count()}</td><td>{E(adapter)}</td></tr>");
        }

        b.Append("</tbody></table>");
    }

    private static string SurveyBadge(string result)
    {
        var (css, label) = result switch
        {
            "known_platform" => ("st-published", "known platform"),
            "unknown_platform" => ("st-to_verify", "unknown platform"),
            "no_transparency_link" => ("st-to_verify", "no transparency link"),
            "robots_blocked" => ("st-missing", "robots.txt forbids"),
            _ => ("st-not_applicable", "unreachable"),
        };
        return $"<span class=\"badge {css}\">{E(label)}</span>";
    }

    // ---- Discoveries ----

    public static string Discoveries(Inputs input, Catalog? catalog)
    {
        var b = new StringBuilder();
        SiteLayout.Open(b, "Discoveries — Italian Open Data", "What the platform adapters found by themselves in each municipality's Amministrazione trasparente.", "", "discoveries.html");
        b.Append("<h1>Discoveries</h1>");
        if (input.Discoveries is not { } file || file.Municipalities.Count == 0)
        {
            b.Append("<p class=\"empty\">No discoveries yet: run <span class=\"mono\">iod discover</span>.</p>");
            SiteLayout.Close(b);
            return b.ToString();
        }

        var found = file.Municipalities.SelectMany(m => m.Datasets).Count(d => d.Outcome == "found");
        var total = file.Municipalities.Where(m => m.Problem is null).Sum(m => m.Datasets.Count);
        b.Append("<p class=\"sub\">What the platform adapters found, without any human help, in each municipality's <i>Amministrazione trasparente</i>. These are <b>proposals</b>: they become records marked “to review”, and a person checks them.</p>");
        b.Append(CultureInfo.InvariantCulture, $"<p class=\"note\">Updated {file.UpdatedAt:yyyy-MM-dd HH:mm} UTC · {file.Municipalities.Count} municipalities · found an edition for <b>{found}</b> of {total} dataset searches</p>");

        var ids = file.Municipalities.SelectMany(m => m.Datasets).Select(d => d.Dataset).Distinct().Order(StringComparer.Ordinal).ToList();
        b.Append("<section class=\"card\"><h2>Latest period found</h2>");
        b.Append("<p class=\"note\">Each cell shows the latest period found. ∅ the section is empty · ≠ it lists publications, none of this dataset · ? the page could not be read · – no section with that name · * one publication for the whole year where quarters are expected.</p>");
        b.Append("<div class=\"table-wrap\"><table class=\"matrix\"><thead><tr><th>Municipality</th>");
        foreach (var id in ids)
        {
            b.Append(CultureInfo.InvariantCulture, $"<th data-tip=\"{E(DatasetTitle(catalog, id))}\" tabindex=\"0\">{E(id)}</th>");
        }

        b.Append("</tr></thead><tbody>");
        var indexed = input.Scores.Municipalities.Select(m => m.IstatCode).ToHashSet(StringComparer.Ordinal);
        foreach (var m in file.Municipalities.OrderBy(m => m.Name, StringComparer.Ordinal))
        {
            var name = indexed.Contains(m.IstatCode) ? $"<a href=\"{MunicipalityFile(m.IstatCode)}\">{E(m.Name)}</a>" : E(m.Name);
            b.Append(CultureInfo.InvariantCulture, $"<tr><td><a href=\"#m{E(m.IstatCode)}\" aria-label=\"Details for {E(m.Name)}\">↓</a> {name}</td>");
            foreach (var id in ids)
            {
                var d = m.Datasets.FirstOrDefault(x => x.Dataset == id);
                b.Append(d is null ? "<td>–</td>" : MatrixCell(d, catalog, m.Name));
            }

            b.Append("</tr>");
        }

        b.Append("</tbody></table></div></section>");

        b.Append("<section class=\"card\"><h2>Details</h2>");
        foreach (var m in file.Municipalities.OrderBy(m => m.Name, StringComparer.Ordinal))
        {
            b.Append(CultureInfo.InvariantCulture, $"<details id=\"m{E(m.IstatCode)}\"><summary><b>{E(m.Name)}</b> <small class=\"sub\">ISTAT {E(m.IstatCode)} · {E(m.Platform)}</small></summary><div class=\"body\">");
            if (m.TransparencyUrl is not null)
            {
                b.Append(CultureInfo.InvariantCulture, $"<p><a href=\"{E(m.TransparencyUrl)}\">Amministrazione trasparente</a> · read {m.DiscoveredAt:yyyy-MM-dd}</p>");
            }

            if (m.Problem is not null)
            {
                b.Append("<p class=\"bad\">").Append(E(m.Problem)).Append("</p>");
            }

            foreach (var d in m.Datasets)
            {
                DiscoveryDetail(b, d, catalog);
            }

            b.Append("</div></details>");
        }

        b.Append("</section>");
        SiteLayout.Close(b);
        return b.ToString();
    }

    private static string MatrixCell(DatasetDiscovery d, Catalog? catalog, string municipality)
    {
        var title = DatasetTitle(catalog, d.Dataset);
        if (d.Outcome == "found")
        {
            var latest = d.Editions.FirstOrDefault();
            if (latest is null)
            {
                return $"<td data-tip=\"{E($"{municipality} · {title}: found, but the titles do not say the period")}\" tabindex=\"0\">(no period)</td>";
            }

            var formats = latest.Withheld
                ? d.WithheldFormats.Where(f => f != "?")
                : latest.Items.SelectMany(i => i.Documents).Select(x => x.Format).OfType<string>().Distinct().Order(StringComparer.Ordinal);
            var joined = string.Join("+", formats);
            var period = latest.WholeYear ? $"{latest.Period}*" : latest.Period;
            var tip = $"{municipality} · {title}: latest {latest.Period}{(joined.Length > 0 ? $", {joined}" : "")}";
            return $"<td data-tip=\"{E(tip)}\" tabindex=\"0\"><b>{E(period)}</b>{(joined.Length > 0 ? $"<br><small>{E(joined)}</small>" : "")}</td>";
        }

        var (symbol, meaning) = d.Outcome switch
        {
            "section_empty" => ("∅", "the section exists but is empty"),
            "no_matching_items" => ("≠", "the section lists publications, none of this dataset"),
            "section_unreadable" => ("?", "the section page could not be read"),
            _ => ("–", "no section with that name"),
        };
        return $"<td class=\"sub\" data-tip=\"{E($"{municipality} · {title}: {meaning}")}\" tabindex=\"0\">{symbol}</td>";
    }

    private static void DiscoveryDetail(StringBuilder b, DatasetDiscovery d, Catalog? catalog)
    {
        var section = d.SectionUrls.FirstOrDefault();
        b.Append(CultureInfo.InvariantCulture, $"<p><b>{E(d.Dataset)}</b> {E(DatasetTitle(catalog, d.Dataset))}");
        if (section is not null)
        {
            b.Append(CultureInfo.InvariantCulture, $" · <a href=\"{E(section)}\">section</a>");
        }

        b.Append(CultureInfo.InvariantCulture, $" <small class=\"sub\">{E(d.Outcome.Replace('_', ' '))}</small></p>");
        var lines = new List<string>();
        foreach (var e in d.Editions)
        {
            var period = e.WholeYear ? $"{e.Period} (whole year)" : e.Period;
            var notLoaded = e.FilesNotLoaded > 0 ? $"; files of {e.FilesNotLoaded} publications not loaded (request budget)" : "";
            if (e.Withheld)
            {
                lines.Add($"<b>{E(period)}</b>: {e.ItemCount} publications <small class=\"sub\">(titles withheld: they name people)</small>{E(notLoaded)}");
                continue;
            }

            var docs = e.Items.SelectMany(i => i.Documents).ToList();
            var files = string.Join(", ", docs.Take(3).Select(x => $"<a class=\"mono\" href=\"{E(x.Url)}\">{E(x.Format ?? "file")}</a>"));
            var titles = string.Join(" · ", e.Items.Select(i => i.Title).Distinct().Take(3));
            lines.Add($"<b>{E(period)}</b>: {E(titles)} — {docs.Count} files{(files.Length > 0 ? $" ({files}{(docs.Count > 3 ? ", …" : "")})" : "")}{E(notLoaded)}");
        }

        if (d.WithoutPeriodWithheld > 0)
        {
            lines.Add($"{d.WithoutPeriodWithheld} publications without a period in the title <small class=\"sub\">(titles withheld: they name people)</small>");
        }

        if (d.WithoutPeriod.Count > 0)
        {
            lines.Add($"without a period in the title: {E(string.Join(" · ", d.WithoutPeriod.Take(3)))}{(d.WithoutPeriod.Count > 3 ? " …" : "")}");
        }

        if (d.Note is not null)
        {
            lines.Add($"note: {E(d.Note)}");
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

    // ---- Broken links ----

    public static string Links(Inputs input)
    {
        var problems = input.Scores.Municipalities
            .SelectMany(m => m.Datasets.SelectMany(d => d.LinkProblems.Select(p => (Municipality: m, Dataset: d, Problem: p))))
            .OrderBy(x => x.Municipality.Name, StringComparer.Ordinal).ThenBy(x => x.Dataset.Id, StringComparer.Ordinal)
            .ToList();
        var b = new StringBuilder();
        SiteLayout.Open(b, "Broken links — Italian Open Data", "Links to municipal open data that did not work at the last check.", "", "links.html");
        b.Append("<h1>Broken links</h1>");
        var total = input.Scores.Municipalities.Sum(m => m.LinksTotal);
        b.Append(CultureInfo.InvariantCulture, $"<p class=\"sub\">{problems.Count} of {total} links did not work at the last check. A link that stops working is often a file moved by a new version of the website: the record needs the new address.</p>");
        if (problems.Count == 0)
        {
            b.Append("<section class=\"card\"><p class=\"empty\">Every link works.</p></section>");
            SiteLayout.Close(b);
            return b.ToString();
        }

        b.Append("<section class=\"card\">");
        SiteLayout.Filter(b, "#links tbody tr", "Filter by municipality, dataset or problem");
        b.Append("<div class=\"table-wrap\"><table id=\"links\"><thead><tr><th>Municipality</th><th>Dataset</th><th>Link</th><th>Problem</th><th>Since</th></tr></thead><tbody>");
        foreach (var (m, d, p) in problems)
        {
            var state = input.State.Urls.GetValueOrDefault(p.Url);
            var what = state?.HttpStatus is { } status ? $"{status} · {OutcomeLabel(p.Outcome)}" : OutcomeLabel(p.Outcome);
            b.Append(CultureInfo.InvariantCulture, $"<tr><td><a href=\"{MunicipalityFile(m.IstatCode)}\">{E(m.Name)}</a></td><td data-tip=\"{E(d.Title)}\" tabindex=\"0\">{E(d.Id)}</td>");
            b.Append(CultureInfo.InvariantCulture, $"<td><a class=\"mono\" href=\"{E(p.Url)}\">{E(FileName(p.Url))}</a><br><small>{E(Host(p.Url))}</small></td>");
            b.Append(CultureInfo.InvariantCulture, $"<td>{E(what)}{(p.Problem is null ? "" : $"<br><small>{E(p.Problem)}</small>")}</td><td class=\"nowrap\">{(p.FailingSince is { } since ? since.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "–")}</td></tr>");
        }

        b.Append("</tbody></table></div></section>");
        SiteLayout.Close(b);
        return b.ToString();
    }

    // ---- Helpers ----

    private static int MachineProposals(Repository? repository, string istatCode) =>
        repository?.Municipalities.FirstOrDefault(x => x.Info.IstatCode == istatCode)?.Datasets.Values
            .Count(r => r.Curation?.VerifiedBy == DiscoveryApplier.MachineCurator && r.Status != DatasetStatus.ToVerify) ?? 0;

    private static void StatusCounts(StringBuilder b, MunicipalityScore m)
    {
        var parts = new List<(string Status, int Count)>
        {
            ("published", m.Published), ("missing", m.Missing), ("to_verify", m.ToVerify), ("not_applicable", m.NotApplicable),
        };
        foreach (var (status, count) in parts.Where(x => x.Count > 0))
        {
            b.Append(CultureInfo.InvariantCulture, $"<span class=\"badge st-{status}\" data-tip=\"{count} datasets {E(StatusLabel(status))}\">{count} {E(StatusLabel(status))}</span> ");
        }
    }

    private static string StatusBadge(string status) => $" <span class=\"badge st-{E(status)}\">{E(StatusLabel(status))}</span>";

    private static string StatusLabel(string status) => status switch
    {
        "published" => "published",
        "missing" => "missing",
        "to_verify" => "to research",
        "not_applicable" => "not applicable",
        _ => status.Replace('_', ' '),
    };

    internal static string OutcomeLabel(string outcome) => outcome switch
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
        _ => outcome.Replace('_', ' '),
    };

    private static string PlatformName(PlatformCatalog? platforms, PlatformKind kind, string id) =>
        platforms?.Platforms.FirstOrDefault(p => p.Kind == kind && p.Id == id)?.Name ?? id;

    private static string DatasetTitle(Catalog? catalog, string id) => catalog?.Dataset(id) is { } d ? d.TitleIt ?? d.Title : id;

    private static void Kpi(StringBuilder b, string label, string value, string detail) =>
        b.Append(CultureInfo.InvariantCulture, $"<div class=\"kpi\"><div class=\"label\">{E(label)}</div><div class=\"value\">{E(value)}</div><div class=\"detail\">{E(detail)}</div></div>");

    private static void Bar(StringBuilder b, string label, int count, int max, int total)
    {
        var share = total == 0 ? 0 : 100.0 * count / total;
        var width = max == 0 ? 0 : 100.0 * count / max;
        var shareText = share.ToString("0", CultureInfo.InvariantCulture);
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

    private static string FileName(string url)
    {
        var path = url.Split('?', '#')[0].TrimEnd('/');
        var name = path[(path.LastIndexOf('/') + 1)..];
        name = Uri.UnescapeDataString(name);

        // Escapes left after UTF-8 decoding are Latin-1 (the Parsec repository): "%E0" is "à".
        name = System.Text.RegularExpressions.Regex.Replace(name, "%([0-9A-Fa-f]{2})", x => ((char)Convert.ToByte(x.Groups[1].Value, 16)).ToString());

        return name.Length == 0 ? url : name;
    }

    private static string Short(string url) => url.Length <= 80 ? url : url[..77] + "…";

    private static string Host(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : "";

    private static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => (bytes / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB",
        _ => (bytes / 1024.0 / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB",
    };

    private static string Index(double? value) => value is null ? "–" : value.Value.ToString("0.#", CultureInfo.InvariantCulture);

    private static string Pct(double? value) => value is null ? "–" : value.Value.ToString("0.#", CultureInfo.InvariantCulture) + "%";

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
