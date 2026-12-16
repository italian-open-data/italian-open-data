namespace ItalianOpenData.Model;

/// <summary>How reusable a file format is. Drives the "format" component of the score.</summary>
public enum FormatClass
{
    None,

    /// <summary>A scanned PDF or a picture: the data cannot be extracted without OCR.</summary>
    Image,

    /// <summary>A document meant for people: PDF with text, web page, word processor file.</summary>
    Document,

    /// <summary>A spreadsheet: reusable, but often with merged cells, notes and multiple tables.</summary>
    Spreadsheet,

    /// <summary>An open, machine-readable data format.</summary>
    MachineReadable,
}

public static class Formats
{
    /// <summary>Formats that may be declared in dataset records.</summary>
    public static readonly IReadOnlySet<string> Declarable = new HashSet<string>(StringComparer.Ordinal)
    {
        "CSV", "JSON", "GEOJSON", "XML", "RDF", "ICS", "GTFS", "GTFS-RT", "SHP", "KML", "API",
        "XLSX", "XLS", "ODS",
        "PDF", "HTML", "DOCX", "DOC", "ODT", "ZIP",
    };

    /// <summary>Licenses recognised as open. Others are allowed but do not get the license points.</summary>
    public static readonly IReadOnlySet<string> OpenLicenses = new HashSet<string>(StringComparer.Ordinal)
    {
        "CC-BY-4.0", "CC-BY-SA-4.0", "CC0-1.0", "CC-BY-3.0", "CC-BY-3.0-IT", "CC-BY-SA-3.0",
        "IODL-2.0", "IODL-1.0", "ODbL-1.0", "ODC-By-1.0", "PDDL-1.0",
    };

    /// <summary>Classifies a format detected by the content inspector.</summary>
    public static FormatClass Classify(string? detectedFormat) => detectedFormat switch
    {
        "CSV" or "JSON" or "GEOJSON" or "XML" or "ICS" or "GTFS" or "GTFS-RT" or "SHP" or "KML" or "ZIP-DATA" => FormatClass.MachineReadable,
        "XLSX" or "XLS" or "ODS" => FormatClass.Spreadsheet,
        "PDF-TEXT" or "PDF" or "HTML" or "DOCX" or "ODT" or "OLE2" or "TEXT" or "ZIP" or "PPTX" => FormatClass.Document,
        "PDF-IMAGE" or "IMAGE" => FormatClass.Image,
        _ => FormatClass.None,
    };

    public static int Points(FormatClass formatClass) => formatClass switch
    {
        FormatClass.MachineReadable => 25,
        FormatClass.Spreadsheet => 18,
        FormatClass.Document => 8,
        FormatClass.Image => 2,
        _ => 0,
    };
}
