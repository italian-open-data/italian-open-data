using System.Globalization;
using System.IO.Compression;

namespace ItalianOpenData.Transit;

/// <summary>What a GTFS file says of its buses, once it is thrown away.</summary>
/// <param name="ValidFrom">The first day with a bus.</param>
/// <param name="Stops">The stops where a bus calls: where they are, and the lines that call there.</param>
public sealed record GtfsContent(DateOnly? ValidFrom, DateOnly? ValidUntil, int RouteCount, IReadOnlyList<GtfsStop> Stops);

/// <param name="Position">Null when the file gives no usable coordinates.</param>
/// <param name="Routes">Numbers of the lines, from 0.</param>
public sealed record GtfsStop((double Latitude, double Longitude)? Position, IReadOnlyCollection<int> Routes);

/// <summary>Reads the buses of a GTFS file (https://gtfs.org): stops, lines and days, not the times.</summary>
public static class GtfsReader
{
    /// <summary>The files inside may not be larger than this all together: a small archive can hide an endless one.</summary>
    private const long MaxUnpacked = 6L << 30;

    /// <summary>
    /// Buses: 3 and, in the extended list of types, 200-299 (coaches) and 700-899 (buses, trolleybuses); 11 is the
    /// trolleybus. A line that says no type is taken for a bus.
    /// </summary>
    public static bool IsBus(ReadOnlySpan<char> routeType) =>
        routeType.IsEmpty
        || (int.TryParse(routeType, NumberStyles.None, CultureInfo.InvariantCulture, out var type) && type is 3 or 11 or (>= 200 and <= 299) or (>= 700 and <= 899));

    /// <summary>Stops with <see cref="InvalidDataException"/>, in plain words, when it is not a GTFS file with buses.</summary>
    public static GtfsContent Read(Stream file)
    {
        ZipArchive archive;
        try
        {
            archive = new ZipArchive(file, ZipArchiveMode.Read);
        }
        catch (InvalidDataException)
        {
            throw new InvalidDataException("the address does not give a ZIP file");
        }

        using (archive)
        {
            if (archive.Entries.Sum(e => e.Length) > MaxUnpacked)
            {
                throw new InvalidDataException("the file is too large once unpacked");
            }

            return Read(archive);
        }
    }

    private static GtfsContent Read(ZipArchive archive)
    {
        var routes = new Dictionary<string, int>(StringComparer.Ordinal);
        Each(archive, "routes.txt", ["route_id"], ["route_type"], (row, c) =>
        {
            if (IsBus(row[c[1]]))
            {
                routes.TryAdd(row[c[0]].ToString(), routes.Count);
            }
        });

        var trips = new Dictionary<string, int>(StringComparer.Ordinal);
        var services = new HashSet<string>(StringComparer.Ordinal);
        var routeOf = routes.GetAlternateLookup<ReadOnlySpan<char>>();
        var serviceSet = services.GetAlternateLookup<ReadOnlySpan<char>>();
        Each(archive, "trips.txt", ["route_id", "service_id", "trip_id"], [], (row, c) =>
        {
            if (routeOf.TryGetValue(row[c[0]], out var route))
            {
                trips.TryAdd(row[c[2]].ToString(), route);
                serviceSet.Add(row[c[1]]);
            }
        });

        // The rows of a trip follow one another, almost always: it is looked up once.
        var calls = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
        var (tripOf, callsAt) = (trips.GetAlternateLookup<ReadOnlySpan<char>>(), calls.GetAlternateLookup<ReadOnlySpan<char>>());
        var used = new HashSet<int>();
        var (trip, tripRoute) = (string.Empty, -1);
        Each(archive, "stop_times.txt", ["trip_id", "stop_id"], [], (row, c) =>
        {
            if (!row[c[0]].SequenceEqual(trip))
            {
                trip = row[c[0]].ToString();
                tripRoute = tripOf.TryGetValue(trip, out var found) ? found : -1;
            }

            if (tripRoute < 0 || row[c[1]].IsEmpty)
            {
                return;
            }

            if (!callsAt.TryGetValue(row[c[1]], out var lines))
            {
                calls[row[c[1]].ToString()] = lines = [];
            }

            lines.Add(tripRoute);
            used.Add(tripRoute);
        });
        if (calls.Count == 0)
        {
            throw new InvalidDataException("the file has no bus stops");
        }

        var stops = new List<GtfsStop>();
        Each(archive, "stops.txt", ["stop_id"], ["stop_lat", "stop_lon"], (row, c) =>
        {
            if (callsAt.Remove(row[c[0]], out _, out var lines))
            {
                stops.Add(new GtfsStop(Position(row[c[1]], row[c[2]]), lines));
            }
        });
        stops.AddRange(calls.Values.Select(lines => new GtfsStop(null, lines))); // called at, and not among the stops

        var (from, until) = Days(archive, services);
        return new GtfsContent(from, until, used.Count, stops);
    }

    /// <summary>The first and the last day of these services, from the weekly calendar and the days added one by one.</summary>
    private static (DateOnly? From, DateOnly? Until) Days(ZipArchive archive, HashSet<string> services)
    {
        DateOnly? from = null, until = null;
        var known = services.GetAlternateLookup<ReadOnlySpan<char>>();
        void Include(DateOnly? day)
        {
            if (day is { } d)
            {
                from = from is null || d < from ? d : from;
                until = until is null || d > until ? d : until;
            }
        }

        string[] week = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];
        Each(archive, "calendar.txt", ["service_id", "start_date", "end_date"], week, (row, c) =>
        {
            var runs = false;
            for (var i = 3; i < c.Length; i++)
            {
                runs |= row[c[i]].SequenceEqual("1");
            }

            if (runs && known.Contains(row[c[0]]) && Day(row[c[1]]) is { } first && Day(row[c[2]]) is { } last && first <= last)
            {
                Include(first);
                Include(last);
            }
        }, optional: true);
        Each(archive, "calendar_dates.txt", ["service_id", "date", "exception_type"], [], (row, c) =>
        {
            if (row[c[2]].SequenceEqual("1") && known.Contains(row[c[0]]))
            {
                Include(Day(row[c[1]]));
            }
        }, optional: true);

        // 1970 or 2999 stand for "always": they say nothing.
        return (from?.Year < 2000 ? null : from, until?.Year >= 2100 ? null : until);
    }

    private static DateOnly? Day(ReadOnlySpan<char> text) =>
        DateOnly.TryParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    private static (double, double)? Position(ReadOnlySpan<char> latitude, ReadOnlySpan<char> longitude) =>
        double.TryParse(latitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var lat)
        && double.TryParse(longitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var lon)
        && double.IsFinite(lat) && double.IsFinite(lon) ? (lat, lon) : null;

    /// <summary>Goes through a table; <paramref name="row"/> gets the numbers of the needed columns, then of the wished ones (-1: absent).</summary>
    private static void Each(ZipArchive archive, string name, string[] needed, string[] wished, Action<CsvRows, int[]> row, bool optional = false)
    {
        // Some publishers put the tables in a folder of the archive.
        if (archive.Entries.FirstOrDefault(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } entry)
        {
            if (optional)
            {
                return;
            }

            throw new InvalidDataException($"not a GTFS file: {name} is missing");
        }

        using var text = new StreamReader(entry.Open());
        var rows = new CsvRows(text);
        if (!rows.Read())
        {
            return;
        }

        var columns = needed.Concat(wished).Select(rows.Column).ToArray();
        if (Array.IndexOf(columns, -1, 0, needed.Length) is >= 0 and var missing)
        {
            throw new InvalidDataException($"not a GTFS file: {name} has no {needed[missing]}");
        }

        while (rows.Read())
        {
            row(rows, columns);
        }
    }
}
