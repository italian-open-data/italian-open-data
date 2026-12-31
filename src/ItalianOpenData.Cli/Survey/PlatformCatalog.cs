using System.Text.RegularExpressions;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Survey;

public enum PlatformKind
{
    Website,
    Transparency,
}

public enum AdapterStatus
{
    None,
    Planned,
    Available,
}

public sealed class Platform
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required PlatformKind Kind { get; init; }

    public required AdapterStatus Adapter { get; init; }

    /// <summary>It answers slowly, or wants a long wait between two requests: an update reads it while it does the rest (<see cref="Web.BackgroundReading{T}"/>).</summary>
    public bool Slow { get; init; }

    public required IReadOnlyList<Regex> MatchHost { get; init; }

    public required IReadOnlyList<string> MatchHtml { get; init; }

    /// <summary>Patterns on the HTTP <c>Server</c> header, which some hosting platforms brand.</summary>
    public IReadOnlyList<Regex> MatchServer { get; init; } = [];

    /// <summary>Text that only this platform puts in its robots.txt.</summary>
    public IReadOnlyList<string> MatchRobots { get; init; } = [];

    /// <summary>Patterns on the DNS answer for the host (CNAME targets and IP addresses).</summary>
    public IReadOnlyList<Regex> MatchDns { get; init; } = [];

    /// <summary>
    /// Text in the address of the platform's index (<c>/openweb/trasparenza</c>), on whatever host it is served: a page
    /// that links such an address leads to the platform, and the link is the transparency section.
    /// </summary>
    public IReadOnlyList<string> MatchLink { get; init; } = [];

    /// <summary>
    /// Not a vendor: any page of no other platform that lists, on its own site, the sections of the law.
    /// </summary>
    public bool MatchSections { get; init; }

    /// <summary>A site made with Volto, whose data list the sections of the law or some of them.</summary>
    public bool MatchVolto { get; init; }

    /// <summary>The sections kept on a site whose pages are the contents of a Drupal, asked by address.</summary>
    public bool MatchDrupalEntity { get; init; }

    /// <summary>The vendor's own site, linked as a credit at the foot of its portals: never a municipality's section.</summary>
    public IReadOnlyList<Regex> VendorHost { get; init; } = [];

    public bool Matches(Uri? uri, string? html, string? server = null) =>
        (uri is not null && (MatchesHost(uri) || MatchesLink(uri)))
        || (html is not null && MatchHtml.Concat(MatchLink).Any(m => html.Contains(m, StringComparison.OrdinalIgnoreCase)))
        || MatchesServer(server);

    public bool MatchesHost(Uri uri) => MatchHost.Any(r => r.IsMatch(uri.Host));

    public bool MatchesLink(Uri uri) => MatchLink.Any(m => uri.AbsoluteUri.Contains(m, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Recognition without opening any page: from the Server header and the robots.txt, which every site lets
    /// anyone read. Used for sites whose robots.txt forbids the rest.
    /// </summary>
    public bool MatchesFingerprint(Uri? uri, string? server, string? robots, IReadOnlyList<string>? dns = null) =>
        (uri is not null && MatchesHost(uri))
        || MatchesServer(server)
        || (robots is not null && MatchRobots.Any(m => robots.Contains(m, StringComparison.OrdinalIgnoreCase)))
        || (dns is not null && dns.Any(name => MatchDns.Any(r => r.IsMatch(name))));

    private bool MatchesServer(string? server) => server is not null && MatchServer.Any(r => r.IsMatch(server));
}

/// <summary>The known software platforms (catalog/platforms.yaml) and how to recognise them.</summary>
public sealed class PlatformCatalog
{
    public const string FileName = "catalog/platforms.yaml";

    public required string Version { get; init; }

    /// <summary>Whether an address is on the site of a vendor, not of a municipality.</summary>
    public bool IsVendorSite(Uri uri) => Platforms.Any(p => p.VendorHost.Any(r => r.IsMatch(uri.Host)));

    public required IReadOnlyList<Platform> Platforms { get; init; }

    /// <summary>The first platform of the given kind that matches the page (file order), or null.</summary>
    public Platform? Detect(PlatformKind kind, Uri? uri, string? html, string? server = null) =>
        Platforms.FirstOrDefault(p => p.Kind == kind && p.Matches(uri, html, server));

    /// <summary>The platform of the pages that are an index of the sections, whoever made them; null if the catalogue has none.</summary>
    public Platform? SectionIndex => Platforms.FirstOrDefault(p => p.MatchSections);

    /// <summary>The platform of the sections kept on a site made with Volto; null if the catalogue has none.</summary>
    public Platform? Volto => Platforms.FirstOrDefault(p => p.MatchVolto);

    /// <summary>The platform of the sections kept on a site that shows the contents of a Drupal; null if the catalogue has none.</summary>
    public Platform? DrupalEntity => Platforms.FirstOrDefault(p => p.MatchDrupalEntity);

    /// <summary>Like <see cref="Detect"/> but only from the address, for pages that cannot be downloaded.</summary>
    public Platform? DetectByHost(PlatformKind kind, Uri uri) =>
        Platforms.FirstOrDefault(p => p.Kind == kind && p.MatchesHost(uri));

    /// <summary>A link to a platform's portal: by its host, or by the shape of its address.</summary>
    public Platform? DetectByLink(PlatformKind kind, Uri uri) =>
        Platforms.FirstOrDefault(p => p.Kind == kind && (p.MatchesHost(uri) || p.MatchesLink(uri)));

    /// <summary>Recognition from the address, the Server header and robots.txt only (see <see cref="Platform.MatchesFingerprint"/>).</summary>
    public Platform? DetectByFingerprint(PlatformKind kind, Uri? uri, string? server, string? robots, IReadOnlyList<string>? dns = null) =>
        Platforms.FirstOrDefault(p => p.Kind == kind && p.MatchesFingerprint(uri, server, robots, dns));

    public static PlatformCatalog? Load(string root, Diagnostics diagnostics)
    {
        var map = YamlMap.Load(Path.Combine(root, FileName), FileName, diagnostics);
        return map is null ? null : Parse(map);
    }

    internal static PlatformCatalog? Parse(YamlMap map)
    {
        var version = map.String("version", required: true);
        var platforms = new List<Platform>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in map.MapList("platforms", required: true))
        {
            var id = item.String("id", required: true);
            var name = item.String("name", required: true);
            var kind = item.Enum<PlatformKind>("kind", required: true);
            var adapter = item.Enum<AdapterStatus>("adapter", required: true);
            var hosts = Patterns(item, "match_host");
            var html = item.StringList("match_html");
            var servers = Patterns(item, "match_server");
            var robots = item.StringList("match_robots");
            var dns = Patterns(item, "match_dns");
            var link = item.StringList("match_link");
            var vendor = Patterns(item, "vendor_host");
            var sections = item.Bool("match_sections") ?? false;
            var volto = item.Bool("match_volto") ?? false;
            var drupal = item.Bool("match_drupal_entity") ?? false;
            var slow = item.Bool("slow") ?? false;
            item.String("seen_in");
            item.ReportUnknownKeys();

            if (id is null || name is null || kind is null || adapter is null)
            {
                continue;
            }

            // The same vendor can make both the website and the transparency section: ids are unique per kind.
            if (!ids.Add($"{kind}/{id}"))
            {
                item.Error(item.MarkOf("id"), $"duplicate platform id '{id}' for kind {EnumText.ToSnake(kind.Value)}");
            }

            if (hosts.Count == 0 && html.Count == 0 && servers.Count == 0 && robots.Count == 0 && dns.Count == 0 && link.Count == 0 && !sections && !volto && !drupal)
            {
                item.Error($"platform '{id}' needs at least one of match_host, match_html, match_server, match_robots, match_dns, match_link, match_sections, match_volto, match_drupal_entity");
            }

            platforms.Add(new Platform
            {
                Id = id,
                Name = name,
                Kind = kind.Value,
                Adapter = adapter.Value,
                Slow = slow,
                MatchHost = hosts,
                MatchHtml = html,
                MatchServer = servers,
                MatchRobots = robots,
                MatchDns = dns,
                MatchLink = link,
                VendorHost = vendor,
                MatchSections = sections,
                MatchVolto = volto,
                MatchDrupalEntity = drupal,
            });
        }

        map.ReportUnknownKeys();
        return version is null || map.Diagnostics.HasErrors ? null : new PlatformCatalog { Version = version, Platforms = platforms };
    }

    private static List<Regex> Patterns(YamlMap item, string key)
    {
        var list = new List<Regex>();
        foreach (var pattern in item.StringList(key))
        {
            try
            {
                list.Add(new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)));
            }
            catch (ArgumentException ex)
            {
                item.Error(item.MarkOf(key), $"invalid regular expression '{pattern}': {ex.Message}");
            }
        }

        return list;
    }
}
