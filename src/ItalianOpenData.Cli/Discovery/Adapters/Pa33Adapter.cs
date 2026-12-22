using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// PA33 / Enti33 (<c>www.pa33.it/&lt;ente&gt;</c>, <c>www.enti33.it/&lt;ente&gt;</c>), one Blazor site for every member.
/// <list type="bullet">
/// <item>A section (<c>/Menu/0/355</c>) links its lists (<c>/SchedeGeneriche/Lista/216/357</c>): a table with date and title,
/// written in the page.</item>
/// <item>The files have no address: "Scarica" is a button that works only in a browser, over a connection kept open. The
/// adapter reports what is published and when, with no files; the data stay closed to programs.</item>
/// </list>
/// </summary>
public sealed partial class Pa33Adapter : ITransparencyAdapter
{
    public string PlatformId => "pa33";

    /// <summary>Lists read at most for a section.</summary>
    public const int MaxLists = 6;

    /// <summary>Drops the session some links carry: <c>/(S(vbmbns0p…))/FEROLETOANTICOCZ/</c>.</summary>
    public Uri Root(Uri transparencyUrl)
    {
        var path = SessionRegex().Replace(transparencyUrl.AbsolutePath, "/");
        return new Uri(transparencyUrl, EnteRegex().Match(path) is { Success: true } ente ? ente.Value : path);
    }

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        if (!sectionUrl.AbsolutePath.Contains("/Menu/", StringComparison.Ordinal) && !sectionUrl.AbsolutePath.Contains("/Lista/", StringComparison.Ordinal))
        {
            return new SectionListing { Url = sectionUrl, Recognised = false };
        }

        var items = Rows(html);
        var lists = Markup.Links(Markup.Between(Markup.Clean(html), "menu-content-section", "<footer"), sectionUrl)
            .Where(l => l.Url.Host == sectionUrl.Host && l.Url.AbsolutePath.Contains("/SchedeGeneriche/Lista/", StringComparison.Ordinal))
            .DistinctBy(l => l.Url.AbsoluteUri);
        foreach (var list in lists.Take(MaxLists))
        {
            if (await web.GetAsync(list.Url, cancellationToken) is { Ok: true } page)
            {
                items.AddRange(Rows(page.Html!));
            }
        }

        return new SectionListing
        {
            Url = sectionUrl,
            Recognised = true,
            Items = items,
            Note = items.Count > 0 ? "the files open only with a button in a browser: they have no address a program can read" : null,
        };
    }

    public Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    /// <summary>Only the lists made of date and description: others have columns that name people.</summary>
    internal static List<Publication> Rows(string html)
    {
        var items = new List<Publication>();
        foreach (var (header, rows) in Markup.Tables(Markup.Clean(html)).Select(Markup.Table))
        {
            if (header is not ["data pubblicazione", "descrizione" or "descrizione documento", "azioni"])
            {
                continue;
            }

            items.AddRange(rows.Where(r => r.Count == 3 && Markup.Text(r[1]).Length > 0).Select(r => new Publication { Title = Markup.Text(r[1]), PublishedOn = Markup.Date(Markup.Text(r[0])) }));
        }

        return items;
    }

    [GeneratedRegex(@"^/\(S\([^)]*\)\)/", RegexOptions.IgnoreCase)]
    private static partial Regex SessionRegex();

    [GeneratedRegex(@"^/[^/]+")]
    private static partial Regex EnteRegex();
}
