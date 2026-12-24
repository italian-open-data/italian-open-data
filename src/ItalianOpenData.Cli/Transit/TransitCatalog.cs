using System.Text.RegularExpressions;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Transit;

public enum PublisherType
{
    Operator,
    Municipality,
    Region,
}

/// <summary>A bus timetable to read: one entry of <see cref="TransitCatalog.FileName"/>.</summary>
public sealed record TransitFeed(string Id, string Address, string Publisher, PublisherType PublisherType, string? License = null, string? LandingPage = null)
{
    /// <summary>What <see cref="Address"/> holds in place of the name of the edition.</summary>
    public const string VersionMark = "{version}";

    public Uri? VersionPage { get; init; }

    public Regex? VersionPattern { get; init; }
}

/// <summary>The official bus timetables, from <c>catalog/transit-feeds.yaml</c>.</summary>
public sealed class TransitCatalog
{
    public const string FileName = "catalog/transit-feeds.yaml";

    public required string Version { get; init; }

    public required IReadOnlyList<TransitFeed> Feeds { get; init; }

    public static TransitCatalog? Load(string root, Diagnostics diagnostics)
    {
        var map = YamlMap.Load(Path.Combine(root, FileName), FileName, diagnostics);
        return map is null ? null : Parse(map);
    }

    internal static TransitCatalog? Parse(YamlMap map)
    {
        var version = map.String("version", required: true);
        var feeds = new List<TransitFeed>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in map.MapList("feeds", required: true))
        {
            var id = item.String("id", required: true);
            var address = item.String("address", required: true);
            var publisher = item.String("publisher", required: true);
            var type = item.Enum<PublisherType>("publisher_type", required: true);
            var license = item.String("license");
            var landing = Address(item, "landing_page");
            var page = Address(item, "version_page");
            var pattern = Pattern(item, "version_pattern");
            item.ReportUnknownKeys();
            if (id is null || address is null || publisher is null || type is null)
            {
                continue;
            }

            if (!ids.Add(id))
            {
                item.Error(item.MarkOf("id"), $"duplicate feed id '{id}'");
            }

            if (!IsWeb(address.Replace(TransitFeed.VersionMark, "0", StringComparison.Ordinal)))
            {
                item.Error(item.MarkOf("address"), $"'{address}' is not a web address");
            }

            var marked = address.Contains(TransitFeed.VersionMark, StringComparison.Ordinal);
            if (marked != (page is not null) || marked != (pattern is not null))
            {
                item.Error($"feed '{id}': {TransitFeed.VersionMark} in the address, version_page and version_pattern go together");
            }

            feeds.Add(new TransitFeed(id, address, publisher, type.Value, license, landing)
            {
                VersionPage = page is null ? null : new Uri(page),
                VersionPattern = pattern,
            });
        }

        map.ReportUnknownKeys();
        return version is null || map.Diagnostics.HasErrors ? null : new TransitCatalog { Version = version, Feeds = feeds };
    }

    private static bool IsWeb(string address) => Uri.TryCreate(address, UriKind.Absolute, out var url) && url.Scheme is "http" or "https";

    private static string? Address(YamlMap item, string key)
    {
        if (item.String(key) is not { } address || IsWeb(address))
        {
            return item.String(key);
        }

        item.Error(item.MarkOf(key), $"'{address}' is not a web address");
        return null;
    }

    private static Regex? Pattern(YamlMap item, string key)
    {
        if (item.String(key) is not { } pattern)
        {
            return null;
        }

        try
        {
            var regex = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
            if (regex.GetGroupNumbers().Length > 1)
            {
                return regex;
            }

            item.Error(item.MarkOf(key), "the pattern needs a group: the name of the edition");
        }
        catch (ArgumentException ex)
        {
            item.Error(item.MarkOf(key), $"invalid regular expression: {ex.Message}");
        }

        return null;
    }
}
