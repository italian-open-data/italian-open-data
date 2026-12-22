using System.Globalization;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// OnlinePA (<c>onlinepa.info/index.php?page=moduli&amp;mod=6&amp;ente=209</c>), one site for every member; a section is
/// <c>&amp;node=205</c>.
/// <list type="bullet">
/// <item>Each section has its tables in the page. The files have no address: the button sends a form, so a program that
/// follows links cannot reach them; the adapter reports titles and dates.</item>
/// <item>Tables with a "Valore" column (payment timeliness) carry the figure itself: the page is the data.</item>
/// <item>The column "Operatore" names the employee who uploaded the file: never read.</item>
/// </list>
/// </summary>
public sealed partial class OnlinePaAdapter : ITransparencyAdapter
{
    public string PlatformId => "onlinepa";

    public Uri Root(Uri transparencyUrl) =>
        EnteRegex().Match(transparencyUrl.Query) is { Success: true } ente
            ? new Uri(transparencyUrl, $"/index.php?page=moduli&mod=6&ente={ente.Groups[1].Value}")
            : transparencyUrl;

    public Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken) =>
        Task.FromResult(Read(sectionUrl, html));

    public Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    internal static SectionListing Read(Uri section, string html)
    {
        if (!section.Query.Contains("node=", StringComparison.Ordinal))
        {
            return new SectionListing { Url = section, Recognised = false };
        }

        var items = new List<Publication>();
        var closed = false;
        foreach (var (header, rows) in Markup.Tables(Markup.Clean(html)).Select(Markup.Table))
        {
            var title = header.IndexOf("oggetto");
            var update = header.IndexOf("aggiornamento");
            var value = header.IndexOf("valore");
            var changed = header.IndexOf("ultima modifica");
            foreach (var row in rows.Where(r => r.Count == header.Count))
            {
                var date = changed >= 0 ? Date(Markup.Text(row[changed])) : null;
                if (title >= 0 && Markup.Text(row[title]) is { Length: > 0 } name)
                {
                    items.Add(new Publication { Title = name, PublishedOn = date });
                    closed = true;
                }
                else if (update >= 0 && value >= 0 && FigureRegex().IsMatch(Markup.Text(row[value])) && Period(Markup.Text(row[update]), date) is { } period)
                {
                    var item = new Publication { Title = period, PublishedOn = date };
                    item.Documents.Add(new DiscoveredDocument(section.AbsoluteUri, period, "HTML"));
                    items.Add(item);
                }
            }
        }

        return new SectionListing { Url = section, Recognised = true, Items = items, Note = closed ? "the files are sent only by a form in the page: they have no address a program can read" : null };
    }

    /// <summary>"II TRIMESTRE" changed on 08/07/2026: the last second quarter that had ended by then.</summary>
    internal static string? Period(string text, DateOnly? changed)
    {
        if (Markup.Year(text) > 0)
        {
            return text;
        }

        if (changed is not { } on)
        {
            return null;
        }

        var quarter = SectionNames.Normalize(text) switch
        {
            "i trimestre" or "1 trimestre" => 1,
            "ii trimestre" or "2 trimestre" => 2,
            "iii trimestre" or "3 trimestre" => 3,
            "iv trimestre" or "4 trimestre" => 4,
            _ => 0,
        };
        if (quarter == 0)
        {
            return null;
        }

        // Figures are often entered in the last days of their quarter: its last month counts as ended.
        var year = on.Month >= quarter * 3 ? on.Year : on.Year - 1;
        return string.Create(CultureInfo.InvariantCulture, $"{text} {year}");
    }

    private static DateOnly? Date(string text) =>
        Markup.Date(text) ?? (text.Length >= 10 && DateOnly.TryParseExact(text[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null);

    [GeneratedRegex(@"[?&]ente=(\d+)")]
    private static partial Regex EnteRegex();

    [GeneratedRegex(@"\d")]
    private static partial Regex FigureRegex();
}
