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

        // Category L6 also holds a few consortia, which share the code of their municipality: keep the record
        // named "Comune di …" where there is one. Otherwise the code's own record is the municipality, named in
        // some other way: "Roma Capitale", "Comune Alluvioni Piovera", "Montagna sulla strada del vino".
        var byCode = new Dictionary<string, IpaMunicipality>(StringComparer.Ordinal);
        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (var record in root.GetProperty("result").GetProperty("records").EnumerateArray())
        {
            var name = Text(record, "Denominazione_ente");
            var istat = Text(record, "Codice_comune_ISTAT");
            var ipa = Text(record, "Codice_IPA");
            if (name is null || istat is null || ipa is null || istat.Length != 6)
            {
                continue;
            }

            var website = Text(record, "Sito_istituzionale");
            if (name.StartsWith("Comune di ", StringComparison.OrdinalIgnoreCase))
            {
                if (named.Add(istat))
                {
                    byCode[istat] = new IpaMunicipality(istat, name["Comune di ".Length..].Trim(), ipa, website);
                }
            }
            else if (!named.Contains(istat))
            {
                var municipality = name.Equals("Roma Capitale", StringComparison.OrdinalIgnoreCase) ? "Roma"
                    : name.StartsWith("Comune ", StringComparison.OrdinalIgnoreCase) ? name["Comune ".Length..].Trim()
                    : name.Trim();
                byCode.TryAdd(istat, new IpaMunicipality(istat, municipality, ipa, website));
            }
        }

        var result = byCode.Values;
        return result.OrderBy(m => m.IstatCode, StringComparer.Ordinal).ToList();
    }

    private static string? Text(JsonElement record, string field) =>
        record.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!.Trim()
            : null;
}
