using System.Globalization;
using System.Text.RegularExpressions;
using ItalianOpenData.Survey;

namespace ItalianOpenData.Services;

/// <summary>A kind of place a municipality has, and where its site speaks of it. Never the name of the place, nor its opening hours: who opens the page reads them.</summary>
/// <param name="Kind">One of <see cref="PlaceSheets.Kinds"/>, or of <see cref="WasteServices.Kinds"/>.</param>
/// <param name="Url">The sheet of the place when there is one; with several, the page of the kind, or the whole list.</param>
/// <param name="Items">How many; null when the page shows only some.</param>
/// <param name="Year">Of a notice about the collection of the waste (<see cref="WasteServices"/>); null for a page that lasts, and for the places.</param>
public sealed record PlaceSheet(string Kind, string Url, int? Items, int? Year = null);

/// <summary>
/// The sheets of the places that people look for, among the links of the page of the places. That page is opened anyway; only a WordPress site,
/// which shows the first few, is also asked for the addresses it lists for the search engines. Two platforms have a way of their own (<see cref="PlaceIndexes"/>).
/// </summary>
public static partial class PlaceSheets
{
    /// <summary>What a name begins with, for each kind, in the order they are shown.</summary>
    private static readonly IReadOnlyList<(string Kind, Regex Name)> Names =
    [
        ("cemetery", CemeteryRegex()),
        ("library", LibraryRegex()),
        ("town_hall", TownHallRegex()),
        ("recycling_centre", RecyclingRegex()),
        ("sports", SportsRegex()),
        ("museum", MuseumRegex()),
        ("theatre", TheatreRegex()),
        ("park", ParkRegex()),
    ];

    public static readonly IReadOnlyList<string> Kinds = [.. Names.Select(n => n.Kind)];

    // A name is recognised by how it begins: "Chiesa del cimitero" and "Parcheggio della biblioteca" are something else.
    [GeneratedRegex(@"^(?:(?:il|i|nuovo) )?cimiter[oi]\b", RegexOptions.CultureInvariant)]
    private static partial Regex CemeteryRegex();

    [GeneratedRegex(@"^(?:(?:la|le|nuova) )?(?:bibliotec(?:a|he)|mediateca)\b", RegexOptions.CultureInvariant)]
    private static partial Regex LibraryRegex();

    [GeneratedRegex(@"^(?:il )?(?:municipio|(?:palazzo|sede|casa) (?:del |della |di )?(?:municipio|municipal[ei]|comun(?:al)?e|citta|civic[oa]))\b(?! (?:vecchi|antic|storic))", RegexOptions.CultureInvariant)]
    private static partial Regex TownHallRegex();

    [GeneratedRegex(@"^(?:l )?(?:ecocentro|eco centro|ecostazione|isol[ae] ecologic(?:a|he)|(?:stazione|piattaforma|area) ecologica|ricicleria|centr[oi] (?:comunal[ei] )?(?:di |per la )?raccolta)\b(?!.*(?:sfollat|emergenz|popolazione|animal|protezione))", RegexOptions.CultureInvariant)]
    private static partial Regex RecyclingRegex();

    [GeneratedRegex(@"^(?:impiant[oi] sportiv[oi]|centr[oi] sportiv[oi]|struttur[ae] sportiv[ae]|camp[oi] (?:sportiv[oi]|polivalent[ei]|(?:da|di) (?:calc|basket|tennis|padel|atletica|rugby|pallavolo|gioco))|palestr[ae]\b|piscin[ae]\b|palazzetto|palasport|stadio\b|bocciodromo|pista di atletica)", RegexOptions.CultureInvariant)]
    private static partial Regex SportsRegex();

    [GeneratedRegex(@"^(?:il )?(?:muse[oi]|museale|ecomuseo|casa museo|polo museale|pinacoteca|galleria (?:civica|comunale|d arte))\b", RegexOptions.CultureInvariant)]
    private static partial Regex MuseumRegex();

    [GeneratedRegex(@"^(?:il )?(?:teatr[oi]|auditorium|cine ?teatro|cinema teatro)\b", RegexOptions.CultureInvariant)]
    private static partial Regex TheatreRegex();

    [GeneratedRegex(@"^(?:il )?(?:parc(?:o|hi)|giardin[oi]|villa comunale)\b(?!.*(?:archeologic|eolic|fotovolt|commerciale|infanzia|nazional|regional|tecnologic|industrial))", RegexOptions.CultureInvariant)]
    private static partial Regex ParkRegex();

    /// <summary>"Sede Biblioteca comunale", "Sede del Museo civico".</summary>
    [GeneratedRegex(@"^sede (?:del(?:la|lo)? |di )?", RegexOptions.CultureInvariant)]
    private static partial Regex SeatRegex();

    /// <summary>A draft WordPress saved by itself, which some sites list among the sheets.</summary>
    [GeneratedRegex(@"^\d+-(?:autosave|revision)-v\d+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DraftRegex();

    /// <summary>"Cimitero (1)": the page of a kind, with how many it has.</summary>
    [GeneratedRegex(@"\((\d{1,4})\)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex HowManyRegex();

    /// <summary>"/tipi_luogo/cimitero", "/tipo-luogo/cimitero", "/luoghi-tipi/biblioteca", "/Luoghi/(view)/Biblioteche".</summary>
    [GeneratedRegex(@"/(?:tip[io][-_](?:di[-_])?luog[oh]i?|luoghi[-_]tipi|luoghi/\(view\))/[^/]+/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KindPageRegex();

    [GeneratedRegex(@"<loc>\s*(?:<!\[CDATA\[)?\s*([^<\]\s]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LocationRegex();

    /// <summary>The kind of place a name is of; null for all the others.</summary>
    public static string? KindOf(string name)
    {
        var words = Loading.Slugs.Of(name, int.MaxValue).Replace('-', ' ');
        return Kind(words) ?? (SeatRegex().Match(words) is { Success: true } seat && Kind(words[seat.Length..]) is "cemetery" or "library" or "museum" or "theatre" ? Kind(words[seat.Length..]) : null);

        static string? Kind(string words) => Names.FirstOrDefault(n => n.Name.IsMatch(words)).Kind;
    }

    /// <summary>The maps a WordPress site can have of its places: its own, and that of the commonest plug-in. None for the other sites.</summary>
    public static IReadOnlyList<Uri> MapsOf(string html, Uri page) => html.Contains("/wp-content/", StringComparison.OrdinalIgnoreCase)
        ? [new Uri(page, "/wp-sitemap-posts-luogo-1.xml"), new Uri(page, "/luogo-sitemap.xml")]
        : [];

    /// <summary>The sheets a map lists; the page of the whole list, which is often there too, is not one.</summary>
    public static IReadOnlyList<Uri> InMap(string xml, Uri page) => LocationRegex().Matches(xml)
        .Select(m => Uri.TryCreate(WebUtilityDecode(m.Groups[1].Value), UriKind.Absolute, out var url) ? url : null)
        .OfType<Uri>()
        .Where(u => IsWeb(u) && HtmlLinks.SameSite(u.Host, page.Host) && !HtmlLinks.SamePage(u, page) && ServicePageFinder.PlaceItem(u) is not null && !DraftRegex().IsMatch(LastPart(u)))
        .ToList();

    /// <param name="total">How many places there are in all, when the page says so.</param>
    /// <param name="map">The sheets in the map of the site, which are all of them; null when there is no map.</param>
    public static IReadOnlyList<PlaceSheet> Find(string html, Uri page, int? total, IReadOnlyList<Uri>? map)
    {
        var sheets = new Dictionary<string, (Uri Url, string? Kind)>(StringComparer.Ordinal);
        var kinds = new Dictionary<string, (Uri Url, int? Items)>(StringComparer.Ordinal);
        foreach (var link in HtmlLinks.Anchors(html, page).Where(l => IsWeb(l.Url) && HtmlLinks.SameSite(l.Url.Host, page.Host) && !HtmlLinks.SamePage(l.Url, page)))
        {
            var many = HowManyRegex().Match(link.Text);
            if (many.Success || KindPageRegex().IsMatch(Uri.UnescapeDataString(link.Url.AbsolutePath)))
            {
                if (KindOf(many.Success ? link.Text[..many.Index] : link.Text) is { } whole && (many.Success ? ServicePageFinder.PlaceItem(link.Url) is not null : true))
                {
                    kinds.TryAdd(whole, (WithoutFragment(link.Url), many.Success ? int.Parse(many.Groups[1].Value, CultureInfo.InvariantCulture) : null));
                }
            }
            else if (ServicePageFinder.PlaceItem(link.Url) is { } item)
            {
                // A sheet has more links: its name, "Leggi di più", its picture.
                var kind = KindOf(link.Text) ?? KindOf(LastPart(link.Url));
                if (!sheets.TryGetValue(item, out var known) || known.Kind is null)
                {
                    sheets[item] = (WithoutFragment(link.Url), kind);
                }
            }
        }

        var isAll = map is not null || total == sheets.Count;
        var byKind = (map is null ? sheets.Values : map.DistinctBy(u => ServicePageFinder.PlaceItem(u)!).Select(u => (Url: u, Kind: KindOf(LastPart(u)) ?? sheets.GetValueOrDefault(ServicePageFinder.PlaceItem(u)!).Kind)))
            .Where(s => s.Kind is not null).ToLookup(s => s.Kind!, s => s.Url, StringComparer.Ordinal);
        var found = new List<PlaceSheet>();
        foreach (var kind in Kinds)
        {
            var own = byKind[kind].ToList();
            if (kinds.TryGetValue(kind, out var whole) && (whole.Items is > 0 || (whole.Items is null && !(isAll && own.Count == 1))))
            {
                found.Add(new PlaceSheet(kind, whole.Url.AbsoluteUri, whole.Items ?? (isAll && own.Count > 0 ? own.Count : null)));
            }
            else if (own.Count > 0)
            {
                found.Add(new PlaceSheet(kind, (own.Count == 1 ? own[0] : WithoutFragment(page)).AbsoluteUri, isAll ? own.Count : null));
            }
        }

        return found;
    }

    private static bool IsWeb(Uri url) => url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps;

    private static string LastPart(Uri url) => Uri.UnescapeDataString(url.AbsolutePath.TrimEnd('/').Split('/')[^1]);

    private static string WebUtilityDecode(string text) => System.Net.WebUtility.HtmlDecode(text);

    private static Uri WithoutFragment(Uri url) => url.Fragment.Length == 0 ? url : new Uri(url.GetLeftPart(UriPartial.Query));
}
