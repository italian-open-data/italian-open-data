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
    private readonly HashSet<string> _known;
    private readonly Dictionary<string, string> _names;
    private readonly IReadOnlyDictionary<string, string> _former;
    private readonly MunicipalityMap _map;

    /// <param name="municipalities">The code and the name of every municipality of the index.</param>
    /// <param name="former">The codes no longer in use, each with the one of today.</param>
    public NationalPlaces(IEnumerable<(string IstatCode, string Name)> municipalities, IReadOnlyDictionary<string, string> former, MunicipalityMap map)
    {
        var all = municipalities.ToList();
        (_former, _map) = (former, map);
        _known = all.Select(m => m.IstatCode).ToHashSet(StringComparer.Ordinal);
        _names = all.GroupBy(m => Slugs.Of(m.Name, int.MaxValue), StringComparer.Ordinal).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single().IstatCode, StringComparer.Ordinal);
    }

    public string? Find(NationalItem item) =>
        Known(item.IstatCode)
        ?? Known(item.CadastralCode is { } cadastral ? _map.OfCadastralCode(cadastral) : null)
        ?? (item.Place is { } name ? _names.GetValueOrDefault(Slugs.Of(name, int.MaxValue)) : null)
        ?? Known(item.Position is { } p ? _map.Find(p.Latitude, p.Longitude) : null);

    private string? Known(string? code) =>
        code is null ? null
        : _known.Contains(code) ? code
        : _former.GetValueOrDefault(code) is { } today && _known.Contains(today) ? today
        : null;
}
