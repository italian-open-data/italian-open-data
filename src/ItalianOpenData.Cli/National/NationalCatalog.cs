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
}

/// <summary>A national list to read: one entry of <see cref="NationalCatalog.FileName"/>.</summary>
/// <param name="Since">
/// For a list whose editions do not replace each other, as the days of a vote: every one since this day is read, once, and each
/// municipality keeps the last it is in. Null: only the latest is read.
/// </param>
/// <param name="YearDay">For an edition that is a year, the month and the day of the data: 1231, or 0101 for what is counted on 1 January.</param>
public sealed record NationalSource(
    string Id, string Dataset, NationalReader Reader, string Title, string? TitleIt, string Address, Uri VersionPage, Regex VersionPattern, string Publisher, string? License, string LandingPage, string? MunicipalityPage = null, DateOnly? Since = null, string YearDay = "1231")
{
    /// <summary>What <see cref="Address"/> holds in place of the name of the edition.</summary>
    public const string VersionMark = "{version}";
}

/// <summary>The official lists that cover every municipality, from <c>catalog/national-sources.yaml</c>.</summary>
public sealed class NationalCatalog
{
    public const string FileName = "catalog/national-sources.yaml";

    public required IReadOnlyList<NationalSource> Sources { get; init; }

    public static NationalCatalog? Load(string root, Catalog catalog, Diagnostics diagnostics)
    {
        var map = YamlMap.Load(Path.Combine(root, FileName), FileName, diagnostics);
        return map is null ? null : Parse(map, catalog);
    }

    internal static NationalCatalog? Parse(YamlMap map, Catalog catalog)
    {
        map.String("version", required: true);
        var sources = new List<NationalSource>();
        foreach (var item in map.MapList("sources", required: true))
        {
            var id = item.String("id", required: true);
            var dataset = item.String("dataset", required: true);
            var reader = item.Enum<NationalReader>("reader", required: true);
            var title = item.String("title", required: true);
            var titleIt = item.String("title_it");
            var address = item.String("address", required: true);
            var page = item.String("version_page", required: true);
            var pattern = Pattern(item, item.String("version_pattern", required: true));
            var publisher = item.String("publisher", required: true);
            var license = item.String("license");
            var landing = item.String("landing_page", required: true);
            var ownPage = item.String("municipality_page");
            var since = item.Date("since");
            var yearDay = item.String("year_day") ?? "12-31";
            if (!DateOnly.TryParseExact("2025-" + yearDay, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                item.Error(item.MarkOf("year_day"), $"'{yearDay}' is not a month and a day, as in 01-01");
            }

            item.ReportUnknownKeys();
            if (id is null || dataset is null || reader is null || title is null || address is null || page is null || pattern is null || publisher is null || landing is null)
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

            if (!address.Contains(NationalSource.VersionMark, StringComparison.Ordinal))
            {
                item.Error(item.MarkOf("address"), $"the address needs {NationalSource.VersionMark}: the name of the edition");
            }

            var web = true;
            foreach (var (key, value) in new[] { ("address", address.Replace(NationalSource.VersionMark, "0", StringComparison.Ordinal)), ("version_page", page), ("landing_page", landing), ("municipality_page", ownPage ?? landing) })
            {
                if (!Uri.TryCreate(value, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
                {
                    item.Error(item.MarkOf(key), $"'{value}' is not a web address");
                    web = false;
                }
            }

            if (web)
            {
                sources.Add(new NationalSource(id, dataset, reader.Value, title, titleIt, address, new Uri(page), pattern, publisher, license, landing, ownPage, since, yearDay.Replace("-", "", StringComparison.Ordinal)));
            }
        }

        map.ReportUnknownKeys();
        return map.Diagnostics.HasErrors ? null : new NationalCatalog { Sources = sources };
    }

    private static Regex? Pattern(YamlMap item, string? pattern)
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

            item.Error(item.MarkOf("version_pattern"), "the pattern needs a group: the name of the edition");
        }
        catch (ArgumentException ex)
        {
            item.Error(item.MarkOf("version_pattern"), $"invalid regular expression: {ex.Message}");
        }

        return null;
    }
}
