using System.Text;
using ItalianOpenData.Model;

namespace ItalianOpenData.Survey;

/// <summary>The province and region of a municipality, as the repository names its folders and records them.</summary>
public sealed record Areas(AreaRef Province, AreaRef Region);

/// <summary>
/// Reads the province and the region of every municipality from the official list of ISTAT ("Elenco dei comuni
/// italiani", CC BY 3.0 IT), for a municipality of a province the index does not have yet: nothing to copy them from.
/// The province code is the historical one, the first three digits of the municipality's code, as in the folders.
/// </summary>
public static class IstatAreas
{
    public const string Url = "https://www.istat.it/storage/codici-unita-amministrative/Elenco-comuni-italiani.csv";

    public const string Attribution = "ISTAT, \"Elenco dei comuni italiani\", CC BY 3.0 IT";

    public static async Task<IReadOnlyDictionary<string, Areas>> FetchAsync(HttpClient client, CancellationToken cancellationToken)
    {
        var bytes = await client.GetByteArrayAsync(Url, cancellationToken);
        return Parse(Encoding.Latin1.GetString(bytes)); // the file is in Windows-1252: Latin-1 covers its letters
    }

    /// <summary>Province (3-digit historical code) → its name, plate code and region.</summary>
    internal static IReadOnlyDictionary<string, Areas> Parse(string csv)
    {
        var rows = ItalianOpenData.Util.Csv.Parse(csv, ';');
        var areas = new Dictionary<string, Areas>(StringComparer.Ordinal);
        foreach (var row in rows.Skip(1))
        {
            // Codice Regione;Codice UTS;Codice Provincia (Storico);Progressivo;Codice Comune;…;Denominazione Regione (10);
            // Denominazione UTS (11);…;Sigla automobilistica (14)
            if (row.Length < 15 || row[2].Length != 3 || !row[2].All(char.IsAsciiDigit) || areas.ContainsKey(row[2]))
            {
                continue;
            }

            areas[row[2]] = new Areas(
                new AreaRef(row[2], row[11].Trim(), string.IsNullOrWhiteSpace(row[14]) ? null : row[14].Trim()),
                new AreaRef(row[0].Trim().PadLeft(2, '0'), row[10].Trim(), null));
        }

        // Sardinia's provinces as reorganised by regional law 9/2023: IndicePA already gives its municipalities
        // these codes, while the ISTAT list still has the old ones (090, 091, 092, 095, 111). Added only while missing.
        var sardinia = areas.Values.FirstOrDefault(a => a.Region.IstatCode == "20")?.Region;
        if (sardinia is not null)
        {
            foreach (var (code, name) in SardiniaProvinces)
            {
                areas.TryAdd(code, new Areas(new AreaRef(code, name, null), sardinia));
            }
        }

        return areas;
    }

    /// <summary>Codes as IndicePA uses them, matched to the provinces by their municipalities (Olbia 113, Tortolì 116…).</summary>
    internal static readonly (string Code, string Name)[] SardiniaProvinces =
    [
        ("112", "Sassari"),
        ("113", "Nord-Est Sardegna"),
        ("114", "Nuoro"),
        ("115", "Oristano"),
        ("116", "Ogliastra"),
        ("117", "Medio Campidano"),
        ("118", "Cagliari"),
        ("119", "Sulcis Iglesiente"),
    ];
}
