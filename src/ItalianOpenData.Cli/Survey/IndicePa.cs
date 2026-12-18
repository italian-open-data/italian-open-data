using System.Text.Json;

namespace ItalianOpenData.Survey;

/// <summary>A municipality as listed in IndicePA (only public, non-personal fields are kept).</summary>
public sealed record IpaMunicipality(string IstatCode, string Name, string IpaCode, string? Website);

/// <summary>
/// Reads the official list of municipalities from the IndicePA open data (AgID, CC BY 4.0), through the
/// CKAN datastore API of the "enti" dataset: category L6 = Comuni.
/// </summary>
public static class IndicePa
{
    public const string ApiUrl = "https://indicepa.gov.it/ipa-dati/api/3/action/datastore_search";

    /// <summary>The resource id of the "Enti" table (dataset "enti").</summary>
    public const string EntiResourceId = "d09adf99-dc10-4349-8c53-27b1e5aa97b6";

    public const string Attribution = "IndicePA (AgID), dataset \"Enti\", CC BY 4.0";

    public static async Task<IReadOnlyList<IpaMunicipality>> FetchMunicipalitiesAsync(HttpClient client, CancellationToken cancellationToken)
    {
        var url = $"{ApiUrl}?resource_id={EntiResourceId}"
            + "&filters=" + Uri.EscapeDataString("{\"Codice_Categoria\":\"L6\"}")
            + "&fields=" + Uri.EscapeDataString("Codice_IPA,Denominazione_ente,Codice_comune_ISTAT,Sito_istituzionale")
            + "&limit=20000";
        await using var stream = await client.GetStreamAsync(url, cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return Parse(document);
    }

    internal static IReadOnlyList<IpaMunicipality> Parse(JsonDocument document)
    {
        var root = document.RootElement;
        if (!root.TryGetProperty("success", out var success) || !success.GetBoolean())
        {
            throw new InvalidDataException("IndicePA answered with an error");
        }

        var result = new List<IpaMunicipality>();
        foreach (var record in root.GetProperty("result").GetProperty("records").EnumerateArray())
        {
            var name = Text(record, "Denominazione_ente");
            var istat = Text(record, "Codice_comune_ISTAT");
            var ipa = Text(record, "Codice_IPA");

            // Category L6 also holds a few consortia: keep only the municipalities themselves. Rome is listed as
            // "Roma Capitale", without "Comune di".
            if (name is null || istat is null || ipa is null || istat.Length != 6)
            {
                continue;
            }

            string municipality;
            if (name.StartsWith("Comune di ", StringComparison.OrdinalIgnoreCase))
            {
                municipality = name["Comune di ".Length..].Trim();
            }
            else if (name.Equals("Roma Capitale", StringComparison.OrdinalIgnoreCase))
            {
                municipality = "Roma";
            }
            else
            {
                continue;
            }

            result.Add(new IpaMunicipality(istat, municipality, ipa, Text(record, "Sito_istituzionale")));
        }

        return result.OrderBy(m => m.IstatCode, StringComparer.Ordinal).ToList();
    }

    private static string? Text(JsonElement record, string field) =>
        record.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!.Trim()
            : null;
}
