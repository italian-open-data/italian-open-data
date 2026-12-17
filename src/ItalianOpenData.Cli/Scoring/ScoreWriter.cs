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
    /// Writes the scores, unless only the time would change: a run that read nothing new leaves the file, and the
    /// pages built from it, as they were (no commit). Scores keeps the earlier time in that case.
    /// </summary>
    public static bool WriteLatest(string root, ScoresFile scores)
    {
        var path = Path.Combine(root, RepoPaths.ScoresLatestFile);
        if (ReadLatest(root) is { } previous)
        {
            var generatedAt = scores.GeneratedAt;
            scores.GeneratedAt = previous.GeneratedAt;
            if (JsonSerializer.Serialize(scores, AppJsonContext.Default.ScoresFile) == JsonSerializer.Serialize(previous, AppJsonContext.Default.ScoresFile))
            {
                return false;
            }

            scores.GeneratedAt = generatedAt;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(scores, AppJsonContext.Default.ScoresFile) + "\n", new UTF8Encoding(false));
        return true;
    }

    public static ScoresFile? ReadLatest(string root)
    {
        var path = Path.Combine(root, RepoPaths.ScoresLatestFile);
        if (!File.Exists(path))
        {
            return null;
        }

        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize(stream, AppJsonContext.Default.ScoresFile);
    }

    /// <summary>
    /// scores/history.csv, in long format (one metric per row) so that new metrics or categories never
    /// break the file. A second run on the same day replaces that day's rows.
    /// </summary>
    public static void AppendHistory(string root, ScoresFile scores)
    {
        var path = Path.Combine(root, RepoPaths.ScoresHistoryFile);
        var date = scores.ReferenceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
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
