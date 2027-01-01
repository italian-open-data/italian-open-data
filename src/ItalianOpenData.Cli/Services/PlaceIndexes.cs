using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ItalianOpenData.Survey;
using ItalianOpenData.Web;

namespace ItalianOpenData.Services;

/// <summary>
/// The places of the two platforms whose page of the places does not list them.
/// <list type="bullet">
/// <item><b>OpenCity</b> shows a few and loads the others by JavaScript from the site's open data API, which its robots.txt allows by name
/// (<c>Allow: /api/opendata/v2/</c>): one request gives name, type and address of a hundred.</item>
/// <item><b>ComWeb</b> keeps them in the pages "Cultura", "Sport" and "Cosa vedere", and the town hall in a page of its own.</item>
/// </list>
/// The names are read to recognise the kind, and not kept.
/// </summary>
public static partial class PlaceIndexes
{
    private const int PerRequest = 100;

    /// <summary>The largest cities have a few hundred.</summary>
    private const int MaxRequests = 8;

    /// <summary>"/Vivere-il-comune/Luoghi" with these capitals is OpenCity's, "/it-it/vivere-il-comune/vivere-luoghi" ComWeb's.</summary>
    [GeneratedRegex(@"/Vivere-il-[Cc]omune/Luoghi/?$|/vivere-il-comune/vivere-luoghi/?$", RegexOptions.CultureInvariant)]
    private static partial Regex AddressRegex();

    [GeneratedRegex(@"/vivere-il-comune/(?:cultura|sport|cosa-vedere)/?$", RegexOptions.CultureInvariant)]
    private static partial Regex SectionRegex();

    [GeneratedRegex(@"/vivere-il-comune/scheda/?$", RegexOptions.CultureInvariant)]
    private static partial Regex TownHallRegex();

    [GeneratedRegex(@"\b(\d{1,4}) luogh?[io] trovat[io]\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TotalRegex();

    /// <summary>A place of one of the kinds, and the page that lists it with others.</summary>
    internal sealed record Place(string Kind, Uri Url, Uri List);

    /// <summary>Whether the address of a page of places is one of these platforms'.</summary>
    public static bool IsAddress(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var page) && AddressRegex().IsMatch(page.AbsolutePath);

    /// <summary>The places of a page of one of the two platforms; null for the others, and when the site does not give them.</summary>
    public static async Task<IReadOnlyList<PlaceSheet>?> FindAsync(PoliteFetcher web, string html, Uri page, CancellationToken cancellationToken) =>
        html.Contains("openpa_bootstrapitalia", StringComparison.Ordinal) ? await OpenCityAsync(web, page, cancellationToken)
        : html.Contains("ComWeb - www.epublic.it", StringComparison.Ordinal) ? await ComWebAsync(web, html, page, cancellationToken)
        : null;

    private static async Task<IReadOnlyList<PlaceSheet>?> OpenCityAsync(PoliteFetcher web, Uri page, CancellationToken cancellationToken)
    {
        var places = new List<Place>();
        for (var request = 0; request < MaxRequests; request++)
        {
            var query = $"classes [place] select-fields [metadata.name,data.type,extradata] limit {PerRequest}{(request > 0 ? $" offset {request * PerRequest}" : "")}";
            var answer = await web.GetAsync(new Uri(page, "/api/opendata/v2/content/search/" + Uri.EscapeDataString(query)), cancellationToken);
            if (!answer.Ok || OpenCity(answer.Html!, page) is not { } read)
            {
                return request == 0 ? null : Group(places, isAll: false);
            }

            places.AddRange(read.Places);
            if (read.Rows < PerRequest)
            {
                return Group(places, isAll: true);
            }
        }

        return Group(places, isAll: false);
    }

    /// <summary>An answer of the API, a row for each place: <c>["Biblioteca civica", ["Biblioteca"], {"urlAlias": "/Vivere-il-comune/Luoghi/Biblioteca-civica"}]</c>; null when it is something else.</summary>
    internal static (IReadOnlyList<Place> Places, int Rows)? OpenCity(string json, Uri page)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var places = new List<Place>();
            foreach (var row in document.RootElement.EnumerateArray().Where(r => r.ValueKind == JsonValueKind.Array && r.GetArrayLength() == 3))
            {
                if (Italian(row[0]) is { ValueKind: JsonValueKind.String } name && Italian(row[2]) is { ValueKind: JsonValueKind.Object } more
                    && more.TryGetProperty("urlAlias", out var alias) && alias.ValueKind == JsonValueKind.String && Uri.TryCreate(page, alias.GetString(), out var url) && HtmlLinks.SameSite(url.Host, page.Host)
                    && KindOf(name.GetString()!, Italian(row[1])) is { } kind)
                {
                    places.Add(new Place(kind, url, page));
                }
            }

            return (places, document.RootElement.GetArrayLength());
        }
        catch (JsonException)
        {
            return null;
        }

        // Where the site has more languages, each value is given for each of them.
        static JsonElement Italian(JsonElement value) => value.ValueKind == JsonValueKind.Object && value.TryGetProperty("ita-IT", out var italian) ? italian : value;
    }

    /// <summary>
    /// The name decides: among the places typed "Museo" there are churches and squares. The type only confirms a name that says it later,
    /// "Palazzo Barbieri - Municipio".
    /// </summary>
    private static string? KindOf(string name, JsonElement types)
    {
        if (PlaceSheets.KindOf(name) is { } kind)
        {
            return kind;
        }

        var typed = types.ValueKind == JsonValueKind.Array ? types.EnumerateArray().Where(t => t.ValueKind == JsonValueKind.String).Select(t => PlaceSheets.KindOf(t.GetString()!)).OfType<string>().ToList() : [];
        return typed.Count == 0 ? null : name.Split([" - ", " – ", "(", ":"], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(PlaceSheets.KindOf).FirstOrDefault(k => k is not null && typed.Contains(k));
    }

    private static async Task<IReadOnlyList<PlaceSheet>?> ComWebAsync(PoliteFetcher web, string html, Uri page, CancellationToken cancellationToken)
    {
        var links = HtmlLinks.Anchors(html, page).Where(l => HtmlLinks.SameSite(l.Url.Host, page.Host)).ToList();
        var places = new List<Place>();
        if (links.Find(l => TownHallRegex().IsMatch(l.Url.AbsolutePath) && PlaceSheets.KindOf(l.Text) == "town_hall") is { } townHall)
        {
            places.Add(new Place("town_hall", townHall.Url, page));
        }

        var isAll = true;
        var names = new HashSet<(string, string)>();
        foreach (var section in links.Select(l => l.Url).Where(u => SectionRegex().IsMatch(u.AbsolutePath)).DistinctBy(u => u.AbsolutePath))
        {
            if (await web.GetAsync(section, cancellationToken) is not { Ok: true } list)
            {
                isAll = false;
                continue;
            }

            var read = ComWeb(list.Html!, section);
            isAll &= read.IsAll;

            // A museum can be both in "Cultura" and in "Cosa vedere"; the building of the town hall is a sight, and has its page already.
            places.AddRange(read.Places.Where(p => p.Place.Kind != "town_hall" && names.Add((p.Place.Kind, p.Name))).Select(p => p.Place));
        }

        return Group(places, isAll);
    }

    /// <summary>The places of a section, each with its name to recognise it in another, and whether they are all.</summary>
    internal static (IReadOnlyList<(Place Place, string Name)> Places, bool IsAll) ComWeb(string html, Uri section)
    {
        var below = section.AbsolutePath.TrimEnd('/') + "/";
        var sheets = HtmlLinks.Anchors(html, section)
            .Where(l => HtmlLinks.SameSite(l.Url.Host, section.Host) && l.Url.AbsolutePath.StartsWith(below, StringComparison.Ordinal))
            .GroupBy(l => l.Url.AbsolutePath, StringComparer.Ordinal)
            .ToList();
        var places = sheets
            .Select(g => g.Select(l => (l.Url, l.Text, Kind: PlaceSheets.KindOf(l.Text))).FirstOrDefault(l => l.Kind is not null))
            .Where(l => l.Kind is not null)
            .Select(l => (new Place(l.Kind!, l.Url, section), Loading.Slugs.Of(l.Text, int.MaxValue)))
            .ToList();
        var total = TotalRegex().Match(HtmlLinks.VisibleText(html));
        return (places, !total.Success || int.Parse(total.Groups[1].Value, CultureInfo.InvariantCulture) <= sheets.Count);
    }

    /// <summary>One link for each kind: the sheet when there is one, the page that lists most of them when there are more.</summary>
    private static List<PlaceSheet> Group(List<Place> places, bool isAll)
    {
        var byKind = places.DistinctBy(p => p.Url).ToLookup(p => p.Kind, StringComparer.Ordinal);
        return PlaceSheets.Kinds.Where(byKind.Contains).Select(kind =>
        {
            var own = byKind[kind].ToList();
            var url = own.Count == 1 ? own[0].Url : own.GroupBy(p => p.List).MaxBy(g => g.Count())!.Key;
            return new PlaceSheet(kind, url.AbsoluteUri, isAll ? own.Count : null);
        }).ToList();
    }
}
