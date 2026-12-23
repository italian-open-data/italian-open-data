using System.Globalization;
using System.Text;
using System.Text.Json;
using ItalianOpenData.Loading;
using ItalianOpenData.Util;

namespace ItalianOpenData.Scoring;

/// <summary>Reads the scores of the files of the repository, from before the database.</summary>
public static class ScoreFiles
{
    public static ScoresFile? ReadLatest(string root)
    {
        var parts = JsonShards.Read(Path.Combine(root, RepoPaths.ScoresLatestFile), AppJsonContext.Default.ScoresFile);
        if (parts.Count == 0)
        {
            return null;
        }

        var newest = parts.MaxBy(p => p.GeneratedAt)!;
        return new ScoresFile
        {
            MethodVersion = newest.MethodVersion,
            CatalogVersion = newest.CatalogVersion,
            GeneratedAt = newest.GeneratedAt,
            ReferenceDate = newest.ReferenceDate,
            LinksCheckedAt = parts.Max(p => p.LinksCheckedAt),
            Municipalities = parts.SelectMany(p => p.Municipalities).OrderBy(m => m.IstatCode, StringComparer.Ordinal).ToList(),
        };
    }

    /// <summary>Every day of the history, oldest first.</summary>
    public static IReadOnlyList<string> HistoryFiles(string root)
    {
        var folder = Path.Combine(root, RepoPaths.ScoresHistoryDir);
        return Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.csv").Order(StringComparer.Ordinal).ToList() : [];
    }
}
