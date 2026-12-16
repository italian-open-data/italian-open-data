using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace ItalianOpenData.Checks;

/// <summary>What the content of a downloaded file really is, regardless of its extension or declared format.</summary>
public sealed record Inspection(string DetectedFormat, string? Problem)
{
    public bool IsCorrupted => Problem is not null;
}

/// <summary>
/// Recognises file formats from their content ("magic bytes" and structure), detects files that are
/// broken, and pages served with status 200 in place of the expected file.
/// </summary>
public static class ContentInspector
{
    private const int TextSampleBytes = 64 * 1024;

    private static readonly byte[] PdfMagic = "%PDF-"u8.ToArray();
    private static readonly byte[] ZipMagic = [0x50, 0x4B, 0x03, 0x04];
    private static readonly byte[] EmptyZipMagic = [0x50, 0x4B, 0x05, 0x06];
    private static readonly byte[] Ole2Magic = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
    private static readonly byte[] FontToken = "/Font"u8.ToArray();
    private static readonly byte[] ObjStmToken = "/ObjStm"u8.ToArray();
    private static readonly byte[] StreamToken = "stream"u8.ToArray();
    private static readonly byte[] EndStreamToken = "endstream"u8.ToArray();

    public static Inspection Inspect(ReadOnlySpan<byte> data, string? declaredFormat, string? contentType)
    {
        var result = InspectContent(data, declaredFormat, contentType);

        // A web page where a file was expected: usually an error or login page served with status 200.
        if (result.DetectedFormat == "HTML" && declaredFormat is not null and not ("HTML" or "API"))
        {
            return result with { Problem = "html_instead_of_file" };
        }

        return result;
    }

    private static Inspection InspectContent(ReadOnlySpan<byte> data, string? declaredFormat, string? contentType)
    {
        if (data.IsEmpty)
        {
            return new Inspection("EMPTY", "empty_file");
        }

        if (data.StartsWith(PdfMagic))
        {
            return new Inspection(InspectPdf(data), null);
        }

        if (data.StartsWith(ZipMagic) || data.StartsWith(EmptyZipMagic))
        {
            return InspectZip(data.ToArray());
        }

        if (data.StartsWith(Ole2Magic))
        {
            // Legacy Office container: .xls or .doc. Trust the declaration to tell them apart.
            var spreadsheet = declaredFormat == "XLS" || (contentType?.Contains("excel", StringComparison.OrdinalIgnoreCase) ?? false);
            return new Inspection(spreadsheet ? "XLS" : "OLE2", null);
        }

        if (IsImage(data))
        {
            return new Inspection("IMAGE", null);
        }

        var sample = data[..Math.Min(data.Length, TextSampleBytes)];
        if (LooksLikeText(sample))
        {
            return InspectText(data, sample, declaredFormat);
        }

        if (declaredFormat == "GTFS-RT")
        {
            return new Inspection("GTFS-RT", null);
        }

        return new Inspection("BINARY", null);
    }

    /// <summary>
    /// A PDF that contains no font contains no text: it is a scan or a picture. Fonts may be hidden
    /// inside compressed object streams (PDF 1.5+), so those are inflated and searched too.
    /// </summary>
    internal static string InspectPdf(ReadOnlySpan<byte> data)
    {
        if (data.IndexOf(FontToken) >= 0)
        {
            return "PDF-TEXT";
        }

        if (data.IndexOf(ObjStmToken) < 0)
        {
            return "PDF-IMAGE";
        }

        var unreadable = false;
        var position = 0;
        while (true)
        {
            var found = data[position..].IndexOf(ObjStmToken);
            if (found < 0)
            {
                break;
            }

            var objectStart = position + found;
            var streamOffset = data[objectStart..].IndexOf(StreamToken);
            if (streamOffset < 0)
            {
                break;
            }

            var bodyStart = objectStart + streamOffset + StreamToken.Length;
            if (bodyStart < data.Length && data[bodyStart] == '\r')
            {
                bodyStart++;
            }

            if (bodyStart < data.Length && data[bodyStart] == '\n')
            {
                bodyStart++;
            }

            var endOffset = data[bodyStart..].IndexOf(EndStreamToken);
            if (endOffset < 0)
            {
                break;
            }

            var inflated = TryInflate(data.Slice(bodyStart, endOffset));
            if (inflated is null)
            {
                unreadable = true;
            }
            else if (inflated.AsSpan().IndexOf(FontToken) >= 0)
            {
                return "PDF-TEXT";
            }

            position = bodyStart + endOffset;
        }

        return unreadable ? "PDF" : "PDF-IMAGE";
    }

    private static byte[]? TryInflate(ReadOnlySpan<byte> compressed)
    {
        const int maxInflatedBytes = 64 * 1024 * 1024;
        try
        {
            using var input = new MemoryStream(compressed.ToArray());
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = zlib.Read(buffer, 0, buffer.Length)) > 0)
            {
                output.Write(buffer, 0, read);
                if (output.Length > maxInflatedBytes)
                {
                    return null;
                }
            }

            return output.ToArray();
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private static Inspection InspectZip(byte[] data)
    {
        try
        {
            using var archive = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read);
            var names = archive.Entries.Select(e => e.FullName).ToList();

            var mimetype = archive.GetEntry("mimetype");
            if (mimetype is not null)
            {
                using var reader = new StreamReader(mimetype.Open(), Encoding.ASCII);
                var type = reader.ReadToEnd().Trim();
                if (type == "application/vnd.oasis.opendocument.spreadsheet")
                {
                    return new Inspection("ODS", null);
                }

                if (type == "application/vnd.oasis.opendocument.text")
                {
                    return new Inspection("ODT", null);
                }
            }

            if (names.Contains("[Content_Types].xml"))
            {
                if (names.Any(n => n.StartsWith("xl/", StringComparison.Ordinal)))
                {
                    return new Inspection("XLSX", null);
                }

                if (names.Any(n => n.StartsWith("word/", StringComparison.Ordinal)))
                {
                    return new Inspection("DOCX", null);
                }

                if (names.Any(n => n.StartsWith("ppt/", StringComparison.Ordinal)))
                {
                    return new Inspection("PPTX", null);
                }
            }

            var fileNames = names.Select(n => n[(n.LastIndexOf('/') + 1)..].ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
            if (fileNames.Contains("stops.txt") && fileNames.Contains("routes.txt") && fileNames.Contains("trips.txt"))
            {
                return new Inspection("GTFS", null);
            }

            if (fileNames.Any(n => n.EndsWith(".shp", StringComparison.Ordinal)))
            {
                return new Inspection("SHP", null);
            }

            string[] dataExtensions = [".csv", ".json", ".geojson", ".xml", ".kml", ".gpkg", ".parquet"];
            if (fileNames.Any(n => dataExtensions.Any(e => n.EndsWith(e, StringComparison.Ordinal))))
            {
                return new Inspection("ZIP-DATA", null);
            }

            return new Inspection("ZIP", null);
        }
        catch (InvalidDataException)
        {
            return new Inspection("ZIP", "unreadable_zip");
        }
    }

    private static Inspection InspectText(ReadOnlySpan<byte> data, ReadOnlySpan<byte> sample, string? declaredFormat)
    {
        var text = DecodeSample(sample);
        var trimmed = text.TrimStart('﻿', ' ', '\t', '\r', '\n');

        if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
        {
            return InspectJson(data, declaredFormat);
        }

        if (trimmed.StartsWith('<'))
        {
            var head = trimmed[..Math.Min(trimmed.Length, 2048)].ToLowerInvariant();
            if (head.Contains("<!doctype html", StringComparison.Ordinal) || head.Contains("<html", StringComparison.Ordinal))
            {
                return new Inspection("HTML", null);
            }

            if (head.Contains("<kml", StringComparison.Ordinal))
            {
                return new Inspection("KML", null);
            }

            return new Inspection("XML", null);
        }

        if (trimmed.StartsWith("BEGIN:VCALENDAR", StringComparison.Ordinal))
        {
            return new Inspection("ICS", null);
        }

        return new Inspection(CsvSniffer.LooksLikeCsv(text) ? "CSV" : "TEXT", null);
    }

    private static Inspection InspectJson(ReadOnlySpan<byte> data, string? declaredFormat)
    {
        try
        {
            var bytes = data.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? data[3..] : data;
            var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            using var document = JsonDocument.ParseValue(ref reader);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("type", out var type) &&
                type.ValueKind == JsonValueKind.String &&
                type.GetString() is "FeatureCollection" or "Feature")
            {
                return new Inspection("GEOJSON", null);
            }

            return new Inspection("JSON", null);
        }
        catch (JsonException)
        {
            return declaredFormat is "JSON" or "GEOJSON"
                ? new Inspection("JSON", "invalid_json")
                : new Inspection("TEXT", null);
        }
    }

    private static string DecodeSample(ReadOnlySpan<byte> sample)
    {
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(sample);
        }
        catch (DecoderFallbackException)
        {
            // Not valid UTF-8 (or cut in the middle of a character): Latin-1 never fails and keeps ASCII intact.
            return Encoding.Latin1.GetString(sample);
        }
    }

    private static bool LooksLikeText(ReadOnlySpan<byte> sample)
    {
        var control = 0;
        foreach (var b in sample)
        {
            if (b == 0)
            {
                return false;
            }

            if (b < 0x20 && b is not (0x09 or 0x0A or 0x0D or 0x0C))
            {
                control++;
            }
        }

        return control <= sample.Length / 100;
    }

    private static bool IsImage(ReadOnlySpan<byte> data) =>
        data.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]) || // PNG
        data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) || // JPEG
        data.StartsWith("GIF8"u8) ||
        data.StartsWith((ReadOnlySpan<byte>)[0x49, 0x49, 0x2A, 0x00]) || // TIFF little-endian
        data.StartsWith((ReadOnlySpan<byte>)[0x4D, 0x4D, 0x00, 0x2A]); // TIFF big-endian
}
