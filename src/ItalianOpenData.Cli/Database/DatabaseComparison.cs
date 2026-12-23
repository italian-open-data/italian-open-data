using System.Globalization;
using Microsoft.Data.Sqlite;

namespace ItalianOpenData.Database;

/// <summary>
/// Compares a database just built with the last one published: data that disappear all together are more likely our
/// mistake than the municipalities', and stop the publication (docs/STORAGE.md).
/// </summary>
public static class DatabaseComparison
{
    /// <summary>How much a table may shrink from one version to the next, in percent. A starting value.</summary>
    public const double MaxDropPercent = 5;

    private static readonly string[] Tables = ["record", "document", "link"];

    /// <summary>What went missing, in plain words; empty when nothing did.</summary>
    public static IReadOnlyList<string> Drops(string previous, string current)
    {
        using var before = DatabaseBuilder.Open(previous);
        using var after = DatabaseBuilder.Open(current);
        var (versionBefore, versionAfter) = (Version(before), Version(after));
        if (versionBefore != versionAfter)
        {
            return [$"the schema went from version {versionBefore} to {versionAfter}: the two cannot be compared, a person must look"];
        }

        if (DatabaseReader.Meta(after, IndexData.ExcerptKey) is not null)
        {
            return ["it is an excerpt, made to try something: only the whole index is published"];
        }

        var problems = new List<string>();
        var municipalities = Codes(after);
        var gone = Codes(before).Where(c => !municipalities.Contains(c)).Order(StringComparer.Ordinal).ToList();
        if (gone.Count > 0)
        {
            problems.Add($"{gone.Count} municipalities are missing: {string.Join(", ", gone.Take(10))}{(gone.Count > 10 ? "…" : "")}");
        }

        foreach (var table in Tables)
        {
            var (old, now) = (Count(before, table), Count(after, table));
            var drop = old == 0 ? 0 : 100.0 * (old - now) / old;
            if (drop > MaxDropPercent)
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture, $"{table} fell from {old} rows to {now} ({drop:0.0}% fewer; at most {MaxDropPercent:0.#}% is allowed)"));
            }
        }

        return problems;
    }

    private static HashSet<string> Codes(SqliteConnection connection)
    {
        using var command = new SqliteCommand("SELECT istat_code FROM municipality", connection);
        using var reader = command.ExecuteReader();
        var codes = new HashSet<string>(StringComparer.Ordinal);
        while (reader.Read())
        {
            codes.Add(reader.GetString(0));
        }

        return codes;
    }

    private static long Version(SqliteConnection connection)
    {
        using var command = new SqliteCommand("PRAGMA user_version", connection);
        return (long)command.ExecuteScalar()!;
    }

    private static long Count(SqliteConnection connection, string table)
    {
        using var command = new SqliteCommand($"SELECT count(*) FROM {table}", connection);
        return (long)command.ExecuteScalar()!;
    }
}
