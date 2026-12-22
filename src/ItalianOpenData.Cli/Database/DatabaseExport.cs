using System.Globalization;
using System.Text;
using ItalianOpenData.Util;
using Microsoft.Data.Sqlite;

namespace ItalianOpenData.Database;

/// <summary>The CSV files for people who use a spreadsheet: three tables read from the database, one row per thing.</summary>
public static class DatabaseExport
{
    public static readonly IReadOnlyList<(string File, string Sql)> Files =
    [
        ("municipalities.csv", """
            SELECT m.istat_code, m.name, p.name AS province, r.name AS region, m.size_class, m.population, m.website,
                   v.transparency_url, v.transparency_platform, v.reason, v.surveyed_at,
                   s.publication_index, s.coverage_index, s.census_progress, s.links_total, s.links_working
            FROM municipality m
            JOIN province p ON p.istat_code = m.province_code
            JOIN region r ON r.istat_code = p.region_code
            LEFT JOIN survey v ON v.istat_code = m.istat_code
            LEFT JOIN municipality_score s ON s.istat_code = m.istat_code
            ORDER BY m.istat_code
            """),
        ("scores.csv", """
            SELECT s.istat_code, m.name AS municipality, s.dataset_id, d.title AS dataset, s.status, s.score,
                   s.expected_latest_period, s.latest_available_period, s.best_format, s.links_total, s.links_working
            FROM score s
            JOIN municipality m ON m.istat_code = s.istat_code
            JOIN dataset d ON d.id = s.dataset_id
            ORDER BY s.istat_code, s.dataset_id
            """),
        ("documents.csv", """
            SELECT p.istat_code, m.name AS municipality, p.dataset_id, p.period, p.title, p.published_on,
                   coalesce(f.name, p.title) AS file, f.format, u.url, l.outcome AS link, l.last_checked_at AS link_checked_at
            FROM publication p
            JOIN municipality m ON m.istat_code = p.istat_code
            JOIN document f ON f.publication_id = p.id
            JOIN url u ON u.id = f.url_id
            LEFT JOIN link l ON l.url_id = f.url_id
            ORDER BY p.id, f.position
            """),
    ];

    /// <summary>Writes the files in <paramref name="folder"/>; returns how many rows each has, header excluded.</summary>
    public static IReadOnlyDictionary<string, long> Write(string database, string folder)
    {
        Directory.CreateDirectory(folder);
        using var connection = DatabaseBuilder.Open(database);
        var written = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var (file, sql) in Files)
        {
            written[file] = Write(connection, sql, Path.Combine(folder, file));
        }

        return written;
    }

    private static long Write(SqliteConnection connection, string sql, string path)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        using var writer = new StreamWriter(path, append: false, new UTF8Encoding(false)) { NewLine = "\n" };
        var fields = new string?[reader.FieldCount];
        for (var i = 0; i < fields.Length; i++)
        {
            fields[i] = reader.GetName(i);
        }

        writer.WriteLine(Csv.Line(fields));
        var rows = 0L;
        while (reader.Read())
        {
            for (var i = 0; i < fields.Length; i++)
            {
                fields[i] = reader.IsDBNull(i) ? null : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture);
            }

            writer.WriteLine(Csv.Line(fields));
            rows++;
        }

        return rows;
    }
}
