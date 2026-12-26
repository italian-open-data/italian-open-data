using System.Text.Json.Serialization;
using ItalianOpenData.Checks;
using ItalianOpenData.Scoring;
using ItalianOpenData.Site;
using ItalianOpenData.Discovery;
using ItalianOpenData.Model;
using ItalianOpenData.National;
using ItalianOpenData.Services;
using ItalianOpenData.Survey;
using ItalianOpenData.Transit;

namespace ItalianOpenData.Util;

/// <summary>Source-generated JSON serialization: no reflection, safe for Native AOT.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    DictionaryKeyPolicy = JsonKnownNamingPolicy.Unspecified,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(UrlState))]
[JsonSerializable(typeof(MunicipalityScore))]
[JsonSerializable(typeof(Aggregates))]
[JsonSerializable(typeof(SurveyFile))]
[JsonSerializable(typeof(DiscoveryFile))]
[JsonSerializable(typeof(Municipality))]
[JsonSerializable(typeof(DatasetRecord))]
[JsonSerializable(typeof(TransitFeedState))]
[JsonSerializable(typeof(RealtimeState))]
[JsonSerializable(typeof(NationalSourceState))]
[JsonSerializable(typeof(ServicePage))]
[JsonSerializable(typeof(PortalState))]
[JsonSerializable(typeof(PortalPage))]
internal sealed partial class AppJsonContext : JsonSerializerContext;
