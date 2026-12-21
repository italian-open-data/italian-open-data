using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// SaturnWeb "Atti di concessione", the application Siscom municipalities link for grants and subsidies (A05):
/// <c>www.servizipubblicaamministrazione.it/servizi/saturnwebaffid/Home.aspx?ce=&lt;code&gt;</c>.
/// <list type="bullet">
/// <item>The page lists the acts of the current year in a table (beneficiary, amount, subject, rule, procedure); the
/// years before need its public search form ("Da data", "a data", "Ricerca"), which is submitted as a person would,
/// with every row on one page ("Tutti").</item>
/// <item>The rows name people. The reader only counts them and takes the date in each: it never reads the names.
/// Each row becomes a publication titled with the year alone ("Atti di concessione 2025").</item>
/// <item>The table can be exported as CSV ("Esportazione CSV (OPEN DATA)"), behind a button: that format is noted,
/// the export is never downloaded.</item>
/// </list>
/// </summary>
public static partial class SaturnWeb
{
    /// <summary>Years read: the current one and the one before (the edition the score looks at).</summary>
    public const int Years = 2;

    public static bool Is(Uri url) => url.AbsolutePath.Contains("/saturnwebaffid/", StringComparison.OrdinalIgnoreCase);

    public static async Task<SectionListing> ReadAsync(PoliteFetcher web, Uri url, string html, CancellationToken cancellationToken)
    {
        var year = DefaultYear(html);
        if (year is null)
        {
            return new SectionListing { Url = url, Recognised = false, Note = "a SaturnWeb page without its search by date" };
        }

        var updated = UpdatedOn(html);
        var formats = Formats(html);
        var items = new List<Publication>();
        var notes = new List<string>();
        var answered = 0;
        for (var y = year.Value; y > year.Value - Years; y--)
        {
            var page = await web.PostFormAsync(url, Search(html, y), cancellationToken);
            var rows = page.Ok ? Rows(page.Html!) : null;
            if (rows is null)
            {
                notes.Add(page.Ok ? $"the search for {y} answered without the list" : $"the search for {y} did not answer: {page.Problem}");
                continue;
            }

            answered++;
            if (!rows.Value.Complete)
            {
                notes.Add($"the list of {y} was cut off: at least {rows.Value.Dates.Count} acts");
            }

            items.AddRange(rows.Value.Dates.Select(date => Act(y, date, updated, url, formats)));
        }

        if (answered == 0)
        {
            return new SectionListing { Url = url, Recognised = false, Note = string.Join("; ", notes) };
        }

        if (items.Count == 0)
        {
            notes.Add($"no act of concession in {year - Years + 1}–{year}" + (updated is { } on ? $" (data updated on {on:yyyy-MM-dd})" : string.Empty));
        }

        return new SectionListing { Url = url, Recognised = true, Items = items, Note = notes.Count > 0 ? string.Join("; ", notes) : null };
    }

    /// <summary>One act, without anything that names its beneficiary: the year, the date of the row, the formats of the page.</summary>
    private static Publication Act(int year, DateOnly? date, DateOnly? updated, Uri url, IReadOnlyList<string> formats)
    {
        var act = new Publication
        {
            Title = $"Atti di concessione {year}",
            PublishedOn = date,
            ModifiedOn = updated,
        };
        act.Documents.AddRange(formats.Select(f => new DiscoveredDocument(url.AbsoluteUri, $"Atti di concessione {year} ({f})", f)));
        return act;
    }

    /// <summary>The year the page shows without a search, from its "Da data" field ("01/01/2026" → 2026).</summary>
    internal static int? DefaultYear(string html) =>
        FromDateRegex().Match(html) is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    /// <summary>"Dati aggiornati al: 17/12/2026", the date the application says its data were last updated.</summary>
    internal static DateOnly? UpdatedOn(string html) =>
        UpdatedRegex().Match(html) is { Success: true } m
        && DateOnly.TryParseExact(m.Groups[1].Value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>How the list is published: always as a web table, and as CSV when the page offers the export.</summary>
    internal static List<string> Formats(string html) =>
        html.Contains("Esportazione CSV", StringComparison.OrdinalIgnoreCase) ? ["CSV", "HTML"] : ["HTML"];

    /// <summary>
    /// The rows of the list (one date each, the first in the row of that period, if any), and whether the table was
    /// whole; null when the page has neither the list nor the "nothing found" message.
    /// </summary>
    internal static (List<DateOnly?> Dates, bool Complete)? Rows(string html)
    {
        var start = html.IndexOf("_pnlVisPagina", StringComparison.Ordinal);
        if (start < 0)
        {
            return html.Contains("LabelNonPresentiElenco", StringComparison.Ordinal) || html.Contains("Nessun atto di concessione trovato", StringComparison.OrdinalIgnoreCase)
                ? ([], true)
                : null;
        }

        var end = html.IndexOf("</table>", start, StringComparison.OrdinalIgnoreCase);
        var table = end < 0 ? html[start..] : html[start..end];
        var dates = new List<DateOnly?>();
        foreach (Match row in RowRegex().Matches(table))
        {
            if (!row.Value.Contains("<td", StringComparison.OrdinalIgnoreCase))
            {
                continue; // the header
            }

            var date = DateRegex().Matches(row.Value)
                .Select(m => DateOnly.TryParseExact(m.Value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateOnly?)null)
                .FirstOrDefault(d => d is not null);
            dates.Add(date);
        }

        return (dates, end >= 0);
    }

    /// <summary>The fields of the page's form, as its "Ricerca" button sends them, for the whole of one year, every row on one page.</summary>
    internal static List<KeyValuePair<string, string>> Search(string html, int year)
    {
        var form = FormRegex().Match(html) is { Success: true } f ? f.Value : html;
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        string? button = null;
        foreach (Match input in InputRegex().Matches(form))
        {
            var name = Attribute(input.Value, "name");
            if (name is null)
            {
                continue;
            }

            var type = (Attribute(input.Value, "type") ?? "text").ToLowerInvariant();
            var value = Attribute(input.Value, "value") ?? string.Empty;
            if (type == "submit")
            {
                button ??= value.Equals("Ricerca", StringComparison.OrdinalIgnoreCase) ? name : null;
                continue;
            }

            if (type is "image" or "button" or "reset" or "file" || (type is "checkbox" or "radio" && !input.Value.Contains("checked", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            fields.TryAdd(name, value);
        }

        foreach (Match select in SelectRegex().Matches(form))
        {
            var options = OptionRegex().Matches(select.Groups[2].Value).Select(o => (Value: WebUtility.HtmlDecode(o.Groups[2].Value), Selected: o.Groups[1].Value.Contains("selected", StringComparison.OrdinalIgnoreCase))).ToList();
            var name = WebUtility.HtmlDecode(select.Groups[1].Value);
            var all = options.FirstOrDefault(o => o.Value.Equals("Tutti", StringComparison.OrdinalIgnoreCase));
            var chosen = name.EndsWith("cmbPerPag", StringComparison.Ordinal) && all.Value is not null ? all : options.FirstOrDefault(o => o.Selected);
            fields.TryAdd(name, chosen.Value ?? options.FirstOrDefault().Value ?? string.Empty);
        }

        foreach (var name in fields.Keys.ToList())
        {
            if (name.EndsWith("txtDaData", StringComparison.Ordinal))
            {
                fields[name] = $"01/01/{year}";
            }
            else if (name.EndsWith("txtAData", StringComparison.Ordinal))
            {
                fields[name] = $"31/12/{year}";
            }
        }

        var list = fields.ToList();
        if (button is not null)
        {
            list.Add(new(button, "Ricerca"));
        }

        return list;
    }

    private static string? Attribute(string tag, string name) =>
        Regex.Match(tag, $@"\b{name}=""([^""]*)""", RegexOptions.IgnoreCase) is { Success: true } m ? WebUtility.HtmlDecode(m.Groups[1].Value) : null;

    [GeneratedRegex(@"txtDaData""[^>]*value=""\d{2}/\d{2}/((?:19|20)\d{2})""", RegexOptions.IgnoreCase)]
    private static partial Regex FromDateRegex();

    [GeneratedRegex(@"DataAggiornamentoWeb""[^>]*>\s*(\d{2}/\d{2}/\d{4})", RegexOptions.IgnoreCase)]
    private static partial Regex UpdatedRegex();

    [GeneratedRegex(@"<tr\b.*?</tr>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex RowRegex();

    [GeneratedRegex(@"\b\d{2}/\d{2}/(?:19|20)\d{2}\b")]
    private static partial Regex DateRegex();

    [GeneratedRegex(@"<form\b.*?</form>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex FormRegex();

    [GeneratedRegex(@"<input\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex InputRegex();

    [GeneratedRegex(@"<select\b[^>]*name=""([^""]*)""[^>]*>(.*?)</select>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex SelectRegex();

    [GeneratedRegex(@"<option\b([^>]*?)value=""([^""]*)""[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex OptionRegex();
}
