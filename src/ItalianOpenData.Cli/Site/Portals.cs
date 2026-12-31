using System.Net;
using ItalianOpenData.National;
using ItalianOpenData.Scoring;

namespace ItalianOpenData.Site;

/// <summary>
/// The sources we reach through a national portal (catalog/portals.yaml): it says how much there is and of when, and has the page to
/// look it up. They count among what can be looked up, never among what the municipality publishes, and have a colour of their own.
/// </summary>
public static class Portals
{
    /// <summary>
    /// Whether the portal has something about the dataset here. Before its file is read, what every municipality has is there; the
    /// rest, a hospital, we do not know.
    /// </summary>
    public static bool Has(PortalLink link, Reading reading) =>
        PageOf(link, reading) is { } page ? page.Figures.Exists(f => f.Dataset == link.Dataset) : link.Everywhere;

    /// <summary>What the portal said of this municipality; null when its file was not read yet, or was before we looked there for this dataset.</summary>
    private static PortalPage? PageOf(PortalLink link, Reading reading) =>
        reading.Portals.GetValueOrDefault(link.Portal.Id) is { } page && page.ReaderVersion >= link.Since ? page : null;

    /// <summary>The places in the list of the datasets that can be looked up on a portal.</summary>
    public static IReadOnlySet<int> Places(PortalCatalog? catalog, Reading reading) =>
        reading.Score.Datasets.Index().Where(x => reading.States[x.Index] != DatasetState.NotApplicable && catalog?.Links.GetValueOrDefault(x.Item.Id) is { } link && Has(link, reading)).Select(x => x.Index).ToHashSet();

    /// <summary>For what is not in every municipality, until the file of this one is read.</summary>
    internal const string Unknown = "?";

    /// <summary>Nobody looks for the dataset, here or in a national list: the portal is all there is.</summary>
    public static bool IsOnly(DatasetScore d, DatasetState state) => d.Holder != "municipality" && state == DatasetState.NotSearched;

    /// <summary>The source behind the portal; null when it has nothing about the dataset here.</summary>
    public static DataSource? Of(SitePages.Inputs input, Reading reading, string dataset)
    {
        if (input.Portals?.Links.GetValueOrDefault(dataset) is not { } link)
        {
            return null;
        }

        var page = PageOf(link, reading);
        var figure = page?.Figures.Find(f => f.Dataset == dataset);
        if (page is not null && figure is null)
        {
            return null;
        }

        var istat = reading.Score.IstatCode;
        var links = new List<SourceLink> { new("page", link.Address(istat)) };
        if (figure is not null && link.JsonAddress(istat) is { } json)
        {
            links.Add(new SourceLink("json", json));
        }

        return new DataSource(link.Name ?? link.Portal.Name, "portal", link.Source, "ok", Holds(link), links)
        {
            Count = figure?.Count,
            Period = figure?.Period,
            Word = figure is null ? link.Everywhere ? null : Unknown : figure.Count is null && figure.Period is { Length: > 4 } day ? day[..4] : null, // the year is enough beside a name
            Via = link.Portal.Name,
            License = link.Portal.License,
        };
    }

    public static string Holds(PortalLink link) => L.It ? link.HoldsIt ?? link.Holds : link.Holds;

    /// <summary>The name of the portal; when there are several, what they are.</summary>
    public static string Name(PortalCatalog catalog) =>
        catalog.Links.Values.Select(l => l.Portal.Name).Distinct(StringComparer.Ordinal).ToList() is [var one] ? one : L.T("the national portals", "i portali nazionali");

    /// <summary>What these sources are, once on a page.</summary>
    public static string Note(PortalCatalog catalog) => string.Join(' ', catalog.Links.Values.Select(l => l.Portal).Distinct().Select(p => L.T(
        $"In violet, the official sources we reach through <a href=\"{E(p.LandingPage)}\">{E(p.Name)}</a>, the portal of {E(p.Publisher)} that gathers them: it does not mean that the municipality publishes them.",
        $"In viola, le fonti ufficiali che raggiungiamo attraverso <a href=\"{E(p.LandingPage)}\">{E(p.Name)}</a>, il portale di {E(p.Publisher)} che le raccoglie: non vuol dire che il comune pubblichi quei dati.")));

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
