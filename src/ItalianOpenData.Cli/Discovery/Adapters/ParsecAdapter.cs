using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// Parsec 3.26. One back end (trasparenza.parsec326.it, "pubblicazioni online") behind two front ends:
/// <list type="bullet">
/// <item>the Liferay portal, https://trasparenza.parsec326.it/it/web/&lt;comune&gt;/&lt;section&gt;, which lists
/// publications with their files (25 per page, newest first);</item>
/// <item>the municipality's own WordPress site, /amministrazione-trasparente/&lt;section&gt;/&lt;subsection&gt;/,
/// which lists all publications and loads each one's files on request from a script of the site.</item>
/// </list>
/// Only public pages are read, the same requests a visitor's browser makes. Files are served from
/// trasparenza.parsec326.it/repo/docs/&lt;cadastral code&gt;/&lt;section id&gt;/.
/// </summary>
public sealed partial class ParsecAdapter : ITransparencyAdapter
{
    public const string LiferayHost = "trasparenza.parsec326.it";

    public string PlatformId => "parsec326";

    public Uri Root(Uri transparencyUrl)
    {
        if (!IsLiferay(transparencyUrl))
        {
            return transparencyUrl;
        }

        // /en/web/celenza-valfortore/atti-generali → /it/web/celenza-valfortore/amministrazione-trasparente
        var match = LiferaySiteRegex().Match(transparencyUrl.AbsolutePath);
        return match.Success
            ? new Uri($"https://{LiferayHost}/it/web/{match.Groups[1].Value}/amministrazione-trasparente")
            : transparencyUrl;
    }

    public Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken) =>
        Task.FromResult(Read(sectionUrl, html));

    internal static SectionListing Read(Uri sectionUrl, string html)
    {
        if (html.Contains("elencoPubblicazioni", StringComparison.Ordinal))
        {
            return ReadLiferay(sectionUrl, html);
        }

        if (html.Contains("visualizzaDocumenti", StringComparison.Ordinal) || html.Contains("<strong>Titolo:</strong>", StringComparison.Ordinal))
        {
            return ReadWordPress(sectionUrl, html);
        }

        // A section with no publications at all still has the WordPress table or the Liferay portlet; a page with
        // neither is a different template (a text page, a link to another site…).
        var empty = html.Contains("id=\"atti\"", StringComparison.Ordinal) || html.Contains("pubblicazionionline", StringComparison.Ordinal);
        return new SectionListing { Url = sectionUrl, Recognised = empty };
    }

    public async Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken)
    {
        if (listing.State is null)
        {
            return; // Liferay: the files came with the listing.
        }

        foreach (var item in items)
        {
            if (item.DocumentsKey is null)
            {
                continue;
            }

            var parts = item.DocumentsKey.Split(',');
            var values = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["pubblicazioneId"] = parts[0],
                ["sezioneId"] = parts.Length > 1 ? parts[1] : string.Empty,
                ["urlCurriculum"] = string.Empty,
                ["urlDichiarazioneInsussistenzaConflittoInteressi"] = string.Empty,
            };
            var relative = Evaluate(listing.State, values);
            if (relative is null || !Uri.TryCreate(listing.Url, relative, out var url))
            {
                continue;
            }

            var page = await web.GetAsync(url, cancellationToken);
            if (page.Ok)
            {
                item.Documents.AddRange(DocumentLinks(page.Html!, url));
            }
        }
    }

    internal static bool IsLiferay(Uri url) => string.Equals(url.Host, LiferayHost, StringComparison.OrdinalIgnoreCase);

    // ---- WordPress front end ----

    private static SectionListing ReadWordPress(Uri sectionUrl, string html)
    {
        var items = new List<Publication>();
        foreach (Match row in RowRegex().Matches(html))
        {
            var cell = row.Value;
            var title = Field(cell, "Titolo");
            if (title is null)
            {
                continue;
            }

            var key = DocumentsCallRegex().Match(cell);
            items.Add(new Publication
            {
                Title = title,
                Content = Field(cell, "Contenuto"),
                PublishedOn = ItalianDate(Field(cell, "Data pubblicazione")),
                ModifiedOn = ItalianDate(Field(cell, "Data ultima modifica")),
                DocumentsKey = key.Success ? $"{key.Groups[1].Value},{key.Groups[2].Value}" : null,
            });
        }

        // The address of the script that lists a publication's files, as the page itself builds it.
        var call = DocumentsUrlRegex().Match(html);
        return new SectionListing
        {
            Url = sectionUrl,
            Recognised = true,
            Items = items,
            State = call.Success ? call.Groups[1].Value : null,
        };
    }

    private static string? Field(string row, string label)
    {
        var match = Regex.Match(row, $@"<strong>{Regex.Escape(label)}:</strong>(.*?)(?:<br\s*/?>|</td>|<div)", RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        if (!match.Success)
        {
            return null;
        }

        var text = Clean(match.Groups[1].Value);
        return text.Length == 0 ? null : text;
    }

    /// <summary>
    /// Evaluates the page's own JavaScript string expression ('a' + variable + 'b'…) with the given variables.
    /// Only literals and plain variable names are allowed: anything else gives null.
    /// </summary>
    internal static string? Evaluate(string expression, IReadOnlyDictionary<string, string> variables)
    {
        var sb = new StringBuilder();
        foreach (Match token in TokenRegex().Matches(expression))
        {
            if (token.Groups["literal"].Success)
            {
                sb.Append(token.Groups["literal"].Value);
            }
            else if (variables.TryGetValue(token.Groups["name"].Value, out var value))
            {
                sb.Append(Uri.EscapeDataString(value));
            }
            else
            {
                return null;
            }
        }

        return sb.Length == 0 ? null : sb.ToString();
    }

    private static IEnumerable<DiscoveredDocument> DocumentLinks(string html, Uri baseUrl)
    {
        foreach (var link in Survey.HtmlLinks.Anchors(html, baseUrl))
        {
            if (link.Url.AbsolutePath.Contains("/repo/docs/", StringComparison.Ordinal) || TitleParser.Format(link.Url.AbsolutePath) is not null)
            {
                var url = FileUrl(link.Url.AbsoluteUri);
                yield return new DiscoveredDocument(url, link.Text.Length > 0 ? link.Text : FileName(url), TitleParser.Format(url));
            }
        }
    }

    // ---- Liferay front end ----

    private static SectionListing ReadLiferay(Uri sectionUrl, string html)
    {
        var items = new List<Publication>();
        var rows = html.Split("<tr class=\" ui-datatable-", StringSplitOptions.None).Skip(1).ToList();
        foreach (var row in rows)
        {
            var cells = row.Split("<td class=\"tabella-cell\"", StringSplitOptions.None).Skip(1).Select(c => Clean(CellText(c))).ToList();
            if (cells.Count < 5 || cells[1].Length == 0)
            {
                continue;
            }

            var item = new Publication
            {
                Title = cells[1],
                Content = cells[2].Length == 0 ? null : cells[2],
                PublishedOn = ItalianDate(cells[3]),
                ModifiedOn = ItalianDate(cells[4]),
            };
            foreach (Match open in WindowOpenRegex().Matches(row))
            {
                var url = FileUrl(open.Groups[1].Value);
                item.Documents.Add(new DiscoveredDocument(url, FileName(url), TitleParser.Format(url)));
            }

            items.Add(item);
        }

        var paged = html.Contains("ui-paginator", StringComparison.Ordinal) && rows.Count >= 25;
        return new SectionListing
        {
            Url = sectionUrl,
            Recognised = true,
            Items = items,
            Note = paged ? "first page of the listing only (25 most recent publications)" : null,
        };
    }

    /// <summary>The text of a table cell: up to its closing tag.</summary>
    private static string CellText(string cell)
    {
        var start = cell.IndexOf('>');
        var end = cell.IndexOf("</td>", StringComparison.Ordinal);
        return start < 0 ? string.Empty : end > start ? cell[(start + 1)..end] : cell[(start + 1)..];
    }

    // ---- shared ----

    /// <summary>Files are linked as http://trasparenza.parsec326.it//repo/docs/…: https and a single slash.</summary>
    /// <summary>
    /// The address of a file in the Parsec repository as the server expects it: https, one slash, HTML entities
    /// decoded ("B&amp;amp;S" is "B&amp;S") and accented letters percent-encoded in Latin-1. The repository stores
    /// file names in ISO-8859-1: "tempestivit%E0" opens the file, "tempestivit%C3%A0" answers 404.
    /// </summary>
    internal static string FileUrl(string url)
    {
        var fixedUrl = WebUtility.HtmlDecode(url)
            .Replace("http://" + LiferayHost, "https://" + LiferayHost, StringComparison.OrdinalIgnoreCase)
            .Replace(LiferayHost + "//", LiferayHost + "/", StringComparison.OrdinalIgnoreCase);
        var docs = fixedUrl.IndexOf("/repo/docs/", StringComparison.OrdinalIgnoreCase);
        if (docs < 0)
        {
            return fixedUrl;
        }

        // Escapes already present are read as UTF-8 and written back in Latin-1; ASCII escapes (%2F, %3A) stay as they are.
        var path = EscapeRunRegex().Replace(fixedUrl[docs..], run =>
        {
            var bytes = Convert.FromHexString(run.Value.Replace("%", "", StringComparison.Ordinal));
            var text = new UTF8Encoding(false, false).GetString(bytes);
            return text.Any(c => c > 0x7F) ? Latin1Escape(text, escapeAscii: true) : run.Value;
        });
        return fixedUrl[..docs] + Latin1Escape(path, escapeAscii: false);
    }

    private static string Latin1Escape(string text, bool escapeAscii)
    {
        var b = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c > 0x7F && c <= 0xFF || escapeAscii && c <= 0x7F || c is ' ' or '"' or '<' or '>' or '#' or '?' or '`' or '{' or '}' or '|' or '^')
            {
                b.Append(CultureInfo.InvariantCulture, $"%{(int)c:X2}");
            }
            else if (c > 0xFF)
            {
                foreach (var octet in Encoding.UTF8.GetBytes(c.ToString()))
                {
                    b.Append(CultureInfo.InvariantCulture, $"%{octet:X2}");
                }
            }
            else
            {
                b.Append(c);
            }
        }

        return b.ToString();
    }

    private static string FileName(string url)
    {
        var path = url.Split('?')[0];
        // Latin-1 escapes (see FileUrl): each %XX is one character.
        return EscapeRunRegex().Replace(path[(path.LastIndexOf('/') + 1)..], run =>
            new string(Convert.FromHexString(run.Value.Replace("%", "", StringComparison.Ordinal)).Select(b => (char)b).ToArray()));
    }

    private static string Clean(string html) =>
        string.Join(' ', WebUtility.HtmlDecode(TagRegex().Replace(html, " ")).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static DateOnly? ItalianDate(string? text) =>
        text is not null && DateOnly.TryParseExact(text.Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    [GeneratedRegex(@"(?:%[0-9A-Fa-f]{2})+")]
    private static partial Regex EscapeRunRegex();

    [GeneratedRegex(@"/web/([a-z0-9-]+)", RegexOptions.IgnoreCase)]
    private static partial Regex LiferaySiteRegex();

    [GeneratedRegex(@"<tr>(?:(?!</tr>).)*?<strong>Titolo:</strong>.*?</tr>", RegexOptions.Singleline)]
    private static partial Regex RowRegex();

    [GeneratedRegex(@"visualizzaDocumenti\('(\d+)',\s*'(\d+)'")]
    private static partial Regex DocumentsCallRegex();

    /// <summary>url: '…ws-documenti-sep.php?pubblicazioneId=' + pubblicazioneId + … (up to the closing comma).</summary>
    [GeneratedRegex(@"url:\s*('[^']*ws-documenti[^']*'(?:\s*\+\s*(?:'[^']*'|[A-Za-z_]\w*))*)")]
    private static partial Regex DocumentsUrlRegex();

    [GeneratedRegex(@"'(?<literal>[^']*)'|(?<name>[A-Za-z_]\w*)")]
    private static partial Regex TokenRegex();

    [GeneratedRegex(@"window\.open\(\\'([^\\']+)\\'")]
    private static partial Regex WindowOpenRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();
}
