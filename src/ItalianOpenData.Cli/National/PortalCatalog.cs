using ItalianOpenData.Model;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.National;

/// <summary>A national portal with a page for every municipality: we lead there, and of its data we keep only how many and of when.</summary>
/// <param name="MunicipalityPage">The page of one municipality, with {istat} and {topic} in place of its code and of the part of the page.</param>
/// <param name="File">Its JSON file of one municipality, with {istat}; null when there is none, and then nothing is read.</param>
/// <param name="Code">Where the file says which municipality it is about, to be sure it is the one asked for.</param>
public sealed record Portal(string Id, string Name, string Publisher, string? License, string LandingPage, string MunicipalityPage, string? File = null, string? Code = null);

/// <summary>Where a portal shows one dataset, and who produces it.</summary>
/// <param name="Everywhere">False when many municipalities have none: until its file is read, that the portal has a page for it is no promise.</param>
/// <param name="Name">The source in a word or two, for a label.</param>
/// <param name="Json">The JSON file of this dataset alone, with {istat}; null when the portal has none.</param>
/// <param name="Count">Where <see cref="Portal.File"/> says how many there are.</param>
/// <param name="Date">Where it says of when the data are.</param>
/// <param name="Has">What is in the file when there is something, for what has neither.</param>
/// <param name="Since">The version of the reader that first looked for it: a file read by an earlier one says nothing about it.</param>
public sealed record PortalLink(Portal Portal, string Dataset, string Topic, string Source, string Holds, string? HoldsIt, bool Everywhere = true, string? Name = null, string? Json = null, string? Count = null, string? Date = null, string? Has = null, int Since = 1)
{
    public string Address(string istatCode) => PortalCatalog.Address(Portal.MunicipalityPage, istatCode, Topic);

    public string? JsonAddress(string istatCode) => Json is null ? null : PortalCatalog.Address(Json, istatCode, Topic);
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
            var (file, code) = (item.String("file"), item.String("code"));
            var datasets = item.MapList("datasets", required: true);
            item.ReportUnknownKeys();
            if (id is null || name is null || publisher is null || landing is null || page is null)
            {
                continue;
            }

            foreach (var (key, value) in new[] { ("landing_page", landing), ("municipality_page", page), ("file", file) })
            {
                if (value is not null && !IsHttps(value))
                {
                    item.Error(item.MarkOf(key), $"'{value}' is not an https address");
                }
            }

            if (file?.Contains(Istat, StringComparison.Ordinal) == false)
            {
                item.Error(item.MarkOf("file"), $"the file needs {Istat}, the code of the municipality");
            }

            if (!page.Contains(Istat, StringComparison.Ordinal) || !page.Contains(TopicMark, StringComparison.Ordinal))
            {
                item.Error(item.MarkOf("municipality_page"), $"the page needs {Istat}, the code of the municipality, and {TopicMark}, the part of the page");
            }

            var portal = new Portal(id, name, publisher, license, landing, page, file, code);
            foreach (var entry in datasets)
            {
                var (dataset, topic, source) = (entry.String("dataset", required: true), entry.String("topic", required: true), entry.String("source", required: true));
                var (holds, holdsIt) = (entry.String("holds", required: true), entry.String("holds_it"));
                var everywhere = entry.Bool("everywhere") ?? true;
                var (shortName, json) = (entry.String("name"), entry.String("json"));
                var (count, date, has) = (entry.String("count"), entry.String("date"), entry.String("has"));
                var since = entry.Int("since") ?? 1;
                entry.ReportUnknownKeys();
                if (dataset is null || topic is null || source is null || holds is null)
                {
                    continue;
                }

                if (json is not null && (!IsHttps(json) || !json.Contains(Istat, StringComparison.Ordinal)))
                {
                    entry.Error(entry.MarkOf("json"), $"'{json}' is not an https address with {Istat}, the code of the municipality");
                }

                if (file is not null && count is null && date is null && has is null)
                {
                    entry.Error(entry.MarkOf("dataset"), $"'{dataset}' does not say where the file tells whether there is something: count, date or has");
                }

                if (since is < 1 or > PortalReader.Version)
                {
                    entry.Error(entry.MarkOf("since"), $"'{since}' is not a version of the reader: they go from 1 to {PortalReader.Version}");
                }

                if (catalog.Dataset(dataset) is null)
                {
                    entry.Error(entry.MarkOf("dataset"), $"unknown dataset '{dataset}'");
                }
                else if (!links.TryAdd(dataset, new PortalLink(portal, dataset, topic, source, holds, holdsIt, everywhere, shortName, json, count, date, has, since)))
                {
                    entry.Error(entry.MarkOf("dataset"), $"'{dataset}' already leads to a portal");
                }
            }
        }

        map.ReportUnknownKeys();
        return map.Diagnostics.HasErrors ? null : new PortalCatalog { Links = links };
    }

    private static bool IsHttps(string value) => Uri.TryCreate(value, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps;

    /// <summary>Opens one page of each portal and the files of one municipality, and says what we would no longer find. Empty: all is well.</summary>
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
            if (group.Key.File is null)
            {
                continue;
            }

            var file = await web.DownloadAsync(new Uri(Address(group.Key.File, Sample, "")), 40 * 1024 * 1024, cancellationToken);
            var figures = file.Ok ? PortalReader.Read(group.Key, group.ToList(), Sample, file.Content!) : null;
            problems.AddRange(figures is null ? [$"{group.Key.Name}: the file of a municipality cannot be read: {file.Problem ?? "it is not as expected"}"]
                : group.Where(l => figures.TrueForAll(f => f.Dataset != l.Dataset)).Select(l => $"{group.Key.Name}: the file has nothing about {l.Dataset} any more"));
            foreach (var json in group.Select(l => l.JsonAddress(Sample)).OfType<string>().Distinct(StringComparer.Ordinal))
            {
                if (await web.DownloadAsync(new Uri(json), 40 * 1024 * 1024, cancellationToken) is { Ok: false } gone)
                {
                    problems.Add($"{group.Key.Name}: {json} does not open: {gone.Problem ?? $"status {gone.Status}"}");
                }
            }
        }

        return problems;
    }
}
