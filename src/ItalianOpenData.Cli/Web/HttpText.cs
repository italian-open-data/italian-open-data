using System.Text;

namespace ItalianOpenData.Web;

/// <summary>
/// Text of an HTTP response, whatever charset the server declares. HttpContent.ReadAsStringAsync throws on a
/// charset .NET does not carry (windows-1252, common on municipal servers), which once stopped a whole survey.
/// </summary>
public static class HttpText
{
    public static Encoding EncodingOf(string? charset)
    {
        charset = charset?.Trim().Trim('"', '\'');
        if (string.IsNullOrEmpty(charset))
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
}
