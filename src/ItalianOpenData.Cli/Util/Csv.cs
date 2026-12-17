using System.Text;

namespace ItalianOpenData.Util;

/// <summary>Minimal RFC 4180 CSV reading and writing, without reflection.</summary>
public static class Csv
{
    public static string Line(IEnumerable<string?> fields) => string.Join(',', fields.Select(Escape));

    public static string Escape(string? field)
    {
        if (string.IsNullOrEmpty(field))
        {
            return "";
        }

        return field.IndexOfAny([',', '"', '\n', '\r']) >= 0
            ? "\"" + field.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : field;
    }

    /// <summary>Appends rows to a CSV file, writing the header first if the file does not exist yet.</summary>
    public static void Append(string path, IReadOnlyList<string> header, IEnumerable<IEnumerable<string?>> rows)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var exists = File.Exists(path) && new FileInfo(path).Length > 0;
        var builder = new StringBuilder();
        if (!exists)
        {
            builder.Append(Line(header)).Append('\n');
        }

        foreach (var row in rows)
        {
            builder.Append(Line(row)).Append('\n');
        }

        File.AppendAllText(path, builder.ToString(), new UTF8Encoding(false));
    }

    /// <summary>Parses CSV text into rows of fields (quoted fields may span lines).</summary>
    public static List<string[]> Parse(string text, char separator = ',')
    {
        var rows = new List<string[]>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        quoted = false;
                    }
                }
                else
                {
                    field.Append(c);
                }

                continue;
            }

            switch (c)
            {
                case '"':
                    quoted = true;
                    break;
                case var s when s == separator:
                    fields.Add(field.ToString());
                    field.Clear();
                    break;
                case '\r':
                    break;
                case '\n':
                    fields.Add(field.ToString());
                    field.Clear();
                    rows.Add([.. fields]);
                    fields.Clear();
                    break;
                default:
                    field.Append(c);
                    break;
            }
        }

        if (field.Length > 0 || fields.Count > 0)
        {
            fields.Add(field.ToString());
            rows.Add([.. fields]);
        }

        return rows;
    }
}
