using System.Text.Json;

namespace ItalianOpenData.Transit;

/// <summary>
/// Says in which municipality a point is, from the boundaries that ISTAT publishes, as openpolis distributes them in
/// GeoJSON (https://github.com/openpolis/geojson-italy, CC BY 4.0). They are downloaded when a timetable is to be read,
/// and not kept.
/// </summary>
public sealed class MunicipalityMap
{
    /// <summary>A commit and not a branch: a new edition of the boundaries is a choice of ours. This one is of 2026.</summary>
    public const string Address = "https://raw.githubusercontent.com/openpolis/geojson-italy/ba3347df3a53352891109f8198c597a0273684c0/geojson/limits_IT_municipalities.geojson";

    /// <summary>
    /// A stop on a pier, or beside a boundary drawn a little off, is given to the municipality this near, in metres.
    /// </summary>
    private const double Tolerance = 300;

    private const double Cell = 0.1; // degrees
    private const double MetresPerDegree = 111_320;

    private readonly List<Area> _areas = [];
    private readonly Dictionary<(int, int), List<Area>> _cells = [];
    private readonly Dictionary<string, string> _cadastral = new(StringComparer.Ordinal);

    private sealed record Area(string IstatCode, List<double[]> Rings); // longitude, latitude, longitude…

    public int Count => _areas.Count;

    /// <summary>Reads the boundaries; stops with <see cref="InvalidDataException"/> when they are not what we expect.</summary>
    public static MunicipalityMap Parse(ReadOnlyMemory<byte> geoJson)
    {
        var map = new MunicipalityMap();
        try
        {
            using var json = JsonDocument.Parse(geoJson);
            foreach (var feature in json.RootElement.GetProperty("features").EnumerateArray())
            {
                var properties = feature.GetProperty("properties");
                var code = properties.GetProperty("com_istat_code").GetString();
                var geometry = feature.GetProperty("geometry");
                var coordinates = geometry.GetProperty("coordinates");
                var polygons = geometry.GetProperty("type").GetString() == "Polygon" ? [coordinates] : coordinates.EnumerateArray().ToArray();
                map.Add(new Area(
                    code is { Length: 6 } ? code : throw new InvalidDataException($"'{code}' is not the code of a municipality"),
                    polygons.SelectMany(p => p.EnumerateArray()).Select(Ring).ToList()));
                if (properties.TryGetProperty("com_catasto_code", out var cadastral) && cadastral.GetString() is { Length: > 0 } key)
                {
                    map._cadastral[key] = code;
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException($"the boundaries of the municipalities cannot be read: {ex.Message}", ex);
        }

        return map;

        static double[] Ring(JsonElement ring) => ring.EnumerateArray().SelectMany(point => new[] { point[0].GetDouble(), point[1].GetDouble() }).ToArray();
    }

    /// <summary>The ISTAT code of the municipality with this cadastral code ("C514"), the one of the tax numbers; null when there is none.</summary>
    public string? OfCadastralCode(string code) => _cadastral.GetValueOrDefault(code);

    /// <summary>The ISTAT code of the municipality of a point; null outside all of them.</summary>
    public string? Find(double latitude, double longitude)
    {
        if (!_cells.TryGetValue(CellOf(longitude, latitude), out var areas))
        {
            return null;
        }

        if (areas.Find(a => Contains(a, longitude, latitude)) is { } inside)
        {
            return inside.IstatCode;
        }

        var nearest = areas.Select(a => (Area: a, Distance: Distance(a, longitude, latitude))).MinBy(a => a.Distance);
        return nearest.Distance <= Tolerance ? nearest.Area.IstatCode : null;
    }

    private void Add(Area area)
    {
        _areas.Add(area);

        // Ring by ring: the islands of a municipality can be far from it. Wide enough for the points near the boundary.
        const double Margin = Tolerance / MetresPerDegree * 1.5;
        var cells = new HashSet<(int, int)>();
        foreach (var ring in area.Rings.Where(r => r.Length > 0))
        {
            var (west, south) = CellOf(Every(ring, 0).Min() - Margin, Every(ring, 1).Min() - Margin);
            var (east, north) = CellOf(Every(ring, 0).Max() + Margin, Every(ring, 1).Max() + Margin);
            for (var x = west; x <= east; x++)
            {
                for (var y = south; y <= north; y++)
                {
                    cells.Add((x, y));
                }
            }
        }

        foreach (var cell in cells)
        {
            if (!_cells.TryGetValue(cell, out var areas))
            {
                _cells[cell] = areas = [];
            }

            areas.Add(area);
        }

        static IEnumerable<double> Every(double[] ring, int first) => ring.Where((_, i) => i % 2 == first);
    }

    private static (int, int) CellOf(double longitude, double latitude) => ((int)Math.Floor(longitude / Cell), (int)Math.Floor(latitude / Cell));

    /// <summary>Counts the sides crossed going east: odd means inside. A hole, or a second polygon, counts by itself.</summary>
    private static bool Contains(Area area, double x, double y)
    {
        var inside = false;
        foreach (var ring in area.Rings)
        {
            for (int i = 0, j = ring.Length - 2; i < ring.Length; j = i, i += 2)
            {
                if (ring[i + 1] > y != ring[j + 1] > y && x < ((ring[j] - ring[i]) * (y - ring[i + 1]) / (ring[j + 1] - ring[i + 1])) + ring[i])
                {
                    inside = !inside;
                }
            }
        }

        return inside;
    }

    /// <summary>Metres to the nearest side, on a flat map: right enough at this distance.</summary>
    private static double Distance(Area area, double x, double y)
    {
        var scale = Math.Cos(y * Math.PI / 180);
        var nearest = double.MaxValue;
        foreach (var ring in area.Rings)
        {
            for (int i = 0, j = ring.Length - 2; i < ring.Length; j = i, i += 2)
            {
                var (ax, ay) = ((ring[j] - x) * scale, ring[j + 1] - y);
                var (dx, dy) = (((ring[i] - x) * scale) - ax, ring[i + 1] - y - ay);
                var length = (dx * dx) + (dy * dy);
                var along = length == 0 ? 0 : Math.Clamp(-((ax * dx) + (ay * dy)) / length, 0, 1);
                var (px, py) = (ax + (along * dx), ay + (along * dy));
                nearest = Math.Min(nearest, (px * px) + (py * py));
            }
        }

        return Math.Sqrt(nearest) * MetresPerDegree;
    }
}
