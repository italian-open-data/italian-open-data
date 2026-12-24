using System.Text.RegularExpressions;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.National;

/// <summary>
/// What a national list can still call a municipality, each with the ISTAT code of today, from <c>catalog/former-codes.yaml</c>:
/// the codes no longer in use, and the names that are not the one of the index.
/// </summary>
public sealed partial class FormerCodes
{
    public const string FileName = "catalog/former-codes.yaml";

    /// <summary>The code no longer in use, and the one of today.</summary>
    public IReadOnlyDictionary<string, string> Codes { get; init; } = new Dictionary<string, string>();

    /// <summary>The names; the region only where two municipalities could have the same.</summary>
    public IReadOnlyList<(string Name, string? Region, string Into)> Names { get; init; } = [];

    public static FormerCodes? Load(string root, Diagnostics diagnostics) =>
        YamlMap.Load(Path.Combine(root, FileName), FileName, diagnostics) is { } map ? Parse(map) : null;

    internal static FormerCodes? Parse(YamlMap map)
    {
        var codes = new Dictionary<string, string>(StringComparer.Ordinal);
        var names = new List<(string, string?, string)>();
        foreach (var item in map.MapList("municipalities", required: true))
        {
            var (code, into, name) = (item.String("code", required: true), item.String("into", required: true), item.String("name", required: true));
            item.ReportUnknownKeys();
            if (code is null || into is null || name is null)
            {
                continue;
            }

            if (!IstatCode().IsMatch(code) || !IstatCode().IsMatch(into))
            {
                item.Error(item.MarkOf("code"), "an ISTAT code has six digits, and quotes around it");
            }
            else if (!codes.TryAdd(code, into))
            {
                item.Error(item.MarkOf("code"), $"duplicate code '{code}'");
            }

            names.Add((name, null, into));
        }

        foreach (var item in map.MapList("names"))
        {
            var (name, region, into) = (item.String("name", required: true), item.String("region"), item.String("into", required: true));
            item.ReportUnknownKeys();
            if (name is null || into is null)
            {
                continue;
            }

            if (!IstatCode().IsMatch(into))
            {
                item.Error(item.MarkOf("into"), "an ISTAT code has six digits, and quotes around it");
            }

            names.Add((name, region, into));
        }

        map.ReportUnknownKeys();
        return map.Diagnostics.HasErrors ? null : new FormerCodes { Codes = codes, Names = names };
    }

    [GeneratedRegex(@"^\d{6}\z")]
    private static partial Regex IstatCode();
}
