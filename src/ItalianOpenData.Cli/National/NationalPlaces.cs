using ItalianOpenData.Loading;
using ItalianOpenData.Transit;

namespace ItalianOpenData.National;

/// <summary>
/// Finds the municipality of the index an item is in. A ministry can go on using the code of a province that was changed, or of
/// a municipality that merged: then the table of the former codes says where it is, or the name, if only one municipality has
/// it. The position comes last: the lists put a few items in the municipality next door.
/// </summary>
public sealed class NationalPlaces
{
    /// <summary>The regions as the publishers number them, by the first part of their name.</summary>
    public static readonly string[] Regions =
    [
        "Piemonte", "Valle d'Aosta", "Lombardia", "Trentino-Alto Adige", "Veneto", "Friuli-Venezia Giulia", "Liguria", "Emilia-Romagna", "Toscana", "Umbria",
        "Marche", "Lazio", "Abruzzo", "Molise", "Campania", "Puglia", "Basilicata", "Calabria", "Sicilia", "Sardegna",
    ];

    /// <summary>They do what a region does, and have lists of their own.</summary>
    public static readonly string[] AutonomousProvinces = ["Bolzano", "Trento"];

    private readonly HashSet<string> _known;
    private readonly Dictionary<string, string> _regions;
    private readonly ILookup<string, (string IstatCode, string? Region)> _names;
    private readonly ILookup<string, (string IstatCode, string? Region)> _otherNames;
    private readonly IReadOnlyDictionary<string, string> _former;
    private readonly IReadOnlyDictionary<string, string> _regionOfProvince;
    private readonly MunicipalityMap _map;

    /// <param name="municipalities">The code, the name and the region of every municipality of the index.</param>
    /// <param name="former">What the lists can still call them.</param>
    /// <param name="regionOfProvince">The region of each province by its two letters, for a list that has only those.</param>
    public NationalPlaces(IEnumerable<(string IstatCode, string Name, string Region)> municipalities, FormerCodes former, MunicipalityMap map, IReadOnlyDictionary<string, string>? regionOfProvince = null)
    {
        _regionOfProvince = regionOfProvince ?? new Dictionary<string, string>();
        var all = municipalities.ToList();
        (_former, _map) = (former.Codes, map);
        _known = all.Select(m => m.IstatCode).ToHashSet(StringComparer.Ordinal);
        _names = all.ToLookup(m => Slug(m.Name), m => (m.IstatCode, RegionKey(m.Region)), StringComparer.Ordinal);
        _regions = all.ToDictionary(m => m.IstatCode, m => m.Region, StringComparer.Ordinal);
        _otherNames = former.Names.Where(n => _known.Contains(n.Into)).ToLookup(n => Slug(n.Name), n => (n.Into, RegionKey(n.Region ?? _regions[n.Into])), StringComparer.Ordinal);
    }

    public string? Find(NationalItem item) =>
        (item is { CodeOfIpa: true, IstatCode: { } code, Place: { } own } && _names[Slug(own)].ToList() is [var named] && named.IstatCode.AsSpan(0, 3).SequenceEqual(code.AsSpan(0, Math.Min(3, code.Length))) ? named.IstatCode : null)
        ?? Known(item.IstatCode)
        ?? InRegion(Known(item.CadastralCode is { } cadastral ? _map.OfCadastralCode(cadastral) : null), item.Region)
        ?? (item.Place is { } name ? OfName(name, RegionKey(item.Region ?? (item.Province is { } province ? _regionOfProvince.GetValueOrDefault(province) : null))) : null)
        ?? (item is { Place: { } only, Province: not null } ? OfName(only, null) : null) // typed by hand, "BIELLA (BL)": a name that no other has says enough
        ?? Known(item.Position is { } p ? _map.Find(p.Latitude, p.Longitude) : null);

    /// <summary>
    /// The municipality a company of these provinces calls with this name. It can add the zone ("Rosolina Mare"), or write only the
    /// first words ("Breda" for Breda di Piave): they are enough when no other municipality there begins with them.
    /// </summary>
    /// <param name="provinces">The first three digits of the ISTAT codes.</param>
    public string? InProvinces(string name, IReadOnlyList<string> provinces)
    {
        var slug = Slug(name);
        return slug.Length == 0 ? null
            : Only(_names.Where(n => n.Key == slug)) ?? Only(_otherNames.Where(n => n.Key == slug))
            ?? Only(_names.Where(n => slug.StartsWith(n.Key + "-", StringComparison.Ordinal) && Here(n).Any()).OrderByDescending(n => n.Key.Length).Take(1))
            ?? Only(_names.Where(n => n.Key.StartsWith(slug + "-", StringComparison.Ordinal)));

        IEnumerable<string> Here(IEnumerable<(string IstatCode, string? Region)> found) => found.Select(m => m.IstatCode).Where(code => provinces.Contains(code[..3]));

        string? Only(IEnumerable<IEnumerable<(string IstatCode, string? Region)>> found) => found.SelectMany(Here).Distinct(StringComparer.Ordinal).Take(2).ToList() is [var one] ? one : null;
    }

    /// <summary>Whether this is the name of the municipality: with another code, it only changed its province.</summary>
    public bool IsNamed(string istatCode, string? name) => name is not null && _names[Slug(name)].Any(m => m.IstatCode == istatCode);

    /// <summary>A code typed wrong is the one of another municipality, mostly far away: the region of the item tells.</summary>
    private string? InRegion(string? code, string? region) => code is null || region is null || RegionKey(_regions[code]) == RegionKey(region) ? code : null;

    private string? Known(string? code) =>
        code is null ? null
        : _known.Contains(code) ? code
        : _former.GetValueOrDefault(code) is { } today && _known.Contains(today) ? today
        : null;

    /// <summary>The municipality with this name, when there is only one; in this region, if it is given.</summary>
    private string? OfName(string name, string? region)
    {
        // Where two languages are official a list can have both names ("BOLZANO/BOZEN"), and the index only the Italian one.
        return Only(_names[Slug(name)]) ?? Only(_otherNames[Slug(name)])
            ?? (name.IndexOf('/', StringComparison.Ordinal) is > 0 and var slash ? OfName(name[..slash], region) : null);

        string? Only(IEnumerable<(string IstatCode, string? Region)> found) =>
            found.Where(m => region is null || m.Region is null || m.Region == region).Select(m => m.IstatCode).Distinct(StringComparer.Ordinal).ToList() is [var one] ? one : null;
    }

    private static string Slug(string name) => Slugs.Of(name, int.MaxValue);

    /// <summary>The first letters: enough to tell the regions apart, whatever follows ("LOMBARDIA 2", "Trentino-Alto Adige/Südtirol").</summary>
    private static string? RegionKey(string? region) => region is not null && Slug(region) is { Length: > 0 } slug ? slug[..Math.Min(5, slug.Length)] : null;
}
