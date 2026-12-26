using System.Net;
using ItalianOpenData.National;
using ItalianOpenData.Scoring;

namespace ItalianOpenData.Site;

/// <summary>
/// The links to the national portals (catalog/portals.yaml): what a citizen can look up there. We have not read it, so it
/// never counts as found: it has a colour, a word and a count of its own.
/// </summary>
public static class Portals
{
    /// <summary>The datasets the count can include, as places in the list: without those that many municipalities do not have.</summary>
    public static IReadOnlySet<int> Places(PortalCatalog? catalog, IReadOnlyList<DatasetScore> datasets) =>
        datasets.Index().Where(x => catalog?.Links.GetValueOrDefault(x.Item.Id) is { Everywhere: true }).Select(x => x.Index).ToHashSet();

    /// <summary>Whether the portal adds something: not to what opens already, nor to what does not apply.</summary>
    public static bool Helps(DatasetState state) => state is not (DatasetState.Available or DatasetState.NotApplicable);

    /// <summary>Nobody looks for the dataset, here or in a national list: the portal is all there is.</summary>
    public static bool IsOnly(DatasetScore d, DatasetState state) => d.Holder != "municipality" && state == DatasetState.NotSearched;

    /// <summary>What the link says: that there is a page, not that there is something on it.</summary>
    public static string Says(PortalLink link, DatasetState state) => state == DatasetState.Available
        ? L.T($"also on {link.Portal.Name}", $"anche su {link.Portal.Name}")
        : link.Everywhere ? L.T($"look it up on {link.Portal.Name}", $"consultabile su {link.Portal.Name}")
        : L.T($"if there are any, on {link.Portal.Name}", $"se ce ne sono, su {link.Portal.Name}");

    public static string Source(PortalLink link) => L.T($"data: {link.Source}", $"dati: {link.Source}");

    public static string Holds(PortalLink link) => L.It ? link.HoldsIt ?? link.Holds : link.Holds;

    /// <summary>"1 more on Cruscotto Italia", for a count.</summary>
    public static string More(int count, PortalCatalog catalog) => L.T($"{count} more on {Name(catalog)}", $"più {count} su {Name(catalog)}");

    /// <summary>The name of the portal; when there are several, what they are.</summary>
    public static string Name(PortalCatalog catalog) =>
        catalog.Links.Values.Select(l => l.Portal.Name).Distinct(StringComparer.Ordinal).ToList() is [var one] ? one : L.T("the national portals", "i portali nazionali");

    /// <summary>What these links are, once on a page.</summary>
    public static string Note(PortalCatalog catalog) => string.Join(' ', catalog.Links.Values.Select(l => l.Portal).Distinct().Select(p => L.T(
        $"In violet, what can be looked up on <a href=\"{E(p.LandingPage)}\">{E(p.Name)}</a>, the portal of {E(p.Publisher)} that gathers the data of other bodies: we only lead there, and it does not mean that the municipality publishes them.",
        $"In viola, quello che si può consultare su <a href=\"{E(p.LandingPage)}\">{E(p.Name)}</a>, il portale di {E(p.Publisher)} che raccoglie i dati di altri enti: noi portiamo solo lì, e non vuol dire che il comune li pubblichi.")));

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
