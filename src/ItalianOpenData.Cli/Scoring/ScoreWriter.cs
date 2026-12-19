using System.Globalization;
using System.Text;
using System.Text.Json;
using ItalianOpenData.Loading;
using ItalianOpenData.Util;

namespace ItalianOpenData.Scoring;

public static class ScoreWriter
{
    public static readonly IReadOnlyList<string> HistoryHeader = ["date", "istat_code", "method_version", "metric", "value"];

    /// <summary>
    /// Writes the scores, one file per province (scores/latest/072.json…). A province whose scores would differ only
    /// by the time is left as it was, so a run that read nothing new changes no file and no page built from it (no
    /// commit); Scores then keeps the earlier time.
    /// </summary>
    public static bool WriteLatest(string root, ScoresFile scores)
    {
        var path = Path.Combine(root, RepoPaths.ScoresLatestFile);
        var previous = ReadLatest(root);
        var changed = JsonShards.Write(path, Parts(scores), AppJsonContext.Default.ScoresFile, (s => s.GeneratedAt, (s, t) => s.GeneratedAt = t!.Value));
        if (!changed && previous is not null)
        {
            scores.GeneratedAt = previous.GeneratedAt;
        }

        return changed;
    }

    /// <summary>The scores split by province (the first three digits of the ISTAT code), each with the file's header.</summary>
    public static IEnumerable<KeyValuePair<string, ScoresFile>> Parts(ScoresFile scores) =>
        scores.Municipalities
            .GroupBy(m => m.IstatCode[..3], StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => KeyValuePair.Create(g.Key, new ScoresFile
            {
                MethodVersion = scores.MethodVersion,
                CatalogVersion = scores.CatalogVersion,
                GeneratedAt = scores.GeneratedAt,
                ReferenceDate = scores.ReferenceDate,
                LinksCheckedAt = scores.LinksCheckedAt,
                Municipalities = g.OrderBy(m => m.IstatCode, StringComparer.Ordinal).ToList(),
            }));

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

    /// <summary>
    /// The score history, one file per day (scores/history/2026-12-19.csv), in long format (one metric per row) so
    /// that new metrics or categories never break a file. A second run on the same day replaces that day's rows.
    /// The old single file, scores/history.csv, is split into days the first time.
    /// </summary>
    public static void AppendHistory(string root, ScoresFile scores)
    {
        SplitLegacyHistory(root);
        var date = scores.ReferenceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var path = HistoryFile(root, date);
        var rows = new List<string[]>();
        if (File.Exists(path))
        {
            rows = Csv.Parse(File.ReadAllText(path)).Skip(1)
                .Where(r => r.Length >= 3 && !(r[0] == date && r[2] == scores.MethodVersion))
                .ToList();
        }

        foreach (var m in scores.Municipalities)
        {
            void Add(string metric, double? value)
            {
                if (value is not null)
                {
                    rows.Add([date, m.IstatCode, scores.MethodVersion, metric, value.Value.ToString("0.0", CultureInfo.InvariantCulture)]);
                }
            }

            Add("publication_index", m.PublicationIndex);
            Add("coverage_index", m.CoverageIndex);
            Add("census_progress", m.CensusProgress);
            Add("links_working_pct", m.LinksTotal == 0 ? null : Scorer.Round(100.0 * m.LinksWorking / m.LinksTotal));
            foreach (var (category, value) in m.Categories)
            {
                Add($"category_{category}", value);
            }
        }

        WriteHistory(path, rows);
    }

    public static string HistoryFile(string root, string date) => Path.Combine(root, RepoPaths.ScoresHistoryDir, date + ".csv");

    /// <summary>Every day of the history, oldest first.</summary>
    public static IReadOnlyList<string> HistoryFiles(string root)
    {
        var folder = Path.Combine(root, RepoPaths.ScoresHistoryDir);
        return Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.csv").Order(StringComparer.Ordinal).ToList() : [];
    }

    private static void SplitLegacyHistory(string root)
    {
        var legacy = Path.Combine(root, RepoPaths.ScoresHistoryFile);
        if (!File.Exists(legacy))
        {
            return;
        }

        foreach (var day in Csv.Parse(File.ReadAllText(legacy)).Skip(1).Where(r => r.Length >= 5).GroupBy(r => r[0], StringComparer.Ordinal))
        {
            var path = HistoryFile(root, day.Key);
            var rows = File.Exists(path) ? Csv.Parse(File.ReadAllText(path)).Skip(1).ToList() : [];
            rows.AddRange(day);
            WriteHistory(path, rows);
        }

        File.Delete(legacy);
    }

    private static void WriteHistory(string path, IEnumerable<string[]> rows)
    {
        var builder = new StringBuilder();
        builder.Append(Csv.Line(HistoryHeader)).Append('\n');
        foreach (var row in rows)
        {
            builder.Append(Csv.Line(row)).Append('\n');
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
    }
}
