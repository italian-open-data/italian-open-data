using System.Text.RegularExpressions;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Survey;

public sealed class SurveyOptions
{
    public TimeSpan DelayPerHost { get; init; } = TimeSpan.FromSeconds(2);

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(25);

    /// <summary>Municipalities visited at once, all providers together: how many of one provider is decided by <see cref="Web.Providers"/>.</summary>
    public int MaxParallel { get; init; } = 16;

    /// <summary>How long to go on once only slow providers are left (<see cref="SlowTail{T}"/>); null: until the end.</summary>
    public TimeSpan? SlowPatience { get; init; }

    /// <summary>Pages larger than this are cut: a home page never needs more.</summary>
    public int MaxPageBytes { get; init; } = 3 * 1024 * 1024;

    public required string UserAgent { get; init; }

    /// <summary>
    /// Municipalities (ISTAT codes) where the vendor named by a marker in the page was tried and its adapter recognised nothing,
    /// or whose own index of the sections is already read: there an index of the sections wins over the marker.
    /// </summary>
    public IReadOnlySet<string> OwnIndex { get; init; } = new HashSet<string>();

    /// <summary>
    /// Transparency addresses already written in the municipalities' records (ISTAT code → address). They win over
    /// the link on the home page, which can lag behind a change of portal; if one no longer answers, the home page
    /// link is used.
    /// </summary>
    public IReadOnlyDictionary<string, Uri> KnownTransparency { get; init; } = new Dictionary<string, Uri>();

    /// <summary>The transparency address found by the last survey (ISTAT code → address): whose turn a municipality will have to wait for.</summary>
    public IReadOnlyDictionary<string, Uri> LastTransparency { get; init; } = new Dictionary<string, Uri>();

    /// <summary>The letters of the province of each municipality, by ISTAT code ("BT"): part of its reserved address.</summary>
    public IReadOnlyDictionary<string, string> Provinces { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// DNS-over-HTTPS endpoint (JSON API) used to see where an unreachable website is hosted; null to skip.
    /// </summary>
    public Uri? DnsOverHttps { get; init; } = new("https://dns.google/resolve");
}

/// <summary>
/// Visits each municipality's website, finds its "Amministrazione trasparente" and recognises the software
/// platforms behind both. Two or three requests per municipality; robots.txt is respected.
/// </summary>
public sealed partial class Surveyor
{
    private readonly HttpClient _client;
    private readonly PoliteFetcher _web;
    private readonly PlatformCatalog _platforms;
    private readonly SurveyOptions _options;
    private readonly Func<DateTimeOffset> _clock;
    private readonly TextWriter _log;
    private readonly Lock _logLock = new();

    public Surveyor(HttpClient client, PlatformCatalog platforms, SurveyOptions options, Func<DateTimeOffset> clock, TextWriter log, Providers? providers = null)
    {
        _client = client;
        _web = new PoliteFetcher(client, new FetcherOptions
        {
            UserAgent = options.UserAgent,
            DelayPerHost = options.DelayPerHost,
            Timeout = options.Timeout,
            MaxPageBytes = options.MaxPageBytes,
        }, providers);
        _platforms = platforms;
        _options = options;
        _clock = clock;
        _log = log;
    }

    /// <param name="stop">Checked before each municipality: once true, the rest are left for the next run.</param>
    public async Task<IReadOnlyList<SurveyEntry>> RunAsync(IReadOnlyList<IpaMunicipality> municipalities, CancellationToken cancellationToken, Func<bool>? stop = null)
    {
        var entries = await LaneQueue.RunAsync(
            municipalities,
            LanesAsync,
            _options.MaxParallel,
            m => SurveyAndLogAsync(m, cancellationToken),
            skip: IsLeftAlone,
            stop,
            _options.SlowPatience is { } patience ? new SlowTail<IpaMunicipality>(IsSlow, patience, () => DateTimeOffset.UtcNow) : null);
        return entries.OrderBy(e => e.IstatCode, StringComparer.Ordinal).ToList();
    }

    /// <summary>Whether a municipality waits for the next run because its site, or the vendor's portal it leads to, refuses or does not answer.</summary>
    public bool IsLeftAlone(IpaMunicipality municipality) =>
        (HtmlLinks.NormalizeWebsite(municipality.Website) is { } website && _web.Providers.IsLeftAlone(website))
        || (_options.LastTransparency.GetValueOrDefault(municipality.IstatCode) is { } portal && _web.Providers.IsLeftAlone(portal));

    private bool IsSlow(IpaMunicipality municipality) =>
        (HtmlLinks.NormalizeWebsite(municipality.Website) is { } website && _web.Providers.IsSlow(website))
        || (_options.LastTransparency.GetValueOrDefault(municipality.IstatCode) is { } portal && _web.Providers.IsSlow(portal));

    /// <summary>
    /// The queues of the site and those of the portal it led to last time, which is asked right after: 60 municipalities of
    /// a vendor that wants 30 seconds between two requests took every place and waited for each other, half an hour with nothing
    /// else read. On the portal's queues one more than its requests, so that the next is ready when a turn is free.
    /// </summary>
    private async Task<IReadOnlyList<Lane>> LanesAsync(IpaMunicipality municipality)
    {
        var lanes = HtmlLinks.NormalizeWebsite(municipality.Website) is { } website ? await _web.Providers.LanesAsync(website) : [];
        if (_options.LastTransparency.GetValueOrDefault(municipality.IstatCode) is not { } portal)
        {
            return lanes;
        }

        var after = await _web.Providers.LanesAsync(portal);
        return [.. lanes, .. after.Where(l => lanes.All(o => o.Key != l.Key)).Select(l => l with { Capacity = l.Capacity + 1 })];
    }

    private async Task<SurveyEntry> SurveyAndLogAsync(IpaMunicipality m, CancellationToken cancellationToken)
    {
        SurveyEntry entry;
        try
        {
            entry = await SurveyAsync(m, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // A fault of ours on one site must not lose the survey of all the others: recorded, tried again later.
            entry = new SurveyEntry
            {
                IstatCode = m.IstatCode,
                Name = m.Name,
                IpaCode = m.IpaCode,
                WebsiteListed = m.Website,
                SurveyedAt = _clock(),
                Result = EnumText.ToSnake(SurveyClass.WebsiteUnreachable),
                Problem = $"website: error of the survey itself ({ex.GetType().Name}: {ex.Message})",
            };
        }

        lock (_logLock)
        {
            _log.WriteLine($"  {entry.IstatCode} {entry.Name,-30} {entry.Result,-22} {entry.TransparencyPlatform ?? "-",-24} {entry.Problem}");
        }

        return entry;
    }

    /// <summary>Surveys a municipality; when its address turns out to be wrong, at the others it may have.</summary>
    public async Task<SurveyEntry> SurveyAsync(IpaMunicipality municipality, CancellationToken cancellationToken)
    {
        var entry = await SurveyAtAsync(municipality, cancellationToken);
        if (!OfficialAddress.IsWrong(entry))
        {
            return entry;
        }

        var unreachable = EnumText.ToSnake(SurveyClass.WebsiteUnreachable);
        var noLink = EnumText.ToSnake(SurveyClass.NoTransparencyLink);
        var website = Uri.TryCreate(entry.Website, UriKind.Absolute, out var url) ? url : HtmlLinks.NormalizeWebsite(municipality.Website);
        foreach (var other in OfficialAddress.Others(website, entry.Result != unreachable, municipality.Name, _options.Provinces.GetValueOrDefault(municipality.IstatCode)))
        {
            var found = await SurveyAtAsync(municipality with { Website = other.AbsoluteUri }, cancellationToken);
            found.WebsiteListed = municipality.Website;
            if (found.Result != unreachable && found.Result != noLink)
            {
                return found;
            }

            if (found.Result == noLink && entry.Result == unreachable)
            {
                entry = found; // a site without the link is better than none: the next address may have it
            }
        }

        return entry;
    }

    private async Task<SurveyEntry> SurveyAtAsync(IpaMunicipality municipality, CancellationToken cancellationToken)
    {
        var entry = new SurveyEntry
        {
            IstatCode = municipality.IstatCode,
            Name = municipality.Name,
            IpaCode = municipality.IpaCode,
            WebsiteListed = municipality.Website,
            SurveyedAt = _clock(),
            Result = EnumText.ToSnake(SurveyClass.WebsiteUnreachable),
        };

        var website = HtmlLinks.NormalizeWebsite(municipality.Website);
        if (website is null)
        {
            entry.Problem = OfficialAddress.NoAddress;
            return entry;
        }

        // 1. The institutional website (https first; then the address as listed; then the root of the host,
        //    because IndicePA sometimes lists a stale path).
        var home = await _web.GetBestAsync(website, tryRoot: true, cancellationToken);
        if (home.Ok && HtmlLinks.MetaRefresh(home.Html!, home.FinalUrl!) is { } refresh)
        {
            // An HTML redirect, followed like an HTTP one: once.
            var target = await _web.GetBestAsync(refresh, tryRoot: false, cancellationToken);
            if (target.Ok || target.RobotsBlocked)
            {
                home = target;
            }
        }

        var known = _options.KnownTransparency.GetValueOrDefault(municipality.IstatCode);
        if (home.Ok && SearchEngineRegex().IsMatch(home.FinalUrl!.Host))
        {
            // A redirect to Google is how some sites turn programs away: nothing of the municipality's was read, but for the
            // portal in the record, which has doors of its own.
            home = known is null
                ? new WebPage(false, website, null, null, $"anti-bot redirect to {home.FinalUrl.Host} instead of content", null, home.Robots)
                : home with { FinalUrl = website, Status = null, Html = string.Empty, Server = null };
        }
        else if (home.Ok && MissingSiteRegex().IsMatch(home.FinalUrl!.Host))
        {
            home = new WebPage(false, website, null, null, $"the address does not exist any more for its vendor ({home.FinalUrl.Host})", null, home.Robots);
        }

        entry.Website = (home.FinalUrl ?? website).AbsoluteUri;
        entry.WebsiteHttpStatus = home.Status;
        entry.WebsiteServer = home.Server ?? home.Robots?.Server;
        if (home.RobotsBlocked)
        {
            // We may not open the site, but robots.txt and the Server header are public and often name the vendor.
            var site = _platforms.DetectByFingerprint(PlatformKind.Website, home.FinalUrl, entry.WebsiteServer, home.Robots?.Text);
            var inferred = _platforms.DetectByFingerprint(PlatformKind.Transparency, home.FinalUrl, entry.WebsiteServer, home.Robots?.Text);
            entry.WebsitePlatform = site?.Id;
            SetTransparencyPlatform(entry, inferred);
            entry.Result = EnumText.ToSnake(SurveyClass.RobotsBlocked);
            entry.Problem = inferred is null
                ? "website: robots.txt forbids automated access"
                : "website: robots.txt forbids automated access (platform recognised from robots.txt and the Server header)";
            return entry;
        }

        if (!home.Ok)
        {
            entry.Problem = $"website: {home.Problem}";

            // The DNS answer is public: it often shows the hosting platform even when its servers refuse us.
            entry.WebsiteDns = await ResolveAsync((home.FinalUrl ?? website).Host, cancellationToken);
            if (entry.WebsiteDns is { Count: > 0 } dns)
            {
                entry.WebsitePlatform = _platforms.DetectByFingerprint(PlatformKind.Website, null, null, null, dns)?.Id;
                var inferred = _platforms.DetectByFingerprint(PlatformKind.Transparency, null, null, null, dns);
                SetTransparencyPlatform(entry, inferred);
                if (inferred is not null || entry.WebsitePlatform is not null)
                {
                    entry.Problem += " (platform recognised from DNS)";
                }
            }

            return entry;
        }

        entry.WebsitePlatform = (_platforms.Detect(PlatformKind.Website, home.FinalUrl, home.Html, home.Server)
            ?? _platforms.DetectByFingerprint(PlatformKind.Website, null, null, home.Robots?.Text))?.Id;
        entry.WebsiteGenerator = HtmlLinks.Generator(home.Html!);

        // 2. The link to "Amministrazione trasparente"; failing that, any link to a known vendor's portal.
        var links = PortalAnchors(home.Html!, home.FinalUrl!);
        var fromHome = HtmlLinks.FindTransparencyLink(links, home.FinalUrl!) ?? KnownPortalLinks(links).FirstOrDefault().Url;
        if (fromHome is null && known is null)
        {
            fromHome = HtmlLinks.FindTransparencyLink(await ScriptHome.LinksAsync(_web, home.Html!, home.FinalUrl!, cancellationToken), home.FinalUrl!);
        }

        if (known is not null && _platforms.IsVendorSite(known))
        {
            known = null;
        }

        var transparency = known ?? fromHome;
        if (known is not null && fromHome is not null && fromHome.Host == home.FinalUrl!.Host && known.Host != fromHome.Host)
        {
            // The address in the record is another site's, perhaps one application the municipality's page links (the
            // tenders): when that page is itself the index of the sections, and an adapter reads it, it is the section.
            var own = await _web.GetBestAsync(fromHome, tryRoot: false, cancellationToken);
            if (own.Ok && IsSectionIndex(own.Html!, own.FinalUrl!)
                && _platforms.Detect(PlatformKind.Transparency, own.FinalUrl, own.Html, own.Server) is { Adapter: AdapterStatus.Available } platformOfPage
                && !platformOfPage.MatchesHost(known))
            {
                transparency = own.FinalUrl!;
            }
        }

        if (transparency is null && ScriptHome.ContentAddress(home.Html!, home.FinalUrl!) is { } content && home.Robots?.Rules.IsAllowed(content) == false)
        {
            entry.Result = EnumText.ToSnake(SurveyClass.RobotsBlocked);
            entry.Problem = $"website: robots.txt forbids automated access to the site's content ({content.AbsolutePath})";
            return entry;
        }

        if (transparency is null)
        {
            entry.Result = EnumText.ToSnake(SurveyClass.NoTransparencyLink);
            entry.Problem = PassedOn(home.Html!, links.Count, municipality.Name) ? OfficialAddress.PassedOn
                : links.Count == 0 && home.Html!.Contains("<script", StringComparison.OrdinalIgnoreCase)
                ? "the home page is built by JavaScript: it has no link a program can follow"
                : "no link to 'Amministrazione trasparente' on the home page";
            return entry;
        }

        await RecogniseAsync(entry, transparency, known, fromHome, municipality, cancellationToken);
        if (entry.Result != EnumText.ToSnake(SurveyClass.UnknownPlatform) || (known is not null && entry.Problem is null && !HtmlLinks.SameSite(known.Host, home.FinalUrl!.Host)))
        {
            return entry; // recognised, or the portal in the record, which answers: only its maker is unknown
        }

        // 4. That link leads nowhere we know: the home page often has another one, in the footer or in the menu.
        foreach (var other in OtherLinks(links, home.FinalUrl!, [transparency, new Uri(entry.TransparencyUrl!)]).Take(MaxOtherLinks))
        {
            var found = new SurveyEntry { IstatCode = entry.IstatCode, Name = entry.Name, IpaCode = entry.IpaCode, Result = entry.Result };
            await RecogniseAsync(found, other, null, null, municipality, cancellationToken);
            if (found.Result != EnumText.ToSnake(SurveyClass.UnknownPlatform))
            {
                entry.TakeSection(found);
                return entry;
            }
        }

        if (links.Count >= MinLinksOfASite && !Names(home.Html!, municipality.Name))
        {
            // The domain expired and somebody else bought it (Carinola): nothing on it is the municipality's.
            entry.TakeSection(new SurveyEntry
            {
                IstatCode = entry.IstatCode, Name = entry.Name, IpaCode = entry.IpaCode, Result = EnumText.ToSnake(SurveyClass.NoTransparencyLink),
                Problem = OfficialAddress.PassedOn,
            });
        }

        return entry;
    }

    /// <summary>Other links of the home page followed when the first leads to nothing known.</summary>
    private const int MaxOtherLinks = 3;

    /// <summary>Links below which a home page may be only the shell of a site built by JavaScript, which names nobody.</summary>
    private const int MinLinksOfASite = 5;

    /// <summary>
    /// The links a home page has to "Amministrazione trasparente" besides those already followed: the portals known by their
    /// address first, then those a link of another kind leads to (a page of the portal), and at last the page above one deep inside the section ("…/amministrazione-trasparente/altri-contenuti/…").
    /// </summary>
    internal IReadOnlyList<Uri> OtherLinks(IReadOnlyList<HtmlLink> links, Uri home, IReadOnlyList<Uri> followed)
    {
        var others = links
            .Where(l => HtmlLinks.IsTransparencySection(l) && !HtmlLinks.IsAlboPretorio(l) && !HtmlLinks.IsShare(l) && !HtmlLinks.IsArchive(l))
            .OrderBy(HtmlLinks.Age)
            .ThenBy(l => _platforms.DetectByLink(PlatformKind.Transparency, l.Url) is null)
            .Select(l => l.Url);
        var portals = KnownPortalLinks(links.Where(l => !HtmlLinks.IsPast(l))).Select(p => p.Url).Where(u => u.AbsoluteUri.Contains("trasparen", StringComparison.OrdinalIgnoreCase));
        return others.Concat(portals).Concat(followed.Select(HtmlLinks.SectionAbove).OfType<Uri>())
            .Where(u => !HtmlLinks.SamePage(u, home) && !followed.Any(f => HtmlLinks.SamePage(u, f)))
            .DistinctBy(u => u.GetLeftPart(UriPartial.Query).TrimEnd('/'), StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Whether a page says, to who reads it, at least one of the words that make the name of the municipality. Its addresses do not count: an expired domain keeps the name.</summary>
    internal static bool Names(string html, string municipality)
    {
        var text = $"-{Loading.Slugs.Of(HtmlLinks.VisibleText(html), int.MaxValue)}-";
        var words = Loading.Slugs.Of(municipality).Split('-', StringSplitOptions.RemoveEmptyEntries);
        var telling = words.Where(w => w.Length >= 4).ToArray();
        return (telling.Length > 0 ? telling : words).Any(w => text.Contains($"-{w}-", StringComparison.Ordinal));
    }

    /// <summary>
    /// Whether a home page without the link to the section is somebody else's, who bought the domain when it expired: it never
    /// names the municipality, or it is about gambling (Castelvecchio Subequo: the buyers keep the name, that people search).
    /// </summary>
    internal static bool PassedOn(string html, int links, string municipality) =>
        (links >= MinLinksOfASite && !Names(html, municipality)) || GamblingRegex().Count(HtmlLinks.VisibleText(html)) >= MinGamblingWords;

    /// <summary>A municipality may write about gambling too, against it or for its own casino: not at every line of a home page without the section.</summary>
    private const int MinGamblingWords = 10;

    /// <summary>What the page a link leads to is: written in the entry with the address, the platform and the result.</summary>
    private async Task RecogniseAsync(SurveyEntry entry, Uri transparency, Uri? known, Uri? fromHome, IpaMunicipality municipality, CancellationToken cancellationToken)
    {
        entry.TransparencyUrl = transparency.AbsoluteUri;

        // Recognise the transparency platform: from the address, then from the page, then one level deeper
        //    (sites often have their own page that links or embeds the vendor's portal).
        var platform = _platforms.DetectByLink(PlatformKind.Transparency, transparency);
        var page = await _web.GetBestAsync(transparency, tryRoot: false, cancellationToken);
        if (!page.Ok && !page.RobotsBlocked && known is not null && fromHome is not null && fromHome.AbsoluteUri != known.AbsoluteUri)
        {
            // The address in the record no longer answers: the home page may know the new one.
            transparency = fromHome;
            entry.TransparencyUrl = transparency.AbsoluteUri;
            platform = _platforms.DetectByLink(PlatformKind.Transparency, transparency);
            page = await _web.GetBestAsync(transparency, tryRoot: false, cancellationToken);
        }

        if (page.Ok && SearchEngineRegex().IsMatch(page.FinalUrl!.Host))
        {
            // Some portals answer programs with a redirect to Google: a closed door, not a page.
            page = new WebPage(false, transparency, page.Status, null, $"anti-bot redirect to {page.FinalUrl.Host} instead of content", page.Server, page.Robots);
        }

        entry.TransparencyHttpStatus = page.Status;
        var recognisedFromDns = false;
        var closedPortal = false;
        if (page.Ok)
        {
            entry.TransparencyUrl = page.FinalUrl!.AbsoluteUri;
            entry.TransparencyGenerator = HtmlLinks.Generator(page.Html!);
            if (platform is null && !(_options.OwnIndex.Contains(municipality.IstatCode) && IsLawIndex(page.Html!, page.FinalUrl!)))
            {
                platform = _platforms.Detect(PlatformKind.Transparency, page.FinalUrl, page.Html, page.Server);
            }

            if (platform is not null && platform.MatchLink.Count > 0 && !platform.MatchesLink(page.FinalUrl!) && !platform.MatchesHost(page.FinalUrl!))
            {
                // The municipality's own page points to the portal ("Trasparenza dal 01-02.2026"): the portal is the section,
                // unless it is only the archive of the one before ("fino al 31.01.2026").
                var anchors = HtmlLinks.Anchors(page.Html!, page.FinalUrl!);
                var portal = KnownPortalLinks(anchors.Where(l => !HtmlLinks.IsArchive(l))).FirstOrDefault(p => p.Platform == platform).Url;
                if (portal is not null)
                {
                    entry.TransparencyUrl = portal.AbsoluteUri;
                }
                else if (KnownPortalLinks(anchors).Any(p => p.Platform == platform))
                {
                    platform = null;
                }
            }

            if (platform is null && IsLawIndex(page.Html!, page.FinalUrl!))
            {
                platform = _platforms.SectionIndex;

                // A cover page shows some of the sections and links them all ("Visualizza tutte le sezioni").
                if (AllSectionsLink(OwnLinks(PortalAnchors(page.Html!, page.FinalUrl!), page.FinalUrl!)) is { } all
                    && await _web.GetBestAsync(all, tryRoot: false, cancellationToken) is { Ok: true } whole && IsLawIndex(whole.Html!, whole.FinalUrl!))
                {
                    entry.TransparencyUrl = whole.FinalUrl!.AbsoluteUri;
                }
            }

            if (platform is null && await ScriptHome.VoltoContentsAsync(_web, page.Html!, page.FinalUrl!, cancellationToken) is { Count: > 0 } contents)
            {
                // The page shows by JavaScript what it has: the sections, or a link to the portal.
                if (KnownPortalLinks(contents.Where(l => HtmlLinks.IsTransparency(l) && !HtmlLinks.IsPast(l))).FirstOrDefault() is { Url: not null } portal)
                {
                    platform = portal.Platform;
                    entry.TransparencyUrl = portal.Url.AbsoluteUri;
                }
                else if (SectionsLinked(contents, page.FinalUrl!, MainSections) >= 5)
                {
                    platform = _platforms.Volto;
                }
            }

            if (platform is null && SectionsLinked(await ScriptHome.DrupalContentsAsync(_web, page.Html!, page.FinalUrl!, cancellationToken), page.FinalUrl!, MainSections) >= 5)
            {
                platform = _platforms.DrupalEntity;
            }

            if (platform is null)
            {
                (platform, var deeper, closedPortal) = await LookDeeperAsync(page.FinalUrl!, page.Html!, municipality.Name, cancellationToken);
                if (deeper is not null)
                {
                    entry.TransparencyUrl = deeper.AbsoluteUri;
                }
            }
        }
        else if (page.RobotsBlocked)
        {
            platform ??= _platforms.DetectByFingerprint(PlatformKind.Transparency, page.FinalUrl, page.Robots?.Server, page.Robots?.Text);
        }
        else
        {
            // The municipality's page may send to the portal, which then does not answer: its address says whose it is.
            platform ??= (page.FinalUrl is { } sentTo ? _platforms.DetectByLink(PlatformKind.Transparency, sentTo) : null)
                ?? _platforms.DetectByFingerprint(PlatformKind.Transparency, null, page.Server, null);
            if (platform is null)
            {
                // As for websites: the DNS answer is public, and often names the vendor of a portal that refuses us.
                entry.TransparencyDns = await ResolveAsync((page.FinalUrl ?? transparency).Host, cancellationToken);
                if (entry.TransparencyDns is { Count: > 0 } dns)
                {
                    platform = _platforms.DetectByFingerprint(PlatformKind.Transparency, null, null, null, dns);
                    recognisedFromDns = platform is not null;
                }
            }
        }

        SetTransparencyPlatform(entry, platform);
        if (page.RobotsBlocked || closedPortal)
        {
            entry.Result = EnumText.ToSnake(SurveyClass.RobotsBlocked);
            entry.Problem = "transparency page: robots.txt forbids automated access";
        }
        else if (platform is not null)
        {
            entry.Result = EnumText.ToSnake(SurveyClass.KnownPlatform);
            entry.Problem = page.Ok ? null : $"transparency page: {page.Problem} (platform recognised from {(recognisedFromDns ? "DNS" : "its address")})";
        }
        else
        {
            entry.Result = EnumText.ToSnake(SurveyClass.UnknownPlatform);
            entry.Problem = page.Ok ? null : $"transparency page: {page.Problem}";
        }
    }

    /// <summary>Whether a page links, on its own site, the sections every "Amministrazione trasparente" has.</summary>
    internal static bool IsSectionIndex(string html, Uri url) => SectionsLinked(html, url, SectionsOfEveryIndex) >= 3;

    /// <summary>An index of the sections also when it lists only the main ones, with the subsections one level down.</summary>
    internal static bool IsLawIndex(string html, Uri url) => IsSectionIndex(html, url) || SectionsLinked(html, url, MainSections) >= 5;

    private static int SectionsLinked(string html, Uri url, HashSet<string> names) => SectionsLinked(HtmlLinks.Anchors(html, url), url, names);

    private static int SectionsLinked(IEnumerable<HtmlLink> links, Uri url, HashSet<string> names) =>
        links
            .Where(l => HtmlLinks.SameSite(l.Url.Host, url.Host))
            .SelectMany(l => new[] { Discovery.SectionNames.Normalize(l.Text), Discovery.SectionNames.FromAddress(l.Url) })
            .Where(names.Contains)
            .Distinct(StringComparer.Ordinal)
            .Count();

    /// <summary>
    /// The page of the same site a presentation page leads to: the index itself ("Tutte le sezioni"), or, on the site of a
    /// union, the page of this municipality and never that of another.
    /// </summary>
    internal static Uri? OwnIndexLink(IReadOnlyList<HtmlLink> links, Uri page, string municipality)
    {
        var own = OwnLinks(links, page);
        var named = own.Select(l => l.Url).FirstOrDefault(u => links.Any(l => l.Url == u && HtmlLinks.IsTransparency(l) && l.Text.Trim().EndsWith(" " + municipality, StringComparison.OrdinalIgnoreCase)));
        return named ?? AllSectionsLink(own) ?? own.Select(l => l.Url).FirstOrDefault(u => links.Any(l => l.Url == u && l.Text.Trim().Equals("Amministrazione trasparente", StringComparison.OrdinalIgnoreCase)));
    }

    private static Uri? AllSectionsLink(IEnumerable<(string Text, Uri Url)> links) =>
        links.FirstOrDefault(l => l.Text.EndsWith("tutte le sezioni", StringComparison.Ordinal)).Url;

    /// <summary>The links to other pages of the same site, their text normalised.</summary>
    private static List<(string Text, Uri Url)> OwnLinks(IEnumerable<HtmlLink> links, Uri page) =>
        links.Where(l => HtmlLinks.SameSite(l.Url.Host, page.Host) && l.Url.GetLeftPart(UriPartial.Query).TrimEnd('/') != page.GetLeftPart(UriPartial.Query).TrimEnd('/') && !HtmlLinks.IsAlboPretorio(l))
            .Select(l => (Discovery.SectionNames.Normalize(l.Text), l.Url)).ToList();

    private static readonly HashSet<string> MainSections = new(StringComparer.Ordinal)
    {
        "disposizioni generali", "organizzazione", "consulenti e collaboratori", "personale", "bandi di concorso", "performance", "enti controllati",
        "sovvenzioni contributi sussidi vantaggi economici", "bilanci", "beni immobili e gestione patrimonio", "pagamenti dell amministrazione",
        "opere pubbliche", "pianificazione e governo del territorio", "informazioni ambientali",
    };

    private static readonly HashSet<string> SectionsOfEveryIndex = new(StringComparer.Ordinal)
    {
        "bilancio preventivo e consuntivo", "tassi di assenza", "dotazione organica", "dati sui pagamenti", "patrimonio immobiliare",
    };

    private static void SetTransparencyPlatform(SurveyEntry entry, Platform? platform)
    {
        entry.TransparencyPlatform = platform?.Id;
        entry.Adapter = platform is null ? null : EnumText.ToSnake(platform.Adapter);
    }

    /// <summary>The links of a page, without those to the vendors' own sites ("Amministrazione trasparente a riuso", at the foot).</summary>
    private List<HtmlLink> PortalAnchors(string html, Uri url) =>
        HtmlLinks.Anchors(html, url).Where(l => !_platforms.IsVendorSite(l.Url)).ToList();

    /// <summary>Links that point to the host of a known transparency platform, those that mention it first.</summary>
    private IEnumerable<(Uri Url, Platform Platform)> KnownPortalLinks(IEnumerable<HtmlLink> links) =>
        links
            .Where(l => !HtmlLinks.IsAlboPretorio(l))
            .Select(l => (Link: l, Platform: _platforms.DetectByLink(PlatformKind.Transparency, l.Url)))
            .Where(x => x.Platform is not null)
            .OrderBy(x => HtmlLinks.Age(x.Link))
            .ThenByDescending(x => (x.Link.Text + " " + x.Link.Url.AbsoluteUri).Contains("traspar", StringComparison.OrdinalIgnoreCase))
            .Select(x => (x.Link.Url, x.Platform!));

    private async Task<(Platform? Platform, Uri? Url, bool Closed)> LookDeeperAsync(Uri pageUrl, string html, string municipality, CancellationToken cancellationToken)
    {
        var anchors = PortalAnchors(html, pageUrl);

        // A link to a known vendor's portal settles it without another request, unless it is the archive of an old one.
        foreach (var (url, platform) in KnownPortalLinks(anchors.Where(l => !HtmlLinks.IsPast(l))))
        {
            return (platform, url, false);
        }

        var candidates = new List<Uri>();
        candidates.AddRange(HtmlLinks.Iframes(html, pageUrl));
        if (OwnIndexLink(anchors, pageUrl, municipality) is { } own)
        {
            candidates.Add(own);
        }

        var next = HtmlLinks.FindTransparencyLink(
            anchors.Where(l => !HtmlLinks.SameSite(l.Url.Host, pageUrl.Host) && !HtmlLinks.IsShare(l) && !HtmlLinks.IsArchive(l)).ToList(),
            pageUrl);
        if (next is not null)
        {
            candidates.Add(next);
        }

        Uri? closed = null;
        foreach (var candidate in candidates.Take(3))
        {
            var byHost = _platforms.DetectByHost(PlatformKind.Transparency, candidate);
            if (byHost is not null)
            {
                return (byHost, candidate, false);
            }

            var deeper = await _web.GetBestAsync(candidate, tryRoot: false, cancellationToken);
            if (deeper.RobotsBlocked && candidate == next)
            {
                closed = candidate; // the section is there, on a portal that forbids programs
            }

            if (deeper.Ok && !IsLawIndex(deeper.Html!, deeper.FinalUrl!) && _platforms.Detect(PlatformKind.Transparency, deeper.FinalUrl, deeper.Html, deeper.Server) is null
                && OwnIndexLink(PortalAnchors(deeper.Html!, deeper.FinalUrl!), deeper.FinalUrl!, municipality) is { } inside)
            {
                deeper = await _web.GetBestAsync(inside, tryRoot: false, cancellationToken); // the portal has a home page of its own
            }

            var found = deeper.Ok ? _platforms.Detect(PlatformKind.Transparency, deeper.FinalUrl, deeper.Html, deeper.Server) : null;
            if (found is null && deeper.Ok && IsLawIndex(deeper.Html!, deeper.FinalUrl!))
            {
                found = _platforms.SectionIndex;
            }

            if (found is not null)
            {
                return (found, deeper.FinalUrl, false);
            }
        }

        return (null, closed, closed is not null);
    }

    [GeneratedRegex(@"^(?:www\.)?(?:google|bing)\.[a-z.]+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SearchEngineRegex();

    /// <summary>Whether an address is a search engine's, where some sites send the programs that visit them.</summary>
    internal static bool IsSearchEngine(string? address) => Uri.TryCreate(address, UriKind.Absolute, out var url) && SearchEngineRegex().IsMatch(url.Host);

    /// <summary>Where a vendor sends who asks for a site it no longer has.</summary>
    [GeneratedRegex(@"^notfound\.municipiumapp\.it$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MissingSiteRegex();

    [GeneratedRegex(@"\bcasin[oò]\b|\bscommesse\b|\bslot machine\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GamblingRegex();

    /// <summary>CNAME targets and addresses for a host, through DNS-over-HTTPS; null if unavailable.</summary>
    private async Task<List<string>?> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        if (_options.DnsOverHttps is null)
        {
            return null;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            var url = new Uri($"{_options.DnsOverHttps}?name={Uri.EscapeDataString(host)}&type=A");
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("Accept", "application/dns-json");
            using var response = await _client.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var json = await System.Text.Json.JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token);
            return ParseDnsAnswer(json);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException || Web.HttpText.IsUnreadable(ex))
        {
            return null;
        }
    }

    /// <summary>The "data" of each answer of a DNS JSON response, without trailing dots.</summary>
    internal static List<string> ParseDnsAnswer(System.Text.Json.JsonDocument json)
    {
        var names = new List<string>();
        if (json.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
            && json.RootElement.TryGetProperty("Answer", out var answers)
            && answers.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            foreach (var answer in answers.EnumerateArray())
            {
                if (answer.TryGetProperty("data", out var data) && data.GetString() is { Length: > 0 } text)
                {
                    names.Add(text.TrimEnd('.').ToLowerInvariant());
                }
            }
        }

        return names;
    }
}
