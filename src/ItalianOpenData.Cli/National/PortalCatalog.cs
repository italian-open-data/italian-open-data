using ItalianOpenData.Model;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.National;

/// <summary>A national portal with a page for every municipality: we lead there, and read nothing.</summary>
/// <param name="MunicipalityPage">The page of one municipality, with {istat} and {topic} in place of its code and of the part of the page.</param>
public sealed record Portal(string Id, string Name, string Publisher, string? License, string LandingPage, string MunicipalityPage);

/// <summary>Where a portal shows one dataset, and who produces it.</summary>
/// <param name="Everywhere">False when many municipalities have none: that the portal has a page for it is no promise.</param>
public sealed record PortalLink(Portal Portal, string Dataset, string Topic, string Source, string Holds, string? HoldsIt, bool Everywhere = true)
{
    public string Address(string istatCode) => PortalCatalog.Address(Portal.MunicipalityPage, istatCode, Topic);
}

/// <summary>The portals the site leads to, from <c>catalog/portals.yaml</c>.</summary>
public sealed class PortalCatalog
{
    public const string FileName = "catalog/portals.yaml";

    private const string Istat = "{istat}";

    private const string TopicMark = "{topic}";

    /// <summary>The municipality whose page the weekly check opens: any would do, the page is the same for all.</summary>
    private const string Sample = "071020";

    /// <summary>By dataset: only one portal for each.</summary>
    public required IReadOnlyDictionary<string, PortalLink> Links { get; init; }

    public static string Address(string page, string istatCode, string topic) =>
        page.Replace(Istat, istatCode, StringComparison.Ordinal).Replace(TopicMark, topic, StringComparison.Ordinal);

    public static PortalCatalog? Load(string root, Catalog catalog, Diagnostics diagnostics) =>
        YamlMap.Load(Path.Combine(root, FileName), FileName, diagnostics) is { } map ? Parse(map, catalog) : null;

    internal static PortalCatalog? Parse(YamlMap map, Catalog catalog)
    {
        map.String("version", required: true);
        var links = new Dictionary<string, PortalLink>(StringComparer.Ordinal);
        foreach (var item in map.MapList("portals", required: true))
        {
            var (id, name, publisher) = (item.String("id", required: true), item.String("name", required: true), item.String("publisher", required: true));
            var license = item.String("license");
            var (landing, page) = (item.String("landing_page", required: true), item.String("municipality_page", required: true));
            var datasets = item.MapList("datasets", required: true);
            item.ReportUnknownKeys();
            if (id is null || name is null || publisher is null || landing is null || page is null)
            {
                continue;
            }

            foreach (var (key, value) in new[] { ("landing_page", landing), ("municipality_page", page) })
            {
                if (!Uri.TryCreate(value, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
                {
                    item.Error(item.MarkOf(key), $"'{value}' is not an https address");
                }
            }

            if (!page.Contains(Istat, StringComparison.Ordinal) || !page.Contains(TopicMark, StringComparison.Ordinal))
            {
                item.Error(item.MarkOf("municipality_page"), $"the page needs {Istat}, the code of the municipality, and {TopicMark}, the part of the page");
            }

            var portal = new Portal(id, name, publisher, license, landing, page);
            foreach (var entry in datasets)
            {
                var (dataset, topic, source) = (entry.String("dataset", required: true), entry.String("topic", required: true), entry.String("source", required: true));
                var (holds, holdsIt) = (entry.String("holds", required: true), entry.String("holds_it"));
                var everywhere = entry.Bool("everywhere") ?? true;
                entry.ReportUnknownKeys();
                if (dataset is null || topic is null || source is null || holds is null)
                {
                    continue;
                }

                if (catalog.Dataset(dataset) is null)
                {
                    entry.Error(entry.MarkOf("dataset"), $"unknown dataset '{dataset}'");
                }
                else if (!links.TryAdd(dataset, new PortalLink(portal, dataset, topic, source, holds, holdsIt, everywhere)))
                {
                    entry.Error(entry.MarkOf("dataset"), $"'{dataset}' already leads to a portal");
                }
            }
        }

        map.ReportUnknownKeys();
        return map.Diagnostics.HasErrors ? null : new PortalCatalog { Links = links };
    }

    /// <summary>Opens one page of each portal, and says what our links would no longer find. Empty: all is well.</summary>
    public async Task<IReadOnlyList<string>> CheckAsync(PoliteFetcher web, CancellationToken cancellationToken)
    {
        var problems = new List<string>();
        foreach (var group in Links.Values.GroupBy(l => l.Portal))
        {
            var url = new Uri(new Uri(Address(group.Key.MunicipalityPage, Sample, "")).GetLeftPart(UriPartial.Query)); // the part of the page never reaches the server
            var page = await web.GetAsync(url, cancellationToken);
            if (!page.Ok || page.Html is null)
            {
                problems.Add($"{group.Key.Name}: {url} does not open: {page.Problem ?? $"status {page.Status}"}");
                continue;
            }

            // The parts are named in the program of the page, each in quotes.
            problems.AddRange(group.Select(l => l.Topic).Distinct(StringComparer.Ordinal).Where(t => !page.Html.Contains($"'{t}'", StringComparison.Ordinal) && !page.Html.Contains($"\"{t}\"", StringComparison.Ordinal))
                .Select(t => $"{group.Key.Name}: the page has no part '{t}' any more"));
        }

        return problems;
    }
}
