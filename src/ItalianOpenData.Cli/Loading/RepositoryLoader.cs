using System.Text.RegularExpressions;
using ItalianOpenData.Model;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Loading;

/// <summary>
/// Loads and validates the curated files. Every problem is reported in <see cref="Diagnostics"/>
/// with file, line and column; loading continues past errors so that all of them are reported at once.
/// </summary>
public static partial class RepositoryLoader
{
    public static Repository? Load(string root, Diagnostics diagnostics)
    {
        var catalog = LoadCatalog(root, diagnostics);
        if (catalog is null)
        {
            return null;
        }

        var municipalities = new List<MunicipalityEntry>();
        var territories = Path.Combine(root, RepoPaths.TerritoriesDir);
        if (Directory.Exists(territories))
        {
            var files = Directory
                .EnumerateFiles(territories, RepoPaths.MunicipalityFile, SearchOption.AllDirectories)
                .Order(StringComparer.Ordinal);
            foreach (var file in files)
            {
                var entry = LoadMunicipality(root, file, catalog, diagnostics);
                if (entry is not null)
                {
                    municipalities.Add(entry);
                }
            }
        }
        else
        {
            diagnostics.Warning(RepoPaths.TerritoriesDir, "folder not found: no municipalities to load");
        }

        foreach (var group in municipalities.GroupBy(m => m.Info.IstatCode).Where(g => g.Count() > 1))
        {
            foreach (var duplicate in group)
            {
                diagnostics.Error($"{duplicate.RelativeDirectory}/{RepoPaths.MunicipalityFile}", $"ISTAT code {group.Key} is used by more than one municipality");
            }
        }

        return new Repository { Root = root, Catalog = catalog, Municipalities = Corrections.Apply(root, catalog, municipalities, diagnostics) };
    }

    internal static Catalog? LoadCatalog(string root, Diagnostics diagnostics)
    {
        var path = Path.Combine(root, RepoPaths.CatalogFile);
        var map = YamlMap.Load(path, RepoPaths.CatalogFile, diagnostics);
        return map is null ? null : ParseCatalog(map);
    }

    internal static Catalog? ParseCatalog(YamlMap map)
    {
        var version = map.String("version", required: true);

        var categories = new List<CatalogCategory>();
        foreach (var item in map.MapList("categories", required: true))
        {
            var id = item.String("id", required: true);
            var name = item.String("name", required: true);
            var category = new CatalogCategory
            {
                Id = id ?? "",
                Name = name ?? "",
                NameIt = item.String("name_it"),
                CountsForPublicationIndex = item.Bool("counts_for_publication_index") ?? false,
            };
            item.ReportUnknownKeys();
            if (id is null)
            {
                continue;
            }

            if (categories.Any(c => c.Id == id))
            {
                item.Error($"duplicate category id '{id}'");
                continue;
            }

            categories.Add(category);
        }

        var datasets = new List<ExpectedDataset>();
        foreach (var item in map.MapList("datasets", required: true))
        {
            var id = item.String("id", required: true);
            var categoryId = item.String("category", required: true);
            var title = item.String("title", required: true);
            var frequency = item.Enum<Frequency>("frequency", required: true);
            var priority = item.Enum<Priority>("priority", required: true);
            var holder = item.Enum<Holder>("holder", required: true);
            var due = item.Int("due_after_months");
            var appliesWhen = item.String("applies_when") ?? "always";
            var preferred = item.StringList("preferred_formats");
            var dataset = new ExpectedDataset
            {
                Id = id ?? "",
                Category = categoryId ?? "",
                Title = title ?? "",
                TitleIt = item.String("title_it"),
                LegalBasis = item.String("legal_basis"),
                Frequency = frequency ?? Frequency.OnEvent,
                DueAfterMonths = due,
                Priority = priority ?? Priority.Low,
                Holder = holder ?? Holder.Municipality,
                AppliesWhen = appliesWhen,
                PreferredFormats = preferred,
                TypicalSource = item.String("typical_source"),
                Notes = item.String("notes"),
            };
            item.ReportUnknownKeys();

            if (id is null)
            {
                continue;
            }

            if (!DatasetIdPattern().IsMatch(id))
            {
                item.Error(item.MarkOf("id"), $"dataset id '{id}' must be a capital letter followed by two digits (e.g. A01)");
            }

            if (categoryId is not null && categories.All(c => c.Id != categoryId))
            {
                item.Error(item.MarkOf("category"), $"unknown category '{categoryId}'");
            }

            if (categoryId is not null && !id.StartsWith(categoryId, StringComparison.Ordinal))
            {
                item.Warning(item.MarkOf("id"), $"dataset id '{id}' does not start with its category '{categoryId}'");
            }

            if (due is < 0)
            {
                item.Error(item.MarkOf("due_after_months"), "'due_after_months' cannot be negative");
            }

            if (due is not null && frequency is { } f && !f.IsPeriodic())
            {
                item.Warning(item.MarkOf("due_after_months"), "'due_after_months' is ignored for datasets that are not periodic");
            }

            foreach (var format in preferred.Where(p => !Formats.Declarable.Contains(p)))
            {
                item.Warning(item.MarkOf("preferred_formats"), $"unknown format '{format}'");
            }

            if (datasets.Any(d => d.Id == id))
            {
                item.Error($"duplicate dataset id '{id}'");
                continue;
            }

            datasets.Add(dataset);
        }

        map.ReportUnknownKeys();
        return version is null ? null : new Catalog { Version = version, Categories = categories, Datasets = datasets };
    }

    private static MunicipalityEntry? LoadMunicipality(string root, string file, Catalog catalog, Diagnostics diagnostics)
    {
        var relativeFile = RepoPaths.Relative(root, file);
        var map = YamlMap.Load(file, relativeFile, diagnostics);
        if (map is null)
        {
            return null;
        }

        var istat = map.String("istat_code", required: true);
        var name = map.String("name", required: true);
        var province = ParseArea(map.Map("province", required: true), withCode: true);
        var region = ParseArea(map.Map("region", required: true), withCode: false);
        var sizeClass = map.Enum<SizeClass>("size_class", required: true);
        var population = ParsePopulation(map);
        var website = Url(map, "website");
        var transparency = Url(map, "transparency_section");
        var portal = Url(map, "open_data_portal");
        var federated = ParseFederated(map);
        var services = map.BoolMap("services");
        map.ReportUnknownKeys();

        if (istat is null || name is null || province is null || region is null || sizeClass is null)
        {
            return null;
        }

        if (!IstatPattern().IsMatch(istat))
        {
            map.Error(map.MarkOf("istat_code"), $"ISTAT code '{istat}' must have 6 digits (write it in quotes to keep the leading zero)");
        }
        else if (!istat.StartsWith(province.IstatCode, StringComparison.Ordinal))
        {
            map.Error(map.MarkOf("istat_code"), $"ISTAT code '{istat}' does not start with the province code '{province.IstatCode}'");
        }

        // The folder layout must mirror the codes: territories/<region>-<name>/<province>-<name>/<istat>-<name>/
        var directory = Path.GetDirectoryName(file)!;
        var relativeDirectory = RepoPaths.Relative(root, directory);
        var parts = relativeDirectory.Split('/');
        if (parts.Length != 4)
        {
            diagnostics.Error(relativeFile, "municipality folders must be at territories/<region>/<province>/<municipality>/");
        }
        else
        {
            ExpectPrefix(diagnostics, relativeFile, parts[1], region.IstatCode, "region");
            ExpectPrefix(diagnostics, relativeFile, parts[2], province.IstatCode, "province");
            ExpectPrefix(diagnostics, relativeFile, parts[3], istat, "municipality");
        }

        var municipality = new Municipality
        {
            IstatCode = istat,
            Name = name,
            Province = province,
            Region = region,
            SizeClass = sizeClass.Value,
            Population = population,
            Website = website,
            TransparencySection = transparency,
            OpenDataPortal = portal,
            FederatedCatalogs = federated,
            Services = services,
        };

        var datasets = LoadDatasets(root, directory, municipality, catalog, diagnostics);
        return new MunicipalityEntry
        {
            Info = municipality,
            Directory = directory,
            RelativeDirectory = relativeDirectory,
            Datasets = datasets,
        };
    }

    internal static Population? ParsePopulation(YamlMap map)
    {
        if (map.Map("population") is not { } population)
        {
            return null;
        }

        var value = population.Int("value", required: true);
        var year = population.Int("year", required: true);
        var source = population.String("source");
        population.ReportUnknownKeys();
        return value is null || year is null ? null : new Population(value.Value, year.Value, source);
    }

    internal static IReadOnlyList<string> ParseFederated(YamlMap map)
    {
        var federated = map.StringList("federated_catalogs");
        foreach (var url in federated.Where(u => !IsHttpUrl(u)))
        {
            map.Error(map.MarkOf("federated_catalogs"), $"'{url}' is not a valid http(s) URL");
        }

        return federated;
    }

    private static Dictionary<string, DatasetRecord> LoadDatasets(
        string root, string municipalityDirectory, Municipality municipality, Catalog catalog, Diagnostics diagnostics)
    {
        var result = new Dictionary<string, DatasetRecord>(StringComparer.Ordinal);
        var directory = Path.Combine(municipalityDirectory, RepoPaths.DatasetsDir);
        if (!Directory.Exists(directory))
        {
            return result;
        }

        foreach (var file in Directory.EnumerateFiles(directory).Order(StringComparer.Ordinal))
        {
            var relativeFile = RepoPaths.Relative(root, file);
            if (!file.EndsWith(".yaml", StringComparison.Ordinal))
            {
                diagnostics.Warning(relativeFile, "only .yaml files are expected in a datasets folder");
                continue;
            }

            var record = LoadDataset(file, relativeFile, municipality, catalog, diagnostics);
            if (record is null)
            {
                continue;
            }

            if (result.ContainsKey(record.Expected))
            {
                diagnostics.Error(relativeFile, $"another file of this municipality already describes {record.Expected}");
                continue;
            }

            result[record.Expected] = record;
        }

        return result;
    }

    private static DatasetRecord? LoadDataset(
        string file, string relativeFile, Municipality municipality, Catalog catalog, Diagnostics diagnostics)
    {
        var map = YamlMap.Load(file, relativeFile, diagnostics);
        return map is null ? null : ParseDataset(map, relativeFile, municipality, catalog);
    }

    /// <param name="correctedId">In a correction, the dataset it is written under: there is no "expected" field, and the file has another name.</param>
    internal static DatasetRecord? ParseDataset(YamlMap map, string relativeFile, Municipality municipality, Catalog catalog, string? correctedId = null)
    {
        var expectedId = correctedId ?? map.String("expected", required: true);
        var status = map.Enum<DatasetStatus>("status", required: true);
        var holder = map.String("holder");
        var landingPage = Url(map, "landing_page");
        var license = map.String("license");
        var documented = map.Bool("documented") ?? false;
        var expected = expectedId is null ? null : catalog.Dataset(expectedId);
        if (expectedId is not null && expected is null)
        {
            map.Error(map.MarkOf("expected"), $"'{expectedId}' is not in the catalog");
        }

        if (expectedId is not null && correctedId is null)
        {
            var fileName = Path.GetFileNameWithoutExtension(relativeFile);
            if (fileName != expectedId && !fileName.StartsWith(expectedId + "-", StringComparison.Ordinal))
            {
                map.Error(map.MarkOf("expected"), $"the file name must start with '{expectedId}-'");
            }
        }

        if (license is not null && !Formats.OpenLicenses.Contains(license))
        {
            map.Warning(map.MarkOf("license"), $"license '{license}' is not a recognised open license (use an SPDX id such as CC-BY-4.0)");
        }

        var editions = new List<Edition>();
        foreach (var item in map.MapList("editions"))
        {
            var edition = ParseEdition(item, expected);
            if (edition is null)
            {
                continue;
            }

            if (editions.Any(e => e.Period == edition.Period))
            {
                item.Error($"period '{edition.Period}' is listed more than once");
                continue;
            }

            editions.Add(edition);
        }

        var otherSources = new List<OtherSource>();
        foreach (var item in map.MapList("other_sources"))
        {
            var publisher = item.String("publisher", required: true);
            var url = Url(item, "url", required: true);
            var format = DeclaredFormat(item);
            item.ReportUnknownKeys();
            if (publisher is not null && url is not null)
            {
                otherSources.Add(new OtherSource(publisher, url, format));
            }
        }

        Curation? curation = null;
        var curationMap = map.Map("curation");
        if (curationMap is not null)
        {
            curation = new Curation(curationMap.String("verified_by"), curationMap.Date("verified_on"), curationMap.String("notes"));
            curationMap.ReportUnknownKeys();
        }

        map.ReportUnknownKeys();

        if (expectedId is null || status is null)
        {
            return null;
        }

        var linked = editions.Any(e => e.Distributions.Count > 0);
        switch (status.Value)
        {
            case DatasetStatus.Published when !linked:
                map.Error(map.MarkOf("status"), "a published dataset needs at least one edition with a distribution (url)");
                break;
            case DatasetStatus.Missing or DatasetStatus.NotApplicable or DatasetStatus.ToVerify when linked:
                map.Warning(map.MarkOf("status"), $"status is '{EnumText.ToSnake(status.Value)}' but some editions have links: should it be 'published'?");
                break;
        }

        if (expected is not null)
        {
            var flag = expected.AppliesWhen;
            if (flag != "always")
            {
                var known = municipality.Services.TryGetValue(flag, out var applies);
                if (known && applies == false && status != DatasetStatus.NotApplicable)
                {
                    map.Warning(map.MarkOf("status"), $"the municipality has '{flag}: false', so this dataset is treated as not_applicable");
                }
            }
            else if (status == DatasetStatus.NotApplicable)
            {
                map.Warning(map.MarkOf("status"), $"{expected.Id} applies to every municipality: explain in curation.notes why it is not applicable");
            }
        }

        return new DatasetRecord
        {
            Expected = expectedId,
            Status = status.Value,
            Holder = holder,
            LandingPage = landingPage,
            License = license,
            Documented = documented,
            Editions = editions,
            OtherSources = otherSources,
            Curation = curation,
            File = correctedId is null ? relativeFile : $"{relativeFile} {correctedId}",
        };
    }

    private static Edition? ParseEdition(YamlMap item, ExpectedDataset? expected)
    {
        var periodText = item.String("period", required: true);
        var status = item.Enum<DatasetStatus>("status") ?? DatasetStatus.Published;
        var distributions = new List<Distribution>();
        foreach (var distribution in item.MapList("distributions"))
        {
            var url = Url(distribution, "url", required: true);
            var format = DeclaredFormat(distribution);
            distribution.ReportUnknownKeys();
            if (url is not null)
            {
                distributions.Add(new Distribution(url, format));
            }
        }

        item.ReportUnknownKeys();
        if (periodText is null)
        {
            return null;
        }

        if (!Period.TryParse(periodText, out var period))
        {
            item.Error(item.MarkOf("period"), $"invalid period '{periodText}': use 2024, 2024-S1, 2024-Q3, 2024-11 or current");
            return null;
        }

        if (expected?.Frequency.ExpectedPeriodKind() is { } kind && kind != period.Kind)
        {
            item.Error(item.MarkOf("period"), $"{expected.Id} is {EnumText.ToSnake(expected.Frequency)}: periods must be of kind '{EnumText.ToSnake(kind)}'");
        }

        if (status is not (DatasetStatus.Published or DatasetStatus.Missing))
        {
            item.Error(item.MarkOf("status"), "an edition status can only be 'published' or 'missing'");
        }

        if (status == DatasetStatus.Missing && distributions.Count > 0)
        {
            item.Error(item.MarkOf("status"), "an edition marked 'missing' cannot have distributions");
        }

        if (status == DatasetStatus.Published && distributions.Count == 0)
        {
            item.Error(item.MarkOf("period"), "a published edition needs at least one distribution; mark it 'status: missing' otherwise");
        }

        return new Edition { Period = period, Status = status, Distributions = distributions };
    }

    private static string? DeclaredFormat(YamlMap map)
    {
        var format = map.String("declared_format");
        if (format is not null && !Formats.Declarable.Contains(format))
        {
            map.Warning(map.MarkOf("declared_format"), $"unknown format '{format}'; known: {string.Join(", ", Formats.Declarable.Order(StringComparer.Ordinal))}");
        }

        return format;
    }

    private static AreaRef? ParseArea(YamlMap? map, bool withCode)
    {
        if (map is null)
        {
            return null;
        }

        var istat = map.String("istat_code", required: true);
        var name = map.String("name", required: true);
        var code = withCode ? map.String("code") : null;
        map.ReportUnknownKeys();
        return istat is null || name is null ? null : new AreaRef(istat, name, code);
    }

    internal static string? Url(YamlMap map, string key, bool required = false)
    {
        var value = map.String(key, required);
        if (value is not null && !IsHttpUrl(value))
        {
            map.Error(map.MarkOf(key), $"'{value}' is not a valid http(s) URL");
            return null;
        }

        return value;
    }

    internal static bool IsHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private static void ExpectPrefix(Diagnostics diagnostics, string file, string folder, string code, string what)
    {
        if (!folder.StartsWith(code + "-", StringComparison.Ordinal))
        {
            diagnostics.Error(file, $"the {what} folder '{folder}' must start with '{code}-'");
        }
    }

    [GeneratedRegex("^[A-Z][0-9]{2}$")]
    private static partial Regex DatasetIdPattern();

    [GeneratedRegex("^[0-9]{6}$")]
    private static partial Regex IstatPattern();
}
