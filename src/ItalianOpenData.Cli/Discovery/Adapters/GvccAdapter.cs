using System.Globalization;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// The municipalities of South Tyrol, on the portal of their consortium (Consorzio dei Comuni, "gvcc"), at
/// <c>/system/web/transparenz2014_sgv.aspx</c> on each municipality's own host.
/// <list type="bullet">
/// <item>A section lists tables (<c>param=ShowDocumenttable</c>, <c>ShowDatatable</c>, <c>TAssenze</c>), each on a page of its own.</item>
/// <item>A table of documents or of links (<c>ShowLinktable</c>) gives year, title and address. A table of data is itself the publication: from it are read only the
/// years and quarters of its rows, never the other cells, which may name people.</item>
/// </list>
/// robots.txt asks for 20 seconds between requests: only the first tables of a section are read.
/// </summary>
public sealed partial class GvccAdapter : ITransparencyAdapter
{
    public string PlatformId => "gvcc";

    /// <summary>Tables read at most in one section.</summary>
    public const int MaxTables = 4;

    public Uri Root(Uri transparencyUrl) => transparencyUrl;

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        if (!PortalRegex().IsMatch(sectionUrl.AbsolutePath))
        {
            return new SectionListing { Url = sectionUrl, Recognised = false };
        }

        // The section may be a table itself; else its tables name it as their parent.
        var id = IdRegex().Match(sectionUrl.Query).Groups[1].Value;
        var tables = Markup.Links(Markup.Clean(html), sectionUrl)
            .Where(l => l.Text.Length > 0 && TableParamRegex().IsMatch(l.Url.Query) && ParentRegex().Match(l.Url.Query).Groups[1].Value.Equals(id, StringComparison.OrdinalIgnoreCase))
            .DistinctBy(l => l.Url.AbsoluteUri).ToList();
        var items = Items(html, sectionUrl, string.Empty);
        foreach (var table in tables.Take(MaxTables))
        {
            if (await web.GetAsync(table.Url, cancellationToken) is { Ok: true } page)
            {
                items.AddRange(Items(page.Html!, table.Url, table.Text));
            }
        }

        var application = Markup.Links(Markup.Clean(html), sectionUrl).FirstOrDefault(l => l.Url.Host == "transparenz.gvcc.net" && l.Url.AbsolutePath.StartsWith("/Tfrm", StringComparison.OrdinalIgnoreCase));
        return new SectionListing
        {
            Url = sectionUrl,
            Recognised = true,
            Items = items,
            Note = items.Count == 0 && application is not null ? $"the section only links an application of the consortium, not read: {application.Url.GetLeftPart(UriPartial.Path)}"
                : tables.Count > MaxTables ? $"only the first {MaxTables} of {tables.Count} tables read" : null,
        };
    }

    public Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken) => Task.CompletedTask;

    internal static List<Publication> Items(string html, Uri page, string name)
    {
        var items = new List<Publication>();
        foreach (var (header, rows) in Markup.Tables(Markup.Clean(html)).Select(Markup.Table))
        {
            var year = header.FindIndex(h => h is "anno" or "jahr");
            var file = header.FindIndex(h => h is "file" or "datei" or "link");
            var title = header.FindIndex(h => h is "titolo" or "titel" or "descrizione" or "oggetto");
            if (file >= 0 && title >= 0)
            {
                foreach (var row in rows.Where(r => r.Count == header.Count))
                {
                    var text = Markup.Text(row[title]);
                    if (text.Length == 0 || Markup.Links(row[file], page).FirstOrDefault() is not { } link)
                    {
                        continue;
                    }

                    var when = year >= 0 ? Markup.Year(Markup.Text(row[year])) : 0;
                    var item = new Publication { Title = when > 0 && Markup.Year(text) == 0 ? string.Create(CultureInfo.InvariantCulture, $"{text} · Anno {when}") : text };
                    item.Documents.Add(new DiscoveredDocument(link.Url.AbsoluteUri, text, header[file] == "link" ? "HTML" : TitleParser.Format(link.Text)));
                    items.Add(item);
                }

                continue;
            }

            IEnumerable<string> periods = [];
            if (year >= 0)
            {
                var quarter = header.FindIndex(h => h.StartsWith("trimestre", StringComparison.Ordinal));
                periods = rows.Where(r => r.Count > year && Markup.Year(Markup.Text(r[year])) > 0).Select(r =>
                {
                    var when = Markup.Year(Markup.Text(r[year])).ToString(CultureInfo.InvariantCulture);
                    return quarter >= 0 && quarter < r.Count && QuarterRegex().Match(Markup.Text(r[quarter])) is { Success: true } q ? $"{q.Value}° trimestre {when}" : when;
                });
            }
            else if (header.Count > 1 && header[0].StartsWith("assenze", StringComparison.Ordinal))
            {
                // Absences: a column a year, empty until the month is published.
                periods = Enumerable.Range(1, header.Count - 1).Where(c => YearCellRegex().IsMatch(header[c]) && rows.Any(r => c < r.Count && Markup.Text(r[c]).Any(char.IsDigit))).Select(c => header[c]);
            }

            foreach (var period in periods.Distinct(StringComparer.Ordinal))
            {
                var item = new Publication { Title = $"{name} {period}".Trim() };
                item.Documents.Add(new DiscoveredDocument(page.AbsoluteUri, item.Title, "HTML"));
                items.Add(item);
            }
        }

        return items;
    }

    [GeneratedRegex(@"/system/web/transparenz\w*\.aspx$", RegexOptions.IgnoreCase)]
    private static partial Regex PortalRegex();

    [GeneratedRegex(@"[?&]id=([0-9A-F-]+)", RegexOptions.IgnoreCase)]
    private static partial Regex IdRegex();

    [GeneratedRegex(@"[?&]parent_id=([0-9A-F-]+)", RegexOptions.IgnoreCase)]
    private static partial Regex ParentRegex();

    [GeneratedRegex(@"[?&]param=(?!TDetails\b)\w+", RegexOptions.IgnoreCase)]
    private static partial Regex TableParamRegex();

    [GeneratedRegex(@"[1-4]")]
    private static partial Regex QuarterRegex();

    [GeneratedRegex(@"^20\d{2}$")]
    private static partial Regex YearCellRegex();
}
