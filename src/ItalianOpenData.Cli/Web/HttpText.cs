using System.Text;

namespace ItalianOpenData.Web;

/// <summary>
/// Text of an HTTP response, whatever charset the server declares. HttpContent.ReadAsStringAsync throws on a
/// charset .NET does not carry (windows-1252, common on municipal servers), which once stopped a whole survey.
/// </summary>
public static class HttpText
{
    /// <summary>
    /// A response that could not be read to the end: a body cut off mid-way (IOException) or a compressed body that
    /// does not decompress (zlib, brotli). A problem of that response, like a network error, never of the run.
    /// </summary>
    public static bool IsUnreadable(Exception ex) => ex is IOException or InvalidDataException;

    public static string Unreadable(Exception ex) => $"the response could not be read (damaged or cut off): {ex.Message}";

    public static Encoding EncodingOf(string? charset)
    {
        charset = charset?.Trim().Trim('"', '\'');
        // UTF-32 does not exist on the web (browsers ignore the label): a server that declares it sends UTF-8.
        if (string.IsNullOrEmpty(charset) || charset.StartsWith("utf-32", StringComparison.OrdinalIgnoreCase))
        {
            return Encoding.UTF8;
        }

        try
        {
            return Encoding.GetEncoding(charset);
        }
        catch (ArgumentException)
        {
            // Windows-1252 and the ISO-8859 family: Latin-1 reads their letters; anything else as UTF-8.
            return charset.Contains("1252", StringComparison.Ordinal) || charset.Contains("8859", StringComparison.Ordinal) || charset.Contains("latin", StringComparison.OrdinalIgnoreCase)
                ? Encoding.Latin1
                : Encoding.UTF8;
        }
    }

    public static async Task<string> ReadAsync(HttpContent content, CancellationToken cancellationToken)
    {
        var bytes = await content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        return EncodingOf(content.Headers.ContentType?.CharSet).GetString(bytes);
    }

    /// <summary>
    /// The format of a file served in the place of a page, from its declared type; null for anything that may be text
    /// (some servers send CSV as Excel or as an unknown type).
    /// </summary>
    public static string? FileFormat(string? mediaType) => mediaType?.ToLowerInvariant() switch
    {
        "application/pdf" => "PDF",
        "application/zip" or "application/x-zip-compressed" => "ZIP",
        "application/pkcs7-mime" or "application/x-pkcs7-mime" => "P7M",
        "application/msword" => "DOC",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document" => "DOCX",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" => "XLSX",
        "application/vnd.oasis.opendocument.text" => "ODT",
        "application/vnd.oasis.opendocument.spreadsheet" => "ODS",
        _ => null,
    };
}
