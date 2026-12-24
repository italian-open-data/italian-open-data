using System.Globalization;
using System.IO.Compression;
using System.Text;
using ItalianOpenData.Transit;

namespace ItalianOpenData.National;

/// <summary>
/// The annual accounts of the public staff (Conto annuale, State General Accounting Office): one ZIP file for each year with a
/// table for every subject, and the bodies under a code of their own. Three tables are enough: the bodies, the regions, and how
/// many permanent employees each body has in each region. The region tells apart the municipalities with the same name.
/// </summary>
internal static class StaffAccounts
{
    private const long MaxTable = 100 * 1024 * 1024;

    /// <summary>The kind of body the municipalities are.</summary>
    private const string Municipality = "C";

    private const string Prefix = "COMUNE ";

    public static IEnumerable<NationalItem> Employees(byte[] file)
    {
        using var zip = new ZipArchive(new MemoryStream(file, writable: false));
        var regions = Table(zip, "RegioneProvinciaCatasto_", ["CODI_REGIONE", "DESC_REGIONE"]).DistinctBy(r => r[0]).ToDictionary(r => r[0], r => Region(r[1]), StringComparer.Ordinal);
        var bodies = Table(zip, "TipoIstituzione_Istituzione_", ["CODI_TIPO_ISTITUZIONE", "CODI_ISTITUZIONE", "DESC_ISTITUZIONE"]).Where(r => r[0] == Municipality).DistinctBy(r => r[1])
            .ToDictionary(r => Municipality + r[1], r => Name(r[2]), StringComparer.Ordinal);

        var staff = new Dictionary<string, (string? Region, int People)>(StringComparer.Ordinal);
        foreach (var row in Table(zip, "DISTRIBUZIONE_GEOGRAFICA_COMPARTO_", ["ISTITUZIONE", "REGIONE", "UOMINI", "DONNE"]).Where(r => bodies.ContainsKey(r[0])))
        {
            var people = Number(row[2]) + Number(row[3]);
            var (region, before) = staff.GetValueOrDefault(row[0], (regions.GetValueOrDefault(row[1]), 0));
            staff[row[0]] = (region, before + people);
        }

        return staff.Where(s => s.Value.People > 0).Select(s => new NationalItem("employees", s.Key, null, null, bodies[s.Key], null, Region: s.Value.Region, Amount: s.Value.People)).ToList();
    }

    /// <summary>"COMUNE DI CHIENES - GEMEINDE KIENS": the Italian name alone.</summary>
    internal static string Name(string body)
    {
        var name = body.Trim();
        name = name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) ? name[Prefix.Length..].TrimStart() : name;
        name = name.StartsWith("DI ", StringComparison.OrdinalIgnoreCase) ? name[3..].TrimStart() : name;
        return name.IndexOf(" - GEMEINDE", StringComparison.OrdinalIgnoreCase) is > 0 and var german ? name[..german] : name;
    }

    /// <summary>The accounts have Trento and Bolzano apart, as the two autonomous provinces.</summary>
    private static string Region(string name) => name.StartsWith("PROVINCIA AUTONOMA", StringComparison.OrdinalIgnoreCase) ? "Trentino-Alto Adige" : name;

    private static int Number(string text) =>
        text.Length == 0 ? 0 : int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : throw new InvalidDataException("the employees of a body are not a number");

    private static IEnumerable<string[]> Table(ZipArchive zip, string name, string[] columns)
    {
        var table = zip.Entries.FirstOrDefault(e => e.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException($"the ZIP file has no table '{name}'");
        if (table.Length > MaxTable)
        {
            throw new InvalidDataException($"'{table.Name}' is too large");
        }

        using var text = new StreamReader(table.Open(), Encoding.UTF8);
        var rows = new CsvRows(text, ';');
        var fields = rows.Read() ? columns.Select(c => NationalReaders.Need(rows, c)).ToArray() : throw new InvalidDataException($"'{table.Name}' is empty");
        while (rows.Read())
        {
            yield return fields.Select(f => rows[f].ToString()).ToArray();
        }
    }
}
