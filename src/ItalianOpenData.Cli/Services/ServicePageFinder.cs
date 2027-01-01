using System.Globalization;
using System.Text.RegularExpressions;
using ItalianOpenData.Survey;

namespace ItalianOpenData.Services;

/// <summary>
/// The pages that the national model of the municipal sites asks for ("Luoghi", "Eventi"): where the home page links them, and how much
/// they list. What they list is only counted: titles and names are never kept.
/// </summary>
public static partial class ServicePageFinder
{
    public const string Places = "B04";
    public const string Events = "B07";

    public static readonly IReadOnlyList<string> Datasets = [Places, Events];

    [GeneratedRegex(@"^(?:(?:vai a |vedi |esplora |scopri |mostra )?(?:(?:tutti )?(?:i|ai) )?luoghi)(?: di interesse| del comune| della citta)?$", RegexOptions.CultureInvariant)]
    private static partial Regex PlacesTextRegex();

    [GeneratedRegex(@"^(?:(?:vai a |vedi |esplora |scopri |mostra )?(?:(?:tutti )?(?:gli|agli) )?eventi|calendario (?:degli )?eventi)$", RegexOptions.CultureInvariant)]
    private static partial Regex EventsTextRegex();

    /// <summary>The last part of the address of the list; "pagina133699_luoghi" too.</summary>
    [GeneratedRegex(@"^(?:pagina\d+_)?(?:luoghi|luoghi-di-interesse|vivere-luoghi|punti-di-interesse|points?-of-interests?)$", RegexOptions.CultureInvariant)]
    private static partial Regex PlacesPathRegex();

    [GeneratedRegex(@"^(?:pagina\d+_)?(?:eventi|events|calendario-eventi)$", RegexOptions.CultureInvariant)]
    private static partial Regex EventsPathRegex();

    /// <summary>The part of an address after which comes one place: "luogo", "luoghi", "area_letturaLuogo".</summary>
    [GeneratedRegex(@"^(?:(?!ti[pt]|categor|vecchi|old).*[-_])?(?:lettura)?(?:luogo|luoghi|punti-di-interesse|points?-of-interests?)$", RegexOptions.CultureInvariant)]
    private static partial Regex OnePlaceRegex();

    [GeneratedRegex(@"^(?:(?!ti[pt]|categor|vecchi|old).*[-_])?(?:lettura)?(?:evento|eventi|events?)$", RegexOptions.CultureInvariant)]
    private static partial Regex OneEventRegex();

    /// <summary>Under these the last part is a label of other contents: "/argomenti/eventi" lists the news about events.</summary>
    [GeneratedRegex(@"^(?:tip[io]|categor|argoment|tag|topic|temi)", RegexOptions.CultureInvariant)]
    private static partial Regex LabelRegex();

    /// <summary>What can follow the list in an address without being one of its items.</summary>
    [GeneratedRegex(@"^(?:\(|\{|page$|pagina|pagsistema|feed$|rss|storico$|archivio|passati$|mappa$|lista$|calendario|categor|tip[io]|eventi-principali$|20[0-3]\d(?:$|-\d\d))", RegexOptions.CultureInvariant)]
    private static partial Regex NotAnItemRegex();

    [GeneratedRegex(@"\b(\d{1,5})\s+(?:luoghi|luogo)\s+(?:trovat[oi]|in archivio)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PlacesTotalRegex();

    [GeneratedRegex(@"\b(\d{1,5})\s+event[oi]\s+(?:trovat[oi]|in archivio)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EventsTotalRegex();

    [GeneratedRegex(@"\b(?:nessun\s+luogo|non\s+(?:ci\s+sono|sono\s+(?:presenti|stati\s+trovati))\s+luoghi)\b(?!\s+in\s+evidenza)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NoPlaceRegex();

    [GeneratedRegex(@"\b(?:nessun\s+evento|non\s+(?:ci\s+sono|sono\s+(?:previsti|presenti|programmati|stati\s+trovati))\s+eventi)\b(?!\s+in\s+evidenza)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NoEventRegex();

    [GeneratedRegex(@"\bnessun\s+(?:risultato|elemento|contenuto)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NoResultRegex();

    [GeneratedRegex(@"(?:^|&)id=\d+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex IdRegex();

    /// <summary>
    /// The page with the places, or with the events, among the links of the home page; null when there is none. Only on the
    /// municipality's own site: a tourist portal is somebody else's.
    /// </summary>
    public static Uri? Link(IReadOnlyList<HtmlLink> links, Uri home, string dataset) => Link(links, home, dataset, onlyByPath: false);

    /// <summary>
    /// The list itself, when the home page leads to one above it ("Vivere il comune", with a few places and a few events); null when
    /// the page is already the list, or links none.
    /// </summary>
    public static Uri? ListLink(IReadOnlyList<HtmlLink> links, Uri page, string dataset) =>
        Parts(page) is [.., var last] && (dataset == Places ? PlacesPathRegex() : EventsPathRegex()).IsMatch(last) ? null : Link(links, page, dataset, onlyByPath: true);

    private static Uri? Link(IReadOnlyList<HtmlLink> links, Uri home, string dataset, bool onlyByPath)
    {
        var (byText, byPath) = dataset == Places ? (PlacesTextRegex(), PlacesPathRegex()) : (EventsTextRegex(), EventsPathRegex());
        return links
            .Where(l => HtmlLinks.SameSite(l.Url.Host, home.Host) && !HtmlLinks.SamePage(l.Url, home))
            .Select(l => (l.Url, Parts: Parts(l.Url), Text: Loading.Slugs.Of(l.Text, int.MaxValue).Replace('-', ' ')))
            .Where(l => !l.Parts.SkipLast(1).Any(p => LabelRegex().IsMatch(p)))
            .Select(l => (l.Url, Text: byText.IsMatch(l.Text), Path: l.Parts.Length > 0 && byPath.IsMatch(l.Parts[^1])))
            .Where(l => l.Path || (l.Text && !onlyByPath))
            .OrderByDescending(l => l.Path)
            .ThenByDescending(l => l.Text)
            .Select(l => WithoutFragment(l.Url))
            .FirstOrDefault();
    }

    /// <summary>What a page lists of a dataset.</summary>
    public static (ServiceOutcome Outcome, int? Items, bool IsTotal) Read(string html, Uri page, string dataset)
    {
        var (total, none, one) = dataset == Places ? (PlacesTotalRegex(), NoPlaceRegex(), OnePlaceRegex()) : (EventsTotalRegex(), NoEventRegex(), OneEventRegex());
        var text = HtmlLinks.VisibleText(html);
        if (total.Match(text) is { Success: true } said)
        {
            var count = int.Parse(said.Groups[1].Value, CultureInfo.InvariantCulture);
            return count > 0 ? (ServiceOutcome.Found, count, true) : (ServiceOutcome.Empty, 0, true);
        }

        if (none.IsMatch(text))
        {
            return (ServiceOutcome.Empty, 0, true);
        }

        var own = HtmlLinks.Anchors(html, page).Select(l => l.Url).Where(u => HtmlLinks.SameSite(u.Host, page.Host) && !HtmlLinks.SamePage(u, page)).ToList();
        var items = own.Select(u => Item(u, one)).OfType<string>().Distinct(StringComparer.Ordinal).Count();
        if (items > 0)
        {
            return (ServiceOutcome.Found, items, false);
        }

        if (dataset == Places && own.Exists(u => IsKindOfPlace(u, page)))
        {
            return (ServiceOutcome.Found, null, false);
        }

        return NoResultRegex().IsMatch(text) ? (ServiceOutcome.Empty, 0, true) : (ServiceOutcome.Unclear, null, false);
    }

    /// <summary>
    /// OpenCity fills the list by JavaScript, but writes the kinds of places it has: "/Luoghi/(view)/Centri per la cultura". ComWeb gives each
    /// kind a page beside the list: "/vivere-il-comune/sport", with "/vivere-il-comune/vivere-luoghi".
    /// </summary>
    private static bool IsKindOfPlace(Uri url, Uri page) =>
        Parts(url) is [.., "luoghi", "(view)", { Length: > 0 }]
        || (Parts(page) is [.. var above, "vivere-luoghi"] && Parts(url) is [.. var beside, "scheda" or "cosa-vedere" or "sport" or "cultura" or "scuole" or "strutture-sanitarie"] && above.SequenceEqual(beside));

    /// <summary>What tells a place from the others, for the address of its sheet; null for any other address.</summary>
    public static string? PlaceItem(Uri url) => Item(url, OnePlaceRegex());

    /// <summary>What tells an item from the others, for the address of one; null for any other address.</summary>
    private static string? Item(Uri url, Regex one)
    {
        var parts = Parts(url);
        for (var i = 0; i < parts.Length - 1; i++)
        {
            if (one.IsMatch(parts[i]))
            {
                return NotAnItemRegex().IsMatch(parts[i + 1]) ? null : string.Join('/', parts[..(i + 2)]);
            }
        }

        return parts.Length > 0 && one.IsMatch(parts[^1]) && IdRegex().Match(url.Query.TrimStart('?')) is { Success: true } id ? $"{parts[^1]}?{id.Value.TrimStart('&').ToLowerInvariant()}" : null;
    }

    /// <summary>The parts of the path, in lower case, the last without its extension.</summary>
    private static string[] Parts(Uri url)
    {
        var parts = Uri.UnescapeDataString(url.AbsolutePath).ToLowerInvariant().Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 0)
        {
            parts[^1] = ExtensionRegex().Replace(parts[^1], "");
        }

        return parts;
    }

    [GeneratedRegex(@"\.(?:html?|aspx?|php)$", RegexOptions.CultureInvariant)]
    private static partial Regex ExtensionRegex();

    private static Uri WithoutFragment(Uri url) => url.Fragment.Length == 0 ? url : new Uri(url.GetLeftPart(UriPartial.Query));
}
