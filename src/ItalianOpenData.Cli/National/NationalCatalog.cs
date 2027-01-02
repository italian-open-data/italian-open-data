using System.Globalization;
using System.Text.RegularExpressions;
using ItalianOpenData.Model;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.National;

public enum NationalReader
{
    Pharmacies,
    Schools,
    Waste,
    WasteCosts,
    Votes,
    Residents,
    PopulationChanges,
    Employees,
    Projects,
    FuelStations,
    Tenders,
    TrafficZones,
    Markets,
    WifiHotspots,
    Defibrillators,
    Parking,
    Charging,
    Taxpayers,
    SeismicZones,
    Hospitals,
    Broadband,

    /// <summary>The pages of the section "calendars" of the catalog: <see cref="WasteCalendars"/>.</summary>
    Calendars,
}

/// <summary>A national list to read: one entry of <see cref="NationalCatalog.FileName"/>.</summary>
/// <param name="VersionPage">Null, with the pattern, for a file the publisher renews at the same address, and for a search: they are asked for every time they are due, and the day of the data is in the file.</param>
/// <param name="Since">
/// For a list whose editions do not replace each other, as the days of a vote: every one since this day is read, once, and each
/// municipality keeps the last it is in. Null: only the latest is read.
/// </param>
/// <param name="Region">For the list of one region only, or of one autonomous province: the others have no answer from it. Null: all of Italy.</param>
/// <param name="YearDay">For an edition that is a year, the month and the day of the data: 1231, or 0101 for what is counted on 1 January.</param>
/// <param name="Calendars">For the page of a company that collects the waste: how to read it.</param>
/// <param name="EditionPage">For a publisher with a page for each edition: its address, with the name of the edition in place of <see cref="VersionMark"/>. The file is then the first <paramref name="FilePattern"/> finds in it; its groups "year" and "quarter", if any, say of when the data are.</param>
public sealed record NationalSource(
    string Id, string Dataset, NationalReader Reader, string Title, string? TitleIt, string Address, Uri? VersionPage, Regex? VersionPattern, string Publisher, string? License, string LandingPage, string? MunicipalityPage = null, DateOnly? Since = null, string YearDay = "1231", string? Region = null, string? EditionPage = null, Regex? FilePattern = null, CalendarRules? Calendars = null)
{
    /// <summary>What <see cref="Address"/> holds in place of the name of the edition.</summary>
    public const string VersionMark = "{version}";
}

/// <summary>The official lists that cover every municipality, from <c>catalog/national-sources.yaml</c>.</summary>
public sealed class NationalCatalog
{
    public const string FileName = "catalog/national-sources.yaml";

    public required IReadOnlyList<NationalSource> Sources { get; init; }

    /// <summary>What has no file for every municipality, only a page for each.</summary>
    public IReadOnlyList<NationalPages> Pages { get; init; } = [];

    public static NationalCatalog? Load(string root, Catalog catalog, Diagnostics diagnostics)
    {
        var map = YamlMap.Load(Path.Combine(root, FileName), FileName, diagnostics);
        return map is null ? null : Parse(map, catalog);
    }

    internal static NationalCatalog? Parse(YamlMap map, Catalog catalog)
    {
        map.String("version", required: true);
        var sources = new List<NationalSource>();
        foreach (var (item, calendars) in map.MapList("sources", required: true).Select(i => (i, false)).Concat(map.MapList("calendars").Select(i => (i, true))))
        {
            var id = item.String("id", required: true);
            var dataset = calendars ? WasteCalendars.Dataset : item.String("dataset", required: true);
            var reader = calendars ? NationalReader.Calendars : item.Enum<NationalReader>("reader", required: true);
            var title = calendars ? "Waste collection calendar" : item.String("title", required: true);
            var titleIt = calendars ? "Calendario della raccolta dei rifiuti" : item.String("title_it");
            var address = item.String("address", required: true);
            var page = item.String("version_page");
            var pattern = Pattern(item, item.String("version_pattern"));
            var publisher = item.String("publisher", required: true);
            var license = item.String("license");
            var landing = item.String("landing_page", required: true);
            var ownPage = item.String("municipality_page");
            var since = item.Date("since");
            var region = item.String("region");
            if (region is not null && !NationalPlaces.Regions.Contains(region) && !NationalPlaces.AutonomousProvinces.Contains(region))
            {
                item.Error(item.MarkOf("region"), $"'{region}' is not a region, nor an autonomous province");
            }

            var editionPage = item.String("edition_page");
            var filePattern = Pattern(item, item.String("file_pattern"), "file_pattern");
            if (editionPage is not null != filePattern is not null || (editionPage is not null && (since is not null || page is null || !editionPage.Contains(NationalSource.VersionMark, StringComparison.Ordinal))))
            {
                item.Error(item.MarkOf("edition_page"), $"edition_page, with {NationalSource.VersionMark} in it, goes with file_pattern and version_page, and not with since");
            }

            var yearDay = item.String("year_day") ?? "12-31";
            if (!DateOnly.TryParseExact("2025-" + yearDay, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                item.Error(item.MarkOf("year_day"), $"'{yearDay}' is not a month and a day, as in 01-01");
            }

            var rules = calendars ? Rules(item) : null;
            if (!calendars && reader == NationalReader.Calendars)
            {
                item.Error(item.MarkOf("reader"), "the calendars of the waste collection have a section of their own, 'calendars'");
            }

            item.ReportUnknownKeys();
            if (id is null || dataset is null || reader is null || title is null || address is null || publisher is null || landing is null)
            {
                continue;
            }

            if (sources.Exists(s => s.Id == id))
            {
                item.Error(item.MarkOf("id"), $"duplicate source id '{id}'");
            }

            if (catalog.Dataset(dataset) is null)
            {
                item.Error(item.MarkOf("dataset"), $"unknown dataset '{dataset}'");
            }

            var marked = address.Contains(NationalSource.VersionMark, StringComparison.Ordinal);
            if (marked != page is not null || marked != pattern is not null)
            {
                item.Error(item.MarkOf("address"), $"{NationalSource.VersionMark} in the address, version_page and version_pattern go together");
            }

            if (!marked && reader is { } used && !NationalReaders.FindsDay(used))
            {
                item.Error(item.MarkOf("address"), $"the address needs {NationalSource.VersionMark}, the name of the edition: this reader finds no date in the file");
            }

            var web = true;
            foreach (var (key, value) in new[] { ("address", address.Replace(NationalSource.VersionMark, "0", StringComparison.Ordinal)), ("edition_page", (editionPage ?? landing).Replace(NationalSource.VersionMark, "0", StringComparison.Ordinal)), ("version_page", page ?? landing), ("landing_page", landing), ("municipality_page", ownPage ?? landing) })
            {
                if (!Uri.TryCreate(value, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
                {
                    item.Error(item.MarkOf(key), $"'{value}' is not a web address");
                    web = false;
                }
            }

            if (web)
            {
                sources.Add(new NationalSource(id, dataset, reader.Value, title, titleIt, address, page is null ? null : new Uri(page), pattern, publisher, license, landing, ownPage, since, yearDay.Replace("-", "", StringComparison.Ordinal), region, editionPage, filePattern, rules));
            }
        }

        var pages = map.MapList("pages").Select(item => ParsePages(item, catalog, sources)).OfType<NationalPages>().ToList();
        map.ReportUnknownKeys();
        return map.Diagnostics.HasErrors ? null : new NationalCatalog { Sources = sources, Pages = pages };
    }

    /// <summary>What only a page of calendars has.</summary>
    private static CalendarRules? Rules(YamlMap item)
    {
        var link = Pattern(item, item.String("link_pattern", required: true), "link_pattern");
        var provinces = item.StringList("provinces", required: true);
        var names = item.Map("names") is { } own ? own.Keys().ToDictionary(k => k, k => own.String(k) ?? k, StringComparer.Ordinal) : [];
        if (link is null)
        {
            return null;
        }

        var groups = link.GetGroupNames();
        if (!groups.Contains("name"))
        {
            item.Error(item.MarkOf("link_pattern"), "the pattern needs a group named 'name': the municipality");
        }

        if (groups.Contains("code") != (item.String("municipality_page")?.Contains(NationalPages.CodeMark, StringComparison.Ordinal) ?? false))
        {
            item.Error(item.MarkOf("municipality_page"), $"{NationalPages.CodeMark} in municipality_page and a group named 'code' in link_pattern go together");
        }

        if (provinces.FirstOrDefault(p => p.Length != 3 || !p.All(char.IsAsciiDigit)) is { } wrong)
        {
            item.Error(item.MarkOf("provinces"), $"'{wrong}' is not the three digits of a province");
        }

        var more = new List<Uri>();
        foreach (var address in item.StringList("more_pages"))
        {
            if (Uri.TryCreate(address, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps)
            {
                more.Add(url);
            }
            else
            {
                item.Error(item.MarkOf("more_pages"), $"'{address}' is not a web address");
            }
        }

        var sections = new List<CalendarSection>();
        foreach (var section in item.MapList("sections"))
        {
            var (kind, anchor) = (section.String("kind", required: true), section.String("anchor", required: true));
            var pattern = Pattern(section, section.String("link_pattern", required: true), "link_pattern");
            var also = section.StringList("also");
            section.ReportUnknownKeys();
            if (kind is not null && !WasteCalendars.SectionKinds.Contains(kind))
            {
                section.Error(section.MarkOf("kind"), $"'{kind}' is not one of {string.Join(", ", WasteCalendars.SectionKinds)}");
            }
            else if (anchor is not null && !anchor.StartsWith('#'))
            {
                section.Error(section.MarkOf("anchor"), $"'{anchor}' does not begin with #: it is a part of municipality_page");
            }
            else if (pattern is not null && !pattern.GetGroupNames().Contains("name"))
            {
                section.Error(section.MarkOf("link_pattern"), "the pattern needs a group named 'name': the municipality");
            }
            else if (kind is not null && anchor is not null && pattern is not null)
            {
                sections.Add(new CalendarSection(kind, anchor, pattern) { Also = also });
            }
        }

        if (sections.Count > 0 && !groups.Contains("code"))
        {
            item.Error(item.MarkOf("sections"), "the sections are parts of municipality_page: it is needed");
        }

        return new CalendarRules(link, provinces, names) { MorePages = more, Sections = sections, Without = item.StringList("no_calendar") };
    }

    private static NationalPages? ParsePages(YamlMap item, Catalog catalog, List<NationalSource> sources)
    {
        var id = item.String("id", required: true);
        var dataset = item.String("dataset", required: true);
        var title = item.String("title", required: true);
        var titleIt = item.String("title_it");
        var codes = item.String("codes", required: true);
        var page = item.String("municipality_page", required: true);
        var years = Pattern(item, item.String("year_pattern", required: true), "year_pattern");
        var none = item.String("none_pattern", required: true);
        var due = item.String("due", required: true);
        var publisher = item.String("publisher", required: true);
        var license = item.String("license");
        var landing = item.String("landing_page", required: true);
        item.ReportUnknownKeys();
        if (id is null || dataset is null || title is null || codes is null || page is null || years is null || none is null || due is null || publisher is null || landing is null)
        {
            return null;
        }

        if (sources.Exists(s => s.Id == id))
        {
            item.Error(item.MarkOf("id"), $"duplicate source id '{id}'");
        }

        if (catalog.Dataset(dataset) is null)
        {
            item.Error(item.MarkOf("dataset"), $"unknown dataset '{dataset}'");
        }

        if (!page.Contains(NationalPages.CodeMark, StringComparison.Ordinal))
        {
            item.Error(item.MarkOf("municipality_page"), $"the page needs {NationalPages.CodeMark}: the code of the municipality");
        }

        foreach (var (key, value) in new[] { ("codes", codes), ("municipality_page", page), ("landing_page", landing) })
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
            {
                item.Error(item.MarkOf(key), $"'{value}' is not a web address");
            }
        }

        if (!DateOnly.TryParseExact("2025-" + due, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            item.Error(item.MarkOf("due"), $"'{due}' is not a month and a day, as in 06-30");
        }

        return new NationalPages(
            id, dataset, title, titleIt, codes, page, years, new Regex(Regex.Escape(none), RegexOptions.CultureInvariant | RegexOptions.IgnoreCase), (day.Month, day.Day), publisher, license, landing);
    }

    private static Regex? Pattern(YamlMap item, string? pattern, string key = "version_pattern")
    {
        if (pattern is null)
        {
            return null;
        }

        try
        {
            var regex = new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
            if (regex.GetGroupNumbers().Length > 1)
            {
                return regex;
            }

            item.Error(item.MarkOf(key), "the pattern needs a group: the edition, or the year");
        }
        catch (ArgumentException ex)
        {
            item.Error(item.MarkOf(key), $"invalid regular expression: {ex.Message}");
        }

        return null;
    }
}
