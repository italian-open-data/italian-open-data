using ItalianOpenData.Discovery;
using ItalianOpenData.Model;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Loading;

/// <summary>
/// What people have checked: one file per municipality that has any, <c>corrections/071020.yaml</c>. The program never
/// writes them. A correction wins over what the program finds: it replaces the whole record of a dataset, or the single
/// fields of a municipality that it names (docs/STORAGE.md).
/// </summary>
public static class Corrections
{
    public const string Folder = "corrections";

    /// <summary>The municipalities with their corrections; every problem in the files goes to <paramref name="diagnostics"/>.</summary>
    /// <param name="partial">Only some municipalities are here on purpose: the corrections of the others are no mistake.</param>
    public static IReadOnlyList<MunicipalityEntry> Apply(string root, Catalog catalog, IReadOnlyList<MunicipalityEntry> municipalities, Diagnostics diagnostics, bool partial = false)
    {
        var folder = Path.Combine(root, Folder);
        if (!Directory.Exists(folder))
        {
            return municipalities;
        }

        var corrected = municipalities.ToList();
        foreach (var path in Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal))
        {
            var file = RepoPaths.Relative(root, path);
            if (!path.EndsWith(".yaml", StringComparison.Ordinal))
            {
                diagnostics.Warning(file, "only .yaml files are expected in the corrections folder");
                continue;
            }

            if (YamlMap.Load(path, file, diagnostics) is not { } map || map.String("istat_code", required: true) is not { } istat)
            {
                continue;
            }

            if (Path.GetFileNameWithoutExtension(path) != istat)
            {
                map.Error(map.MarkOf("istat_code"), $"the corrections of {istat} go in {Folder}/{istat}.yaml");
                continue;
            }

            var index = corrected.FindIndex(m => m.Info.IstatCode == istat);
            if (index < 0)
            {
                if (partial)
                {
                    continue;
                }

                map.Error(map.MarkOf("istat_code"), $"no municipality with ISTAT code {istat} is in the index");
                continue;
            }

            corrected[index] = Apply(map, file, catalog, corrected[index]);
        }

        return corrected;
    }

    /// <summary>
    /// The websites people have corrected, by ISTAT code: the survey opens these, not what IndicePA lists. Problems in the
    /// files are said where the corrections are applied.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Websites(string root)
    {
        var websites = new Dictionary<string, string>(StringComparer.Ordinal);
        var folder = Path.Combine(root, Folder);
        foreach (var path in Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.yaml") : [])
        {
            var unread = new Diagnostics();
            if (YamlMap.Load(path, RepoPaths.Relative(root, path), unread)?.Map("municipality") is { } fields && fields.Has("website") && RepositoryLoader.Url(fields, "website") is { } website)
            {
                websites[Path.GetFileNameWithoutExtension(path)] = website;
            }
        }

        return websites;
    }

    /// <summary>
    /// Every problem in the files that can be found without the database: whether the municipality is in the index is said
    /// when they are applied. Returns how many municipalities and how many records are corrected.
    /// </summary>
    public static (int Municipalities, int Records) Check(string root, Catalog catalog, Diagnostics diagnostics)
    {
        var folder = Path.Combine(root, Folder);
        var codes = Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.yaml").Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.Ordinal) : Enumerable.Empty<string>();
        var unknown = new AreaRef(string.Empty, string.Empty, null);
        var blank = codes.Select(code => new MunicipalityEntry
        {
            Info = new Municipality { IstatCode = code, Name = code, Province = unknown, Region = unknown, SizeClass = SizeClass.Small },
            Datasets = new Dictionary<string, DatasetRecord>(),
        }).ToList();
        var corrected = Apply(root, catalog, blank, diagnostics);
        return (corrected.Count, corrected.Sum(m => m.Datasets.Count));
    }

    internal static MunicipalityEntry Apply(YamlMap map, string file, Catalog catalog, MunicipalityEntry entry)
    {
        var info = map.Map("municipality") is { } fields ? Correct(entry.Info, fields) : entry.Info;
        var datasets = new Dictionary<string, DatasetRecord>(entry.Datasets, StringComparer.Ordinal);
        if (map.Map("datasets") is { } records)
        {
            foreach (var id in records.Keys())
            {
                if (records.Map(id, required: true) is not { } record || RepositoryLoader.ParseDataset(record, file, info, catalog, id) is not { } parsed)
                {
                    continue;
                }

                // Unsigned, it could not be told from a proposal of the program, which the next reading may replace.
                if (parsed.Curation?.VerifiedBy is null or DiscoveryApplier.MachineCurator || parsed.Curation.VerifiedOn is null)
                {
                    record.Error(record.MarkOf("curation"), $"{id}: a correction needs who checked it and when (curation.verified_by, curation.verified_on)");
                    continue;
                }

                datasets[id] = parsed;
            }
        }

        map.ReportUnknownKeys();
        return new MunicipalityEntry { Info = info, Datasets = datasets };
    }

    /// <summary>A field that is not named keeps the value it had; one written as null is emptied.</summary>
    private static Municipality Correct(Municipality info, YamlMap fields)
    {
        var services = new Dictionary<string, bool?>(info.Services, StringComparer.Ordinal);
        foreach (var (name, value) in fields.BoolMap("services"))
        {
            services[name] = value;
        }

        var corrected = new Municipality
        {
            IstatCode = info.IstatCode,
            Name = fields.String("name") ?? info.Name,
            Province = info.Province,
            Region = info.Region,
            SizeClass = fields.Enum<SizeClass>("size_class") ?? info.SizeClass,
            Population = fields.Has("population") ? RepositoryLoader.ParsePopulation(fields) : info.Population,
            Website = Url("website", info.Website),
            TransparencySection = Url("transparency_section", info.TransparencySection),
            OpenDataPortal = Url("open_data_portal", info.OpenDataPortal),
            FederatedCatalogs = fields.Has("federated_catalogs") ? RepositoryLoader.ParseFederated(fields) : info.FederatedCatalogs,
            Services = services,
        };
        fields.ReportUnknownKeys();
        return corrected;

        string? Url(string key, string? current) => fields.Has(key) ? RepositoryLoader.Url(fields, key) : current;
    }
}
