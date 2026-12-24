using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using System.Xml;
using ItalianOpenData.Transit;
using ItalianOpenData.Util;

namespace ItalianOpenData.National;

/// <summary>
/// Reads which municipalities voted on a day, from a ZIP file of the Ministry of the Interior. What is inside changes at every
/// vote: text or Excel, one table or many, other names for the columns. Of every table only the municipality and the region are
/// looked at: never a candidate, never a vote.
/// </summary>
internal static partial class VoteFiles
{
    /// <summary>No table we open is larger than this once unpacked: the largest today is 25 MB.</summary>
    private const long MaxTable = 200 * 1024 * 1024;

    /// <summary>The names of the columns are in one of the first rows.</summary>
    private const int HeaderRows = 10;

    private static readonly string[] Places = ["COMUNE", "DESCCOMUNE", "COM"];
    private static readonly string[] Regions = ["REGIONE", "REG", "DESCREGIONE", "CIRC-REG"];

    public static IEnumerable<(string Name, string? Region)> Municipalities(byte[] file)
    {
        try
        {
            var found = new HashSet<(string, string?)>();
            using var zip = new ZipArchive(new MemoryStream(file, writable: false));
            var tables = zip.Entries.Where(e => IsExcel(e) || e.Name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) || e.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)).ToList();

            // The same municipalities are in the tables polling station by polling station, or candidate by candidate: much larger.
            var few = tables.Where(e => !Detail().IsMatch(e.Name)).ToList();
            foreach (var table in few.Count > 0 ? few : tables)
            {
                if (table.Length > MaxTable)
                {
                    throw new InvalidDataException($"'{table.Name}' is too large");
                }

                using var stream = table.Open();
                var content = new MemoryStream();
                stream.CopyTo(content);
                foreach (var place in IsExcel(table) ? Excel(content) : Text(content))
                {
                    found.Add(place);
                }
            }

            return found.Count > 0 ? found : throw new InvalidDataException("no table of the file has a column with the municipality");
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException($"an Excel file cannot be read: {ex.Message}", ex);
        }
    }

    private static bool IsExcel(ZipArchiveEntry entry) => entry.Name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<(string, string?)> Text(MemoryStream content)
    {
        content.Position = 0;
        var encoding = Utf8.IsValid(content.GetBuffer().AsSpan(0, (int)content.Length)) ? Encoding.UTF8 : Encoding.Latin1;
        var rows = new CsvRows(new StreamReader(content, encoding), ';');
        var (place, region) = (-1, -1);
        for (var i = 0; i < HeaderRows && place < 0 && rows.Read(); i++)
        {
            (place, region) = (First(Places, rows.Column), First(Regions, rows.Column));
        }

        while (place >= 0 && rows.Read())
        {
            if (rows[place].Length > 0)
            {
                yield return (rows[place].ToString(), region < 0 ? null : rows[region].ToString());
            }
        }
    }

    private static IEnumerable<(string, string?)> Excel(MemoryStream content)
    {
        content.Position = 0;
        var (place, region, seen) = (-1, -1, 0);
        foreach (var row in XlsxRows.Read(content))
        {
            if (row is null)
            {
                (place, region, seen) = (-1, -1, 0); // another sheet
            }
            else if (place >= 0)
            {
                if (Cell(row, place) is { Length: > 0 } name)
                {
                    yield return (name, Cell(row, region));
                }
            }
            else if (seen++ < HeaderRows)
            {
                (place, region) = (First(Places, Column), First(Regions, Column));
            }

            int Column(string name) => Array.FindIndex(row!, c => string.Equals(c?.Trim(), name, StringComparison.OrdinalIgnoreCase));
        }

        static string? Cell(string?[] row, int column) => column >= 0 && column < row.Length ? row[column]?.Trim() : null;
    }

    private static int First(string[] names, Func<string, int> column) => names.Select(column).FirstOrDefault(c => c >= 0, -1);

    [GeneratedRegex("pref|sez|candid", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Detail();
}
