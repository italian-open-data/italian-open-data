using ItalianOpenData.Model;

namespace ItalianOpenData.Loading;

/// <summary>Everything curated by people: the catalog and the municipalities with their dataset records.</summary>
public sealed class Repository
{
    public required string Root { get; init; }

    public required Catalog Catalog { get; init; }

    public required IReadOnlyList<MunicipalityEntry> Municipalities { get; init; }
}

public sealed class MunicipalityEntry
{
    public required Municipality Info { get; init; }

    /// <summary>Repository-relative path of the municipality folder, with forward slashes.</summary>
    public required string RelativeDirectory { get; init; }

    /// <summary>Dataset records by catalog id.</summary>
    public required IReadOnlyDictionary<string, DatasetRecord> Datasets { get; init; }

    /// <summary>The same municipality with these records instead of its own.</summary>
    public MunicipalityEntry With(IEnumerable<DatasetRecord> records) =>
        new() { Info = Info, RelativeDirectory = RelativeDirectory, Datasets = records.ToDictionary(r => r.Expected, StringComparer.Ordinal) };
}

public static class RepoPaths
{
    public const string CatalogFile = "catalog/expected.yaml";
    public const string TerritoriesDir = "territories";
    public const string ObservationsDir = "observations";
    /// <summary>Read and written as parts in state/latest/ (see JsonShards); the single file is the old form.</summary>
    public const string StateFile = "state/latest.json";

    /// <summary>Read and written as parts in scores/latest/, one per province; the single file is the old form.</summary>
    public const string ScoresLatestFile = "scores/latest.json";

    /// <summary>The old single history file, split into scores/history/ (one file per day) at the first run.</summary>
    public const string ScoresHistoryFile = "scores/history.csv";
    public const string ScoresHistoryDir = "scores/history";
    public const string SiteDir = "site";

    /// <summary>The SQLite database: built, published on GitHub Releases, never committed.</summary>
    public const string DatabaseDir = "database";
    public const string MunicipalityFile = "municipality.yaml";
    public const string DatasetsDir = "datasets";

    /// <summary>Walks up from <paramref name="start"/> looking for the folder that contains the catalog.</summary>
    public static string? FindRoot(string start)
    {
        for (var dir = new DirectoryInfo(Path.GetFullPath(start)); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, CatalogFile)))
            {
                return dir.FullName;
            }
        }

        return null;
    }

    /// <summary>The folder of a municipality in the files of the repository: it follows from codes and names.</summary>
    public static string MunicipalityFolder(string istatCode, string name, AreaRef province, AreaRef region) =>
        $"{TerritoriesDir}/{region.IstatCode}-{Slugs.OfArea(region.Name)}/{province.IstatCode}-{Slugs.OfArea(province.Name)}/{istatCode}-{Slugs.Of(name)}";

    public static string Relative(string root, string path) =>
        Path.GetRelativePath(root, path).Replace('\\', '/');
}
