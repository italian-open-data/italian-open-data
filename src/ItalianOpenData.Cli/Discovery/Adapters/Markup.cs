using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>The little HTML reading that the adapters of the smaller platforms share.</summary>
internal static partial class Markup
{
    internal sealed record Link(string Text, Uri Url, string Tag, int Index);

    /// <summary>The page without scripts, styles and comments.</summary>
    public static string Clean(string html) => ScriptRegex().Replace(html, " ");

    /// <summary>The part from the first <paramref name="from"/> to the next <paramref name="to"/> (or the end); empty without the first.</summary>
    public static string Between(string html, string from, string to)
    {
        var start = html.IndexOf(from, StringComparison.OrdinalIgnoreCase);
        if (start < 0)
        {
            return string.Empty;
        }

        var end = html.IndexOf(to, start, StringComparison.OrdinalIgnoreCase);
        return end < 0 ? html[start..] : html[start..end];
    }

    public static string Text(string html) =>
        SpaceRegex().Replace(WebUtility.HtmlDecode(TagRegex().Replace(html, " ")), " ").Trim();

    public static List<Link> Links(string html, Uri baseUrl)
    {
        var links = new List<Link>();
        foreach (Match a in LinkRegex().Matches(html))
        {
            var href = Punctuation(WebUtility.HtmlDecode(a.Groups["href"].Value)).Trim();
            if (href.Length > 0 && !href.StartsWith('#') && Uri.TryCreate(baseUrl, href, out var url) && url.Scheme is "http" or "https")
            {
                links.Add(new Link(Text(a.Groups["text"].Value), url, a.Groups["tag"].Value, a.Index));
            }
        }

        return links;
    }

    /// <summary>The rows of a table: cells as HTML, the first row being its header when made of &lt;th&gt;.</summary>
    public static (List<string> Header, List<List<string>> Rows) Table(string html)
    {
        var header = new List<string>();
        var rows = new List<List<string>>();
        foreach (Match row in RowRegex().Matches(html))
        {
            var cells = CellRegex().Matches(row.Groups[1].Value);
            if (cells.Count == 0)
            {
                continue;
            }

            if (header.Count == 0 && cells.All(c => c.Value.StartsWith("<th", StringComparison.OrdinalIgnoreCase)))
            {
                header = cells.Select(c => SectionNames.Normalize(Text(c.Groups[1].Value))).ToList();
                continue;
            }

            rows.Add(cells.Select(c => c.Groups[1].Value).ToList());
        }

        return (header, rows);
    }

    /// <summary>The tables of a page; the last one may be cut, when the page is longer than what is downloaded.</summary>
    public static IEnumerable<string> Tables(string html) => TableRegex().Matches(html).Select(m => m.Value);

    /// <summary>The first date of a text, as 08/07/2026 or 8/7/2026.</summary>
    public static DateOnly? Date(string text) =>
        DateRegex().Match(text) is { Success: true } m && DateOnly.TryParseExact(m.Value, "d/M/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    /// <summary>HTML 5 names for the punctuation of an address, which .NET does not decode ("&amp;sol;auletta&amp;sol;&amp;quest;voceamt&amp;equals;321").</summary>
    private static string Punctuation(string address) => !address.Contains("&sol;", StringComparison.Ordinal) ? address
        : address.Replace("&sol;", "/", StringComparison.Ordinal).Replace("&quest;", "?", StringComparison.Ordinal).Replace("&equals;", "=", StringComparison.Ordinal)
            .Replace("&colon;", ":", StringComparison.Ordinal).Replace("&period;", ".", StringComparison.Ordinal);

    /// <summary>The year a name carries, 0 without one: subpages are read latest first.</summary>
    public static int Year(string text) =>
        YearRegex().Matches(text).Select(m => int.Parse(m.Value, CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Max();

    /// <summary>
    /// Subpages in the order worth reading: those with no year first (they hold the current rows), then the latest years.
    /// </summary>
    public static List<Link> LatestFirst(IEnumerable<Link> links) =>
        links.DistinctBy(l => l.Url.AbsoluteUri).OrderByDescending(l => Year(l.Text) is > 0 and var y ? y : int.MaxValue).ToList();

    [GeneratedRegex(@"<(script|style)\b.*?</\1\s*>|<!--.*?-->", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ScriptRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRegex();

    [GeneratedRegex(@"(?<tag><a\b[^>]*?\bhref\s*=\s*[""'](?<href>[^""']*)[""'][^>]*>)(?<text>.*?)</a\s*>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"<table\b.*?(?:</table\s*>|$)", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex TableRegex();

    [GeneratedRegex(@"<tr\b[^>]*>(.*?)</tr\s*>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex RowRegex();

    [GeneratedRegex(@"<t[hd]\b[^>]*>(.*?)</t[hd]\s*>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex CellRegex();

    [GeneratedRegex(@"\b\d{1,2}/\d{1,2}/(?:19|20)\d{2}\b")]
    private static partial Regex DateRegex();

    [GeneratedRegex(@"(?<!\d)20[0-4]\d(?!\d)")]
    private static partial Regex YearRegex();
}
