using ItalianOpenData.Model;

namespace ItalianOpenData.Loading;

/// <summary>The catalog, and the municipalities of the index with their dataset records.</summary>
public sealed class Repository
{
    public required string Root { get; init; }

    public required Catalog Catalog { get; init; }

    public required IReadOnlyList<MunicipalityEntry> Municipalities { get; init; }
}

public sealed class MunicipalityEntry
{
    public required Municipality Info { get; init; }

    /// <summary>Dataset records by catalog id.</summary>
    public required IReadOnlyDictionary<string, DatasetRecord> Datasets { get; init; }

    /// <summary>The same municipality with these records instead of its own.</summary>
    public MunicipalityEntry With(IEnumerable<DatasetRecord> records) =>
        new() { Info = Info, Datasets = records.ToDictionary(r => r.Expected, StringComparer.Ordinal) };
}

public static class RepoPaths
{
    public const string CatalogFile = "catalog/expected.yaml";
    public const string SiteDir = "site";

    /// <summary>The SQLite database: built, published on GitHub Releases, never committed.</summary>
    public const string DatabaseDir = "database";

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

    public static string Relative(string root, string path) =>
        Path.GetRelativePath(root, path).Replace('\\', '/');
}
