using System.Globalization;
using ItalianOpenData.National;
using ItalianOpenData.Services;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Site;

/// <summary>What the pages of places, events and waste calendar of the municipality's own site say (docs/STORAGE.md, "Places and events").</summary>
public static class ServiceLists
{
    /// <summary>
    /// Null when nobody looked. An empty calendar is no fault, there may be no event in these weeks; a municipality without any
    /// place to list, instead, has left the page empty.
    /// </summary>
    public static DatasetState? StateOf(ServicePage? page, DateOnly today) => page is null ? null
        : page.Outcome is null ? DatasetState.SectionUnreadable
        : Is(page, ServiceOutcome.Found) ? WasteCalendars.IsOver(page.Year, today) ? DatasetState.Expired : DatasetState.Available
        : Is(page, ServiceOutcome.Empty) ? page.Dataset == ServicePageFinder.Events ? DatasetState.MayBeNone : DatasetState.Missing
        : Is(page, ServiceOutcome.NoLink) ? DatasetState.SectionNotFound
        : DatasetState.NotRecognised;

    public static DirectLink? Link(ServicePage? page) => page?.Url is { } url && DirectLink.IsWeb(url) ? new DirectLink(url, page.Year?.ToString(CultureInfo.InvariantCulture), null) : null;

    /// <summary>How many, for a row: "16", or "at least 12" when the page shows only the first ones. Null when we do not know.</summary>
    public static string? Says(ServicePage? page) => page is { Items: > 0 and var items, Dataset: not WasteCalendars.Dataset } && Is(page, ServiceOutcome.Found)
        ? page.IsTotal ? L.N(items, "#,0") : L.T($"at least {L.N(items, "#,0")}", $"almeno {L.N(items, "#,0")}")
        : null;

    /// <summary>The places that people look for, each with the page that speaks of it; for the waste, the recycling centre and how bulky waste is collected.</summary>
    public static IEnumerable<SourceLink> Places(ServicePage? page) => (page?.Places ?? [])
        .Where(p => DirectLink.IsWeb(p.Url))
        .Select(p => p.Kind == WasteServices.BulkyWaste
            ? new SourceLink(p.Kind, p.Url) { Text = L.T("Bulky waste", "Rifiuti ingombranti"), Year = p.Year }
            : new SourceLink("place", p.Url) { Place = (p.Kind, PlaceName(p.Kind), p.Items), Year = p.Year });

    internal static string PlaceName(string kind) => kind switch
    {
        "cemetery" => L.T("Cemetery", "Cimitero"),
        "library" => L.T("Library", "Biblioteca"),
        "town_hall" => L.T("Town hall", "Municipio"),
        "recycling_centre" => L.T("Recycling centre", "Centro di raccolta rifiuti"),
        "sports" => L.T("Sports facilities", "Impianti sportivi"),
        "museum" => L.T("Museum", "Museo"),
        "theatre" => L.T("Theatre", "Teatro"),
        "park" => L.T("Park", "Parco"),
        _ => kind,
    };

    private static bool Is(ServicePage page, ServiceOutcome outcome) => page.Outcome == EnumText.ToSnake(outcome);
}
