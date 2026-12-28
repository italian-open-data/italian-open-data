using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ItalianOpenData.Transit;

namespace ItalianOpenData.National;

/// <summary>One thing of a list, and what the list says of where it is.</summary>
/// <param name="FormerKind">The kind when the list has it under a code no longer in use; null: the same.</param>
/// <param name="Amount">How many it stands for: the residents of a municipality are one row.</param>
/// <param name="CodeOfIpa">The publisher takes the code from IndicePA, which gives the one of Rifiano to Caines too: the name can say that it is another municipality of the province.</param>
/// <param name="Province">Its two letters, where the list has no region.</param>
/// <param name="Key">What makes it one: two rows with the same key, kind and municipality count once.</param>
public sealed record NationalItem(string Kind, string Key, string? IstatCode, string? CadastralCode, string? Place, (double Latitude, double Longitude)? Position, string? FormerKind = null, string? Region = null, int Amount = 1, bool CodeOfIpa = false, string? Province = null);

/// <summary>
/// Reads the national lists. Of every row only the place, the kind and a key to count with are looked at: never the name
/// of the owner or of a candidate, an address to write to, a tax number.
/// </summary>
public static partial class NationalReaders
{
    /// <summary>To be raised when a reader learns something: every list is then read again at once.</summary>
    public const int Version = 3;

    public static IEnumerable<NationalItem> Read(NationalReader reader, byte[] file, DateOnly today)
    {
        if (reader == NationalReader.Votes)
        {
            return VoteFiles.Municipalities(file).Select(m => new NationalItem("vote", m.Name, null, null, m.Name, null, null, m.Region));
        }

        if (reader == NationalReader.Employees)
        {
            return StaffAccounts.Employees(file);
        }

        if (reader is NationalReader.Residents or NationalReader.PopulationChanges)
        {
            return Population(file, reader);
        }

        if (reader == NationalReader.Taxpayers)
        {
            return Taxpayers(file);
        }

        if (reader == NationalReader.TrafficZones)
        {
            return TrafficZones(PdfText.Lines(file));
        }

        if (reader == NationalReader.Parking)
        {
            return CarParks(file).Where(p => p.Last.AddDays(DaysStill) >= today).Select(p => new NationalItem(Parking, p.Code, null, null, null, p.Position));
        }

        if (reader == NationalReader.Charging)
        {
            // Some networks list every column, others every socket: what stands in the same ten metres is one station.
            return LiveStations(file).Where(p => p.Last.AddDays(DaysStill) >= today)
                .Select(p => new NationalItem(Charging, p.Position is var (north, east) ? string.Create(CultureInfo.InvariantCulture, $"{north:F4} {east:F4}") : p.Code, null, null, null, p.Position));
        }

        return Read(reader, new StreamReader(new MemoryStream(file, writable: false), Encoding.UTF8), today);
    }

    private static IEnumerable<NationalItem> Read(NationalReader reader, TextReader text, DateOnly today) => reader switch
    {
        NationalReader.Pharmacies => Pharmacies(text, today),
        NationalReader.Schools => Schools(text),
        NationalReader.Waste => PerMunicipality(text, "Dato riferito a"),
        NationalReader.Projects => Projects(text),
        NationalReader.FuelStations => FuelStations(text),
        NationalReader.Markets => Markets(text),
        NationalReader.WifiHotspots => WifiHotspots(text),
        NationalReader.Defibrillators => Defibrillators(text),
        NationalReader.SeismicZones => SeismicZones(text),
        NationalReader.Hospitals => Hospitals(text),
        NationalReader.Broadband => Broadband(text),
        _ => PerMunicipality(text, "Numero di comuni"),
    };

    /// <summary>
    /// The pharmacies open today. The list keeps the closed ones, and one row for every past owner or address, each with the
    /// first and the last day it was good for.
    /// </summary>
    private static IEnumerable<NationalItem> Pharmacies(TextReader text, DateOnly today)
    {
        var rows = new CsvRows(text, ';');
        var (id, code, place, from, until, kind, latitude, longitude) = rows.Read()
            ? (Need(rows, "cod_farmacia"), Need(rows, "cod_comune"), Need(rows, "comune"), Need(rows, "data_inizio_validita"), Need(rows, "data_fine_validita"), Need(rows, "descrizione_tipologia"), Need(rows, "latitudine"), Need(rows, "longitudine"))
            : throw new InvalidDataException("the file is empty");
        while (rows.Read())
        {
            if (Day(rows[from]) > today || Day(rows[until]) < today)
            {
                continue;
            }

            var position = Degrees(rows[latitude]) is { } north && Degrees(rows[longitude]) is { } east ? (north, east) : ((double, double)?)null;
            yield return new NationalItem(rows[kind].StartsWith("dispensario", StringComparison.OrdinalIgnoreCase) ? "dispensary" : "pharmacy", rows[id].ToString(), rows[code].ToString(), null, rows[place].ToString(), position);
        }

        static DateOnly? Day(ReadOnlySpan<char> day) => DateOnly.TryParseExact(day, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

        static double? Degrees(ReadOnlySpan<char> number) => double.TryParse(number.ToString().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d != 0 ? d : null;
    }

    /// <summary>
    /// The places where there are lessons, one for each level. Left out: the offices (an institute that groups the schools of
    /// an area, its seat), the schools inside prisons and hospitals. The courses of a school, and its evening ones, have a code
    /// each at the same address: they are one place.
    /// </summary>
    private static IEnumerable<NationalItem> Schools(TextReader text)
    {
        var rows = new CsvRows(text);
        var (id, code, place, address, type) = rows.Read()
            ? (Need(rows, "CODICESCUOLA"), Need(rows, "CODICECOMUNESCUOLA"), Need(rows, "DESCRIZIONECOMUNE"), Need(rows, "INDIRIZZOSCUOLA"), Need(rows, "DESCRIZIONETIPOLOGIAGRADOISTRUZIONESCUOLA"))
            : throw new InvalidDataException("the file is empty");
        var (lessons, features) = (rows.Column("SEDESCOLASTICA"), rows.Column("DESCRIZIONECARATTERISTICASCUOLA")); // not in every list
        while (rows.Read())
        {
            if (Level(rows[type]) is not { } level || rows[lessons].Equals("NO", StringComparison.OrdinalIgnoreCase)
                || rows[features].Contains("CARCERARI", StringComparison.OrdinalIgnoreCase) || rows[features].Contains("OSPEDALIERO", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var where = Loading.Slugs.Of(rows[address].ToString(), int.MaxValue);
            yield return new NationalItem(level, where.Length == 0 || where == "non-disponibile" ? rows[id].ToString() : where, null, rows[code].ToString(), rows[place].ToString(), null);
        }
    }

    /// <summary>
    /// The digital projects of the recovery plan that have a grant, one for each call a municipality answered: paid, when it is
    /// finished and checked, or still running. The ones the municipality gave up are in the file and are not counted.
    /// </summary>
    private static IEnumerable<NationalItem> Projects(TextReader text)
    {
        var rows = new CsvRows(text);
        var (code, place, region, project, call, state) = rows.Read()
            ? (Need(rows, "cod_comune"), Need(rows, "ente"), Need(rows, "regione"), Need(rows, "codice_cup"), Need(rows, "avviso"), Need(rows, ProjectState))
            : throw new InvalidDataException("the file is empty");
        while (rows.Read())
        {
            var kind = rows[state] switch
            {
                "E" => "project_paid",
                "A" => "project_running",
                "R" => null,
                var other => throw new InvalidDataException($"unknown state of a project: '{other}'"),
            };
            if (kind is not null)
            {
                yield return new NationalItem(kind, $"{rows[project]} {rows[call]}", rows[code].ToString(), null, StaffAccounts.Name(rows[place].ToString()), null, Region: rows[region].ToString(), CodeOfIpa: true); // "N/D" for a municipality that merged: its name says where
            }
        }
    }

    /// <summary>The first line of the file of the fuel stations: "Estrazione del 2026-12-24".</summary>
    private const string Extracted = "Estrazione del ";

    /// <summary>
    /// The fuel stations open today, on the roads and on the motorways. A bar stands between two fields, and some names and addresses have one
    /// of their own: so the place is counted from the end of the row. The file also says who runs each station: that column is not looked at.
    /// </summary>
    private static IEnumerable<NationalItem> FuelStations(TextReader text)
    {
        text.ReadLine();
        var header = text.ReadLine()?.TrimEnd('\r').Split('|') ?? throw new InvalidDataException("the file is empty");
        var (id, place, latitude, longitude) = (Of("idImpianto"), FromEnd("Comune"), FromEnd("Latitudine"), FromEnd("Longitudine"));
        while (text.ReadLine() is { } line)
        {
            var row = line.TrimEnd('\r').Split('|');
            if (row.Length < header.Length)
            {
                if (line.Trim().Length == 0)
                {
                    continue;
                }

                throw new InvalidDataException("a row of the file is shorter than its header");
            }

            var position = Degrees(row[^latitude]) is { } north && Degrees(row[^longitude]) is { } east ? (north, east) : ((double, double)?)null;
            yield return new NationalItem(row.Contains("Autostradale", StringComparer.OrdinalIgnoreCase) ? "motorway_fuel_station" : "fuel_station", row[id].Trim(), null, null, row[^place].Trim(), position);
        }

        int Of(string column) => Array.FindIndex(header, h => h.Trim().Equals(column, StringComparison.OrdinalIgnoreCase)) is >= 0 and var i ? i : throw new InvalidDataException($"the file has no column '{column}'");

        int FromEnd(string column) => header.Length - Of(column);

        static double? Degrees(string number) => double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d != 0 ? d : null;
    }

    /// <summary>
    /// The municipalities the Ministry of Transport lets watch their limited traffic zone with cameras: a line each, its name and its
    /// province, "ABANO TERME (PD)", after the title. One that is not there can have a zone all the same, watched by its police.
    /// </summary>
    private static List<NationalItem> TrafficZones(List<string> lines)
    {
        var items = lines.Select(l => InProvince().Match(l)).Where(m => m.Success)
            .Select(m => new NationalItem(TrafficCameras, m.Value.ToUpperInvariant(), null, null, m.Groups["name"].Value, null, Province: m.Groups["province"].Value.ToUpperInvariant())).ToList();
        return items.Count > lines.Count / 2 ? items : throw new InvalidDataException($"only {items.Count} lines of {lines.Count} are a municipality and its province: it is not the list we know");
    }

    [GeneratedRegex(@"^(?:COMUNE DI )?(?<name>.+?)\s*\((?<province>[A-Z]{2})\)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InProvince();

    /// <summary>The municipality is in the list of the limited traffic zones with cameras.</summary>
    internal const string TrafficCameras = "traffic_cameras";

    /// <summary>
    /// The markets on public ground of Lombardy: a row each, or one for each day of the week. Those whose municipality did not say when they
    /// are held are counted apart.
    /// </summary>
    private static IEnumerable<NationalItem> Markets(TextReader text)
    {
        var rows = new CsvRows(text);
        var (id, code, place, day) = rows.Read()
            ? (Need(rows, "codice_id"), Need(rows, "istat"), Need(rows, "descom"), Need(rows, "giorno"))
            : throw new InvalidDataException("the file is empty");
        while (rows.Read())
        {
            yield return new NationalItem(rows[day].IsWhiteSpace() ? "market_undated" : "market", rows[id].ToString(), rows[code].ToString().PadLeft(6, '0'), null, rows[place].ToString(), null);
        }
    }

    /// <summary>A hotspot with at least one device that works.</summary>
    internal const string HotspotWorking = "hotspot_working";

    /// <summary>
    /// The free Wi-Fi hotspots of Friuli-Venezia Giulia, by how the region finds them each night. The name mostly has the cadastral code of
    /// the municipality ("ap_d408_comu_01") and the address ends with its name; the position, wrong now and then, comes last.
    /// </summary>
    private static IEnumerable<NationalItem> WifiHotspots(TextReader text)
    {
        var rows = new CsvRows(text);
        var (name, address, working, problems, critical, point) = rows.Read()
            ? (Need(rows, "name"), Need(rows, "address"), Need(rows, "ok_count"), Need(rows, "problem_count"), Need(rows, "critical_count"), Need(rows, "point"))
            : throw new InvalidDataException("the file is empty");
        while (rows.Read())
        {
            var (own, where) = (rows[name].ToString(), rows[address].ToString());
            var position = Point().Match(rows[point].ToString()) is { Success: true } p
                ? (double.Parse(p.Groups[2].ValueSpan, CultureInfo.InvariantCulture), double.Parse(p.Groups[1].ValueSpan, CultureInfo.InvariantCulture)) : ((double, double)?)null;
            yield return new NationalItem(
                Any(rows[working]) ? HotspotWorking : Any(rows[problems]) || Any(rows[critical]) ? "hotspot_faulty" : "hotspot_unknown",
                $"{own} {rows[point]}", null, CodeInName().Match(own) is { Success: true } code ? code.Groups[1].Value.ToUpperInvariant() : null, where[(where.LastIndexOf(',') + 1)..].Trim(), position, Region: "Friuli-Venezia Giulia");
        }

        static bool Any(ReadOnlySpan<char> count) => int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n > 0 : throw new InvalidDataException($"'{count}' is not a number of devices");
    }

    [GeneratedRegex(@"^(?:ap|gw)[_-]([a-z]\d{3})[_-]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CodeInName();

    [GeneratedRegex(@"^POINT \((\d+(?:\.\d+)?) (\d+(?:\.\d+)?)\)$")]
    private static partial Regex Point();

    /// <summary>
    /// The public defibrillators of the province of Bolzano: the ones that can be reached at any hour, and the ones of which it is not said.
    /// The names of the municipalities are written in many ways, now and then in German: when none is ours, the position says where.
    /// </summary>
    private static IEnumerable<NationalItem> Defibrillators(TextReader text)
    {
        var rows = new CsvRows(text);
        var (id, place, access, latitude, longitude) = rows.Read()
            ? (Need(rows, "FID"), Need(rows, "MUNICIPALITY_IT"), Need(rows, "ACCESSIBILITY"), Need(rows, "LATITUDE"), Need(rows, "LONGITUDE"))
            : throw new InvalidDataException("the file is empty");
        while (rows.Read())
        {
            var position = double.TryParse(rows[latitude], NumberStyles.Float, CultureInfo.InvariantCulture, out var north) && double.TryParse(rows[longitude], NumberStyles.Float, CultureInfo.InvariantCulture, out var east) ? (north, east) : ((double, double)?)null;
            yield return new NationalItem(rows[access].Trim().Equals("IMMER", StringComparison.OrdinalIgnoreCase) ? "defibrillator_always" : "defibrillator", rows[id].ToString(), null, null, rows[place].Trim().ToString(), position, Region: "Trentino-Alto Adige");
        }
    }

    /// <summary>What the kinds of the four earthquake zones begin with: "seismic_zone_1" is the most dangerous.</summary>
    internal const string SeismicZone = "seismic_zone_";

    /// <summary>
    /// The earthquake zone of each municipality. The regions divide the four zones in their own way ("3S", "2b"): only the number is kept, and
    /// both when a municipality is in two ("2B-3A").
    /// </summary>
    private static IEnumerable<NationalItem> SeismicZones(TextReader text)
    {
        var rows = new CsvRows(text, ';');
        var (code, place, zone) = rows.Read()
            ? (Need(rows, "COD_ISTAT_COMUNE"), Need(rows, "COMUNE"), Need(rows, "ZONA_SISMICA"))
            : throw new InvalidDataException("the file is empty");
        while (rows.Read())
        {
            var istat = rows[code].ToString();
            if (istat.Length == 0)
            {
                continue; // an empty line at the end
            }

            var written = rows[zone].ToString();
            var zones = written.Split('-').Select(z => z.Trim()).Select(z => z.Length is 1 or 2 && z[0] is >= '1' and <= '4' ? z[0] : throw new InvalidDataException($"'{written}' is not an earthquake zone")).Distinct();
            foreach (var number in zones)
            {
                yield return new NationalItem(SeismicZone + number, string.Empty, istat.PadLeft(6, '0'), null, rows[place].ToString(), null); // the same key: two that merged are in one zone, once
            }
        }
    }

    /// <summary>A hospital of the public service: public, or with the same standing.</summary>
    internal const string Hospital = "hospital";

    /// <summary>A private one that treats the patients of the public service.</summary>
    internal const string Clinic = "accredited_clinic";

    /// <summary>
    /// The places of the hospitals, from the beds of each ward: a hospital in several places counts once in each. The file is not
    /// in UTF-8: it only spoils the accents of a few names, and the code of the municipality comes first.
    /// </summary>
    private static IEnumerable<NationalItem> Hospitals(TextReader text)
    {
        var rows = new CsvRows(text, ';');
        var (id, part, code, place, region, type) = rows.Read()
            ? (Need(rows, "Codice struttura"), Need(rows, "Subcodice"), Need(rows, "Codice Comune"), Need(rows, "Comune"), Need(rows, "Descrizione Regione"), Need(rows, "Descrizione tipo struttura"))
            : throw new InvalidDataException("the file is empty");
        while (rows.Read())
        {
            if (rows[id].Length > 0)
            {
                yield return new NationalItem(rows[type].StartsWith("Casa di cura", StringComparison.OrdinalIgnoreCase) ? Clinic : Hospital, $"{rows[id]} {rows[part]}", rows[code].ToString().PadLeft(6, '0'), null, rows[place].Trim().ToString(), null, Region: rows[region].ToString());
            }
        }
    }

    /// <summary>A municipality whose coverage AGCOM measures.</summary>
    internal const string Coverage = "broadband";

    /// <summary>The municipalities AGCOM says the broadband coverage of. How far it goes is in the file, and is not kept.</summary>
    private static IEnumerable<NationalItem> Broadband(TextReader text)
    {
        var rows = new CsvRows(text, ';');
        var (code, place, _) = rows.Read()
            ? (Need(rows, "pro_com"), Need(rows, "Comune"), Need(rows, "Copertura FTTH DESI"))
            : throw new InvalidDataException("the file is empty");
        while (rows.Read())
        {
            if (rows[code].Length > 0)
            {
                yield return new NationalItem(Coverage, string.Empty, rows[code].ToString().PadLeft(6, '0'), null, rows[place].ToString(), null);
            }
        }
    }

    /// <summary>Who filed an income tax return, or had one filed.</summary>
    internal const string Taxpayer = "taxpayers";

    /// <summary>The incomes declared, a table in a ZIP file: of each municipality only how many taxpayers it has. The last row is for those with no municipality.</summary>
    private static IEnumerable<NationalItem> Taxpayers(byte[] file)
    {
        using var zip = new ZipArchive(new MemoryStream(file, writable: false));
        var table = zip.Entries.FirstOrDefault(e => e.Name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException("the ZIP file has no table");
        if (table.Length > MaxTable)
        {
            throw new InvalidDataException($"'{table.Name}' is too large");
        }

        using var text = new StreamReader(table.Open(), Encoding.UTF8);
        var rows = new CsvRows(text, ';');
        var (code, name, total) = rows.Read()
            ? (Need(rows, "Codice Istat Comune"), Need(rows, "Denominazione Comune"), Need(rows, "Numero contribuenti"))
            : throw new InvalidDataException("the file is empty");
        while (rows.Read())
        {
            var istat = rows[code].ToString();
            if (istat.Trim('0').Length == 0)
            {
                continue;
            }

            yield return new NationalItem(Taxpayer, istat, istat.PadLeft(6, '0'), null, rows[name].ToString(), null, Amount: int.TryParse(rows[total], NumberStyles.None, CultureInfo.InvariantCulture, out var people) ? people : throw new InvalidDataException($"the taxpayers of '{istat}' are not a number"));
        }
    }

    /// <summary>A parking area that says how many places are free, now.</summary>
    internal const string Parking = "parking";

    /// <summary>A charging station that says how many sockets are free, now.</summary>
    internal const string Charging = "charging_station";

    /// <summary>A place that has said nothing for longer than this is left out: closed for the season, or forgotten (some stopped in 2017).</summary>
    private const int DaysStill = 7;

    /// <summary>The parking areas. The places kept for subscribers ("Privato") are the same car park once more, and a public toilet is among them too ("Bagno").</summary>
    private static List<(string Code, (double, double)? Position, DateOnly Last)> CarParks(byte[] file) =>
        LiveStations(file, name => !name.EndsWith(" Privato", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("Bagno ", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// What the Open Data Hub of South Tyrol calls stations (parking areas, charging stations), each with the last time it told what
    /// is free: the number itself is not looked at. A station can come in several rows (free, occupied).
    /// </summary>
    private static List<(string Code, (double, double)? Position, DateOnly Last)> LiveStations(byte[] file, Func<string, bool>? isOne = null)
    {
        try
        {
            using var document = JsonDocument.Parse(file);
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("data", out var rows) || rows.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException("the answer has no list of stations");
            }

            return rows.EnumerateArray()
                .Select(r => (Code: Text(r, "scode"), Name: Text(r, "sname"), Last: Text(r, "mvalidtime"), Row: r))
                .Where(r => r.Code.Length > 0 && (isOne?.Invoke(r.Name) ?? true))
                .GroupBy(r => r.Code, StringComparer.Ordinal)
                .Select(g => (g.Key, Position(g.First().Row), g.Max(r => Day(r.Last))))
                .ToList();
        }
        catch (JsonException)
        {
            throw new InvalidDataException("the answer is not JSON, or was cut short");
        }

        static string Text(JsonElement row, string name) => row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;

        static DateOnly Day(string time) => time.Length >= 10 && DateOnly.TryParseExact(time.AsSpan(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day : throw new InvalidDataException($"'{time}' is not a time");

        static (double, double)? Position(JsonElement row) =>
            row.TryGetProperty("scoordinate", out var at) && at.ValueKind == JsonValueKind.Object
            && at.TryGetProperty("y", out var north) && at.TryGetProperty("x", out var east) && north.ValueKind == JsonValueKind.Number && east.ValueKind == JsonValueKind.Number
                ? (north.GetDouble(), east.GetDouble()) : null;
    }

    private const string ProjectState = "stato_candidatura";

    /// <summary>Whether the reader finds the day of the data by itself, or knows that there is none, for a list with no edition in its address: in the file, or because it asks a search today.</summary>
    internal static bool FindsDay(NationalReader reader) => reader is NationalReader.Projects or NationalReader.FuelStations or NationalReader.Tenders or NationalReader.Markets or NationalReader.WifiHotspots or NationalReader.Defibrillators or NationalReader.Parking or NationalReader.Charging or NationalReader.Calendars;

    /// <summary>The day of a file that is renewed at the same address: the one it begins with, the last one a project changed its state, or the one the site gives with it. Null: the publisher gives none.</summary>
    internal static DateOnly? LastDay(NationalReader reader, byte[] file, DateOnly today, DateTimeOffset? lastModified = null)
    {
        if (reader is NationalReader.Defibrillators or NationalReader.Calendars)
        {
            return null;
        }

        if (reader is NationalReader.Parking or NationalReader.Charging)
        {
            return LiveStations(file).Select(p => p.Last).Where(day => day <= today).DefaultIfEmpty().Max() is { Year: > 1 } latest ? latest : throw new InvalidDataException("no station has a time");
        }

        if (reader is NationalReader.Markets or NationalReader.WifiHotspots)
        {
            return lastModified is { } changed ? DateOnly.FromDateTime(changed.UtcDateTime) : throw new InvalidDataException("the site does not say of which day the file is");
        }

        if (reader == NationalReader.FuelStations)
        {
            using var text = new StreamReader(new MemoryStream(file, writable: false), Encoding.UTF8);
            return text.ReadLine() is { } title && title.StartsWith(Extracted, StringComparison.OrdinalIgnoreCase)
                && DateOnly.TryParseExact(title.AsSpan(Extracted.Length).Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var extracted)
                ? extracted : throw new InvalidDataException("the file does not begin with its day");
        }

        var rows = new CsvRows(new StreamReader(new MemoryStream(file, writable: false), Encoding.UTF8));
        var column = rows.Read() ? Need(rows, "data_" + ProjectState) : throw new InvalidDataException("the file is empty");
        var last = DateOnly.MinValue;
        while (rows.Read())
        {
            if (DateOnly.TryParseExact(rows[column], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) && day > last && day <= today)
            {
                last = day;
            }
        }

        return last > DateOnly.MinValue ? last : throw new InvalidDataException("no project has a day");
    }

    /// <summary>
    /// The files of ISPRA, a row for each municipality after a few lines of title. We note that the figures are there, and whose
    /// they are, and never the figures: they are on ISPRA's page of the municipality.
    /// </summary>
    /// <param name="whose">The column that says "Vedi aggregazione" when the figures are of several municipalities together.</param>
    private static IEnumerable<NationalItem> PerMunicipality(TextReader text, string whose)
    {
        var rows = new CsvRows(text, ';');
        while (rows.Column("IstatComune") < 0)
        {
            if (!rows.Read())
            {
                throw new InvalidDataException("the file has no column 'IstatComune'");
            }
        }

        var (code, group) = (Need(rows, "IstatComune"), Need(rows, whose));
        while (rows.Read())
        {
            if (rows[code] is not { Length: 8 } own || own.ContainsAnyExceptInRange('0', '9')) // the notes at the end
            {
                continue;
            }

            var istat = own[2..].ToString(); // the first two digits are the region
            yield return new NationalItem(rows[group].StartsWith("Vedi", StringComparison.OrdinalIgnoreCase) ? "group" : "own", istat, istat, null, null, null, "former");
        }
    }

    /// <summary>No table we open is larger than this once unpacked: the residents age by age are 47 MB.</summary>
    private const long MaxTable = 300 * 1024 * 1024;

    /// <summary>The age that stands for all of them.</summary>
    private const string EveryAge = "999";

    /// <summary>
    /// The files of ISTAT on the population: a table in a ZIP file, with a line of title. Of the residents, a row for each age, we
    /// read the total; of who was born, died or moved, only that the municipality is there.
    /// </summary>
    private static IEnumerable<NationalItem> Population(byte[] file, NationalReader reader)
    {
        using var zip = new ZipArchive(new MemoryStream(file, writable: false));
        var table = zip.Entries.FirstOrDefault(e => e.Name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException("the ZIP file has no table");
        if (table.Length > MaxTable)
        {
            throw new InvalidDataException($"'{table.Name}' is too large");
        }

        using var text = new StreamReader(table.Open(), Encoding.UTF8);
        var rows = new CsvRows(text, ';');
        while (rows.Column("Codice comune") < 0)
        {
            if (!rows.Read())
            {
                throw new InvalidDataException("the file has no column 'Codice comune'");
            }
        }

        var residents = reader == NationalReader.Residents;
        var (code, name, age, total) = (Need(rows, "Codice comune"), Need(rows, "Comune"), residents ? Need(rows, "Età") : -1, residents ? Need(rows, "Totale") : -1);
        while (rows.Read())
        {
            if (rows[code] is not { Length: > 0 and <= 6 } own || own.ContainsAnyExceptInRange('0', '9') || (residents && !rows[age].SequenceEqual(EveryAge)))
            {
                continue;
            }

            var istat = own.ToString().PadLeft(6, '0');
            if (!residents)
            {
                yield return new NationalItem("own", istat, istat, null, rows[name].ToString(), null, "former");
            }
            else if (int.TryParse(rows[total], NumberStyles.None, CultureInfo.InvariantCulture, out var people))
            {
                yield return new NationalItem("residents", istat, istat, null, rows[name].ToString(), null, Amount: people);
            }
            else
            {
                throw new InvalidDataException($"the residents of '{istat}' are not a number");
            }
        }
    }

    private static readonly string[] Upper = ["LICEO", "TECNICO", "IST TEC", "IST PROF", "MAGISTRALE", "ISTITUTO D'ARTE", "SECONDO GRADO"];

    /// <summary>The level of a kind of school; null for what is not one (an institute that groups others, a boarding house).</summary>
    internal static string? Level(ReadOnlySpan<char> type)
    {
        var text = type.ToString().ToUpperInvariant();
        return text.Contains("INFANZIA", StringComparison.Ordinal) ? "nursery"
            : text.Contains("PRIMARIA", StringComparison.Ordinal) ? "primary"
            : text.Contains("PRIMO GRADO", StringComparison.Ordinal) ? "lower_secondary"
            : Upper.Any(t => text.Contains(t, StringComparison.Ordinal)) ? "upper_secondary"
            : null;
    }

    internal static int Need(CsvRows header, string column) =>
        header.Column(column) is >= 0 and var i ? i : throw new InvalidDataException($"the file has no column '{column}'");
}
