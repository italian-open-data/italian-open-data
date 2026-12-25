using ItalianOpenData.Services;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Site;

/// <summary>What the pages of places and events of the municipality's own site say (docs/STORAGE.md, "Places and events").</summary>
public static class ServiceLists
{
    /// <summary>
    /// Null when nobody looked. An empty calendar is no fault, there may be no event in these weeks; a municipality without any
    /// place to list, instead, has left the page empty.
    /// </summary>
    public static DatasetState? StateOf(ServicePage? page) => page is null ? null
        : page.Outcome is null ? DatasetState.SectionUnreadable
        : Is(page, ServiceOutcome.Found) ? DatasetState.Available
        : Is(page, ServiceOutcome.Empty) ? page.Dataset == ServicePageFinder.Events ? DatasetState.MayBeNone : DatasetState.Missing
        : Is(page, ServiceOutcome.NoLink) ? DatasetState.SectionNotFound
        : DatasetState.NotRecognised;

    public static DirectLink? Link(ServicePage? page) => page?.Url is { } url && DirectLink.IsWeb(url) ? new DirectLink(url, null, null) : null;

    /// <summary>How many, for a row: "16", or "at least 12" when the page shows only the first ones. Null when we do not know.</summary>
    public static string? Says(ServicePage? page) => page is { Items: > 0 and var items } && Is(page, ServiceOutcome.Found)
        ? page.IsTotal ? L.N(items, "#,0") : L.T($"at least {L.N(items, "#,0")}", $"almeno {L.N(items, "#,0")}")
        : null;

    private static bool Is(ServicePage page, ServiceOutcome outcome) => page.Outcome == EnumText.ToSnake(outcome);
}
