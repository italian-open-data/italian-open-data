using System.IO.Compression;
using System.Xml;

namespace ItalianOpenData.Util;

/// <summary>
/// Reads the rows of an Excel file (.xlsx), sheet after sheet: only the values, as text. It is a ZIP file of XML: no library is
/// needed for this little.
/// </summary>
internal static class XlsxRows
{
    /// <summary>A sheet has 16,384 columns at most.</summary>
    private const int MaxColumns = 16_384;

    private static readonly XmlReaderSettings Settings = new() { DtdProcessing = DtdProcessing.Prohibit, IgnoreComments = true };

    /// <summary>Stops with <see cref="InvalidDataException"/> or <see cref="XmlException"/> when the file is not what it says.</summary>
    /// <returns>A row, with null for the empty cells; and null where a new sheet begins.</returns>
    public static IEnumerable<string?[]?> Read(Stream file)
    {
        using var zip = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
        var shared = zip.GetEntry("xl/sharedStrings.xml") is { } strings ? Shared(strings) : [];
        foreach (var sheet in zip.Entries.Where(e => e.FullName.StartsWith("xl/worksheets/", StringComparison.Ordinal) && e.Name.EndsWith(".xml", StringComparison.Ordinal)).OrderBy(e => e.FullName, StringComparer.Ordinal))
        {
            yield return null;
            using var stream = sheet.Open();
            using var xml = XmlReader.Create(stream, Settings);
            while (xml.Read())
            {
                if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "row")
                {
                    yield return Row(xml, shared);
                }
            }
        }
    }

    private static string?[] Row(XmlReader xml, List<string> shared)
    {
        var cells = new List<string?>();
        if (xml.IsEmptyElement)
        {
            return [];
        }

        while (xml.Read() && !(xml.NodeType == XmlNodeType.EndElement && xml.LocalName == "row"))
        {
            if (xml.NodeType != XmlNodeType.Element || xml.LocalName != "c")
            {
                continue;
            }

            var column = Column(xml.GetAttribute("r")) ?? cells.Count;
            var kind = xml.GetAttribute("t");
            var value = Text(xml, "c", element: kind == "inlineStr" ? "t" : "v");
            while (cells.Count <= column)
            {
                cells.Add(null);
            }

            cells[column] = kind != "s" ? value
                : int.TryParse(value, out var i) && i >= 0 && i < shared.Count ? shared[i]
                : throw new InvalidDataException("a cell of the Excel file has no text");
        }

        return [.. cells];
    }

    private static List<string> Shared(ZipArchiveEntry entry)
    {
        var all = new List<string>();
        using var stream = entry.Open();
        using var xml = XmlReader.Create(stream, Settings);
        while (xml.Read())
        {
            if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "si")
            {
                all.Add(Text(xml, "si", "t") ?? "");
            }
        }

        return all;
    }

    /// <summary>What is written in the elements with this name, up to the end of the one we are in.</summary>
    private static string? Text(XmlReader xml, string until, string element)
    {
        if (xml.IsEmptyElement)
        {
            return null;
        }

        string? text = null;
        var inside = false;
        while (xml.Read() && !(xml.NodeType == XmlNodeType.EndElement && xml.LocalName == until))
        {
            inside = xml.NodeType switch
            {
                XmlNodeType.Element => xml.LocalName == element && !xml.IsEmptyElement,
                XmlNodeType.EndElement => false,
                _ => inside,
            };
            if (inside && xml.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace)
            {
                text += xml.Value;
            }
        }

        return text;
    }

    /// <summary>"C12" is in column 2; null without a reference.</summary>
    private static int? Column(string? reference)
    {
        var column = 0;
        foreach (var c in reference ?? "")
        {
            if (c is < 'A' or > 'Z')
            {
                break;
            }

            column = (column * 26) + (c - 'A' + 1);
        }

        return column == 0 ? null : column <= MaxColumns ? column - 1 : throw new InvalidDataException($"the Excel file has a cell '{reference}'");
    }
}
