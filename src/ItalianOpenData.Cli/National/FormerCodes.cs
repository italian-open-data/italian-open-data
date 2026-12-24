using System.Text.RegularExpressions;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.National;

/// <summary>The ISTAT codes no longer in use, each with the one of the municipality of today, from <c>catalog/former-codes.yaml</c>.</summary>
public static partial class FormerCodes
{
    public const string FileName = "catalog/former-codes.yaml";

    public static IReadOnlyDictionary<string, string>? Load(string root, Diagnostics diagnostics) =>
        YamlMap.Load(Path.Combine(root, FileName), FileName, diagnostics) is { } map ? Parse(map) : null;

    internal static IReadOnlyDictionary<string, string>? Parse(YamlMap map)
    {
        var codes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in map.MapList("municipalities", required: true))
        {
            var (code, into) = (item.String("code", required: true), item.String("into", required: true));
            item.String("name", required: true);
            item.ReportUnknownKeys();
            if (code is null || into is null)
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
        }

        map.ReportUnknownKeys();
        return map.Diagnostics.HasErrors ? null : codes;
    }

    [GeneratedRegex(@"^\d{6}\z")]
    private static partial Regex IstatCode();
}
