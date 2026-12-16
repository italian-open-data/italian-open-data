using System.IO.Compression;
using System.Text;
using ItalianOpenData.Checks;

namespace ItalianOpenData.Tests;

public class ContentInspectorTests
{
    private static Inspection Inspect(string text, string? declared = null) =>
        ContentInspector.Inspect(Encoding.UTF8.GetBytes(text), declared, null);

    [Theory]
    [InlineData("anno;importo;voce\n2024;100;spesa\n2025;200;entrata\n")]
    [InlineData("a,b,c\n1,2,3\n4,\"5,5\",6\n")]
    [InlineData("a\tb\n1\t2\n")]
    public void Recognises_csv_with_any_common_delimiter(string text) =>
        Assert.Equal("CSV", Inspect(text).DetectedFormat);

    [Fact]
    public void Prose_is_not_csv() =>
        Assert.Equal("TEXT", Inspect("This is a sentence, with a comma.\nAnother line without one\nAnd a third, here, with two.\n").DetectedFormat);

    [Fact]
    public void Recognises_json_and_geojson()
    {
        Assert.Equal("JSON", Inspect("[{\"a\":1}]").DetectedFormat);
        Assert.Equal("GEOJSON", Inspect("{\"type\":\"FeatureCollection\",\"features\":[]}").DetectedFormat);
    }

    [Fact]
    public void Invalid_json_declared_as_json_is_corrupted()
    {
        var result = Inspect("{\"a\": ", "JSON");
        Assert.True(result.IsCorrupted);
        Assert.Equal("invalid_json", result.Problem);
    }

    [Fact]
    public void Html_served_in_place_of_a_file_is_flagged()
    {
        var result = Inspect("<!DOCTYPE html><html><body>Pagina non trovata</body></html>", "CSV");
        Assert.Equal("HTML", result.DetectedFormat);
        Assert.Equal("html_instead_of_file", result.Problem);
    }

    [Fact]
    public void Html_declared_as_html_is_fine() =>
        Assert.False(Inspect("<html><body><table></table></body></html>", "HTML").IsCorrupted);

    [Fact]
    public void Recognises_xml_and_calendar()
    {
        Assert.Equal("XML", Inspect("<?xml version=\"1.0\"?><root/>").DetectedFormat);
        Assert.Equal("ICS", Inspect("BEGIN:VCALENDAR\nVERSION:2.0\nEND:VCALENDAR\n").DetectedFormat);
    }

    [Fact]
    public void Empty_file_is_corrupted() =>
        Assert.Equal("empty_file", ContentInspector.Inspect([], "CSV", null).Problem);

    [Fact]
    public void Pdf_with_fonts_has_text() =>
        Assert.Equal("PDF-TEXT", Inspect("%PDF-1.4\n1 0 obj << /Type /Font /Subtype /Type1 >> endobj\n%%EOF").DetectedFormat);

    [Fact]
    public void Pdf_without_fonts_is_a_scan() =>
        Assert.Equal("PDF-IMAGE", Inspect("%PDF-1.4\n1 0 obj << /Type /XObject /Subtype /Image >> endobj\n%%EOF").DetectedFormat);

    [Fact]
    public void Fonts_hidden_in_compressed_object_streams_are_found()
    {
        var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write("<< /Type /Font /Subtype /TrueType >>"u8);
        }

        var pdf = new MemoryStream();
        pdf.Write("%PDF-1.5\n5 0 obj << /Type /ObjStm /N 1 /First 4 /Filter /FlateDecode >>\nstream\n"u8);
        pdf.Write(compressed.ToArray());
        pdf.Write("\nendstream\nendobj\n%%EOF"u8);

        Assert.Equal("PDF-TEXT", ContentInspector.Inspect(pdf.ToArray(), "PDF", null).DetectedFormat);
    }

    [Theory]
    [InlineData(new[] { "[Content_Types].xml", "xl/workbook.xml" }, "XLSX")]
    [InlineData(new[] { "[Content_Types].xml", "word/document.xml" }, "DOCX")]
    [InlineData(new[] { "agency.txt", "stops.txt", "routes.txt", "trips.txt", "stop_times.txt" }, "GTFS")]
    [InlineData(new[] { "data/bilancio.csv" }, "ZIP-DATA")]
    [InlineData(new[] { "comuni.shp", "comuni.dbf" }, "SHP")]
    [InlineData(new[] { "relazione.pdf" }, "ZIP")]
    public void Looks_inside_zip_archives(string[] entries, string expected)
    {
        var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in entries)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write("x");
            }
        }

        Assert.Equal(expected, ContentInspector.Inspect(buffer.ToArray(), null, null).DetectedFormat);
    }

    [Fact]
    public void Recognises_open_document_spreadsheets()
    {
        var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var writer = new StreamWriter(zip.CreateEntry("mimetype").Open()))
            {
                writer.Write("application/vnd.oasis.opendocument.spreadsheet");
            }

            using (var writer = new StreamWriter(zip.CreateEntry("content.xml").Open()))
            {
                writer.Write("<x/>");
            }
        }

        Assert.Equal("ODS", ContentInspector.Inspect(buffer.ToArray(), null, null).DetectedFormat);
    }

    [Fact]
    public void Truncated_zip_is_corrupted()
    {
        byte[] data = [0x50, 0x4B, 0x03, 0x04, 1, 2, 3, 4, 5, 6, 7, 8];
        Assert.Equal("unreadable_zip", ContentInspector.Inspect(data, "ZIP", null).Problem);
    }

    [Fact]
    public void Legacy_excel_is_told_apart_by_declaration()
    {
        byte[] ole = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0];
        Assert.Equal("XLS", ContentInspector.Inspect(ole, "XLS", null).DetectedFormat);
        Assert.Equal("OLE2", ContentInspector.Inspect(ole, "DOC", null).DetectedFormat);
    }

    [Fact]
    public void Recognises_images_and_binary_feeds()
    {
        Assert.Equal("IMAGE", ContentInspector.Inspect([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A], null, null).DetectedFormat);
        byte[] protobuf = [0x0A, 0x00, 0x12, 0x00, 0x00, 0x01, 0x02];
        Assert.Equal("GTFS-RT", ContentInspector.Inspect(protobuf, "GTFS-RT", null).DetectedFormat);
        Assert.Equal("BINARY", ContentInspector.Inspect(protobuf, null, null).DetectedFormat);
    }
}
