using ItalianOpenData.National;
using ItalianOpenData.Survey;
using ItalianOpenData.Util;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Services;

/// <summary>A municipality to visit, and which of its pages are due.</summary>
public sealed record ServiceVisit(string IstatCode, string Name, Uri Website, IReadOnlyList<string> Datasets, IReadOnlyList<ServicePage> Known);

/// <summary>
/// Reads the pages of the services of the municipalities: one request each, and the home page only when it must say where they are. The waste
/// calendar has no fixed place: it is searched for (<see cref="WasteCalendarSearch"/>), with ten requests or so, five more at most for the recycling centre and bulky waste.
/// robots.txt is respected, and nothing of what the pages list is kept.
/// </summary>
public sealed class ServicePageReader(PoliteFetcher web, Func<DateTimeOffset> clock, TextWriter log, TimeSpan? slowPatience = null)
{
    /// <summary>A better reader reads again, at once, the pages it could not make out before.</summary>
    public const int Version = 1;

    /// <summary>Since this one the page of the places also says where their sheets are: those found before are read again without waiting for their month.</summary>
    public const int PlacesVersion = 3;

    /// <summary>Since this one the search of the calendar also looks for the recycling centre and bulky waste: who was read before is searched once more.</summary>
    public const int CalendarVersion = 2;

    /// <summary>Those of the other sites were already read by this version; the next one is for OpenCity and ComWeb (<see cref="PlaceIndexes"/>).</summary>
    private const int SheetsVersion = 2;

    /// <summary>Municipalities visited at once, all providers together: how many of one provider is decided by <see cref="Providers"/>.</summary>
    private const int MaxParallel = 48;

    public static readonly IReadOnlyList<string> Datasets = [.. ServicePageFinder.Datasets, WasteCalendars.Dataset];

    private readonly Lock _logLock = new();

    /// <summary>
    /// The municipalities with a page due. Only those whose home page opened at the last survey, and is the municipality's: the others
    /// are tried again by the survey.
    /// </summary>
    public static List<ServiceVisit> Due(IEnumerable<SurveyEntry> surveys, ServiceFile known, TimeSpan? maxAge, DateTimeOffset now)
    {
        var pages = known.Pages.ToLookup(p => p.IstatCode, StringComparer.Ordinal);
        var visits = surveys.Where(IsOpen).Select(e => new ServiceVisit(e.IstatCode, e.Name, new Uri(e.Website!), Datasets, pages[e.IstatCode].ToList())).ToList();
        if (maxAge is not { } age)
        {
            return visits;
        }

        return visits
            .Select(v => (Visit: v with { Datasets = v.Datasets.Where(d => DueAt(v, d) <= now).ToList() }, Since: v.Datasets.Min(d => DueAt(v, d))))
            .Where(v => v.Visit.Datasets.Count > 0)
            .OrderBy(v => v.Since)
            .Select(v => v.Visit)
            .ToList();

        // Those read again for the sheets, or for the recycling centre, come after the ones whose month is over.
        DateTimeOffset DueAt(ServiceVisit visit, string dataset) => Page(visit, dataset) is { } known && (LacksSheets(known) || LacksServices(known)) ? Earlier(now, MonthlyAt(visit, dataset)) : MonthlyAt(visit, dataset);

        DateTimeOffset MonthlyAt(ServiceVisit visit, string dataset) => Rotation.DueAt(Page(visit, dataset) is { } page && !IsOutdated(page) ? page.Attempt() : null, visit.IstatCode, age);
    }

    /// <summary>What a better reader may now understand: not a page it already counted, nor one that did not open.</summary>
    private static bool IsOutdated(ServicePage page) =>
        page.ReaderVersion < Version && page.Reason is null && page.Outcome is not null && page.Outcome != EnumText.ToSnake(ServiceOutcome.Found);

    private static bool LacksSheets(ServicePage page) =>
        page.Dataset == ServicePageFinder.Places && page.ReaderVersion < (PlaceIndexes.IsAddress(page.Url) ? PlacesVersion : SheetsVersion) && page.Reason is null && page.Outcome == EnumText.ToSnake(ServiceOutcome.Found);

    private static bool LacksServices(ServicePage page) =>
        page.Dataset == WasteCalendars.Dataset && page.ReaderVersion < CalendarVersion && page.Reason is null && page.Outcome is not null;

    private static DateTimeOffset Earlier(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    private static int VersionOf(string dataset) => dataset switch { ServicePageFinder.Places => PlacesVersion, WasteCalendars.Dataset => CalendarVersion, _ => Version };

    internal static bool IsOpen(SurveyEntry entry) =>
        entry.WebsiteHttpStatus == 200 && Uri.TryCreate(entry.Website, UriKind.Absolute, out _) && entry.Problem?.StartsWith("website:", StringComparison.Ordinal) != true;

    private static ServicePage? Page(ServiceVisit visit, string dataset) => visit.Known.FirstOrDefault(p => p.Dataset == dataset);

    public bool IsLeftAlone(ServiceVisit visit) => web.Providers.IsLeftAlone(visit.Website);

    /// <param name="stop">Checked before each municipality: once true, the rest are left for the next run.</param>
    public async Task<IReadOnlyList<ServicePage>> RunAsync(IReadOnlyList<ServiceVisit> visits, Func<bool>? stop, CancellationToken cancellationToken)
    {
        var read = await LaneQueue.RunAsync(
            visits,
            v => web.Providers.LanesAsync(v.Website),
            MaxParallel,
            v => ReadAndLogAsync(v, cancellationToken),
            skip: IsLeftAlone,
            stop,
            slowPatience is { } patience ? new SlowTail<ServiceVisit>(v => web.Providers.IsSlow(v.Website), patience, () => DateTimeOffset.UtcNow) : null);
        return read.SelectMany(p => p).OrderBy(p => p.IstatCode, StringComparer.Ordinal).ThenBy(p => p.Dataset, StringComparer.Ordinal).ToList();
    }

    /// <summary>The pages read take the place of what was known of them.</summary>
    public static ServiceFile Merge(ServiceFile known, IReadOnlyList<ServicePage> read)
    {
        var again = read.Select(p => (p.IstatCode, p.Dataset)).ToHashSet();
        return new ServiceFile
        {
            Pages = known.Pages.Where(p => !again.Contains((p.IstatCode, p.Dataset))).Concat(read).OrderBy(p => p.IstatCode, StringComparer.Ordinal).ThenBy(p => p.Dataset, StringComparer.Ordinal).ToList(),
        };
    }

    private async Task<IReadOnlyList<ServicePage>> ReadAndLogAsync(ServiceVisit visit, CancellationToken cancellationToken)
    {
        IReadOnlyList<ServicePage> pages;
        try
        {
            pages = await ReadAsync(visit, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // A fault of ours on one site must not lose all the others: recorded, tried again later.
            pages = visit.Datasets.Select(d => Failed(visit, d, Page(visit, d)?.Url, null, $"error of the reader itself ({ex.GetType().Name}: {ex.Message})")).ToList();
        }

        lock (_logLock)
        {
            log.WriteLine($"  {visit.IstatCode} {visit.Name,-30} {string.Join(" | ", pages.Select(p => $"{p.Dataset} {(p.Problem ?? p.Outcome)}{(p is { Problem: null, Items: > 0 } ? $" {(p.IsTotal ? "" : "at least ")}{p.Items}" : "")}{(p is { Problem: null, Year: { } year } ? $" of {year}" : "")}{(p is { Problem: null, Places.Count: > 0 } ? $" ({string.Join(", ", p.Places.Select(s => s.Items > 1 ? $"{s.Kind} {s.Items}" : s.Kind))})" : "")}"))}");
        }

        return pages;
    }

    internal async Task<IReadOnlyList<ServicePage>> ReadAsync(ServiceVisit visit, CancellationToken cancellationToken)
    {
        Task<WebPage>? home = null;
        var pages = new List<ServicePage>();
        var lists = visit with { Datasets = visit.Datasets.Where(d => d != WasteCalendars.Dataset).ToList() };
        if (lists.Datasets.Count > 0)
        {
            pages.AddRange(await ReadListsAsync(lists, () => home ??= HomeAsync(), cancellationToken));
        }

        if (visit.Datasets.Contains(WasteCalendars.Dataset))
        {
            pages.Add(await ReadCalendarAsync(visit, () => home ??= HomeAsync(), cancellationToken));
        }

        return pages;

        async Task<WebPage> HomeAsync()
        {
            var page = await web.GetBestAsync(visit.Website, tryRoot: true, cancellationToken);
            return page.Ok && HtmlLinks.MetaRefresh(page.Html!, page.FinalUrl!) is { } refresh && await web.GetBestAsync(refresh, tryRoot: false, cancellationToken) is { Ok: true } target ? target : page;
        }
    }

    private async Task<ServicePage> ReadCalendarAsync(ServiceVisit visit, Func<Task<WebPage>> homePage, CancellationToken cancellationToken)
    {
        var now = clock();
        var known = Page(visit, WasteCalendars.Dataset);
        if (known is { Reason: null } && IsStillGood(known, now) && await StillOpensAsync() is { } same)
        {
            return same with { Places = await StillThereAsync([]) };
        }

        var home = await homePage();
        if (!home.Ok)
        {
            return Failed(visit, WasteCalendars.Dataset, known?.Url, home, null);
        }

        var found = await new WasteCalendarSearch(web).FindAsync(home, visit.Name, now.Year, cancellationToken);
        var services = await StillThereAsync(found.Services);
        if (found.Outcome != ServiceOutcome.Found && await StillOpensAsync() is { } old)
        {
            return old with { Places = services }; // the map of the site can miss, one day, what it had the month before
        }

        return found.Failure is { } failure
            ? Failed(visit, WasteCalendars.Dataset, known?.Url, failure, null) with { Places = services }
            : new ServicePage
            {
                IstatCode = visit.IstatCode,
                Dataset = WasteCalendars.Dataset,
                Url = found.Url?.AbsoluteUri,
                Outcome = EnumText.ToSnake(found.Outcome),
                Items = found.Items,
                IsTotal = found.Outcome == ServiceOutcome.Empty,
                Year = found.Year,
                Places = services,
                ReadAt = now,
                AttemptedAt = now,
                ReaderVersion = CalendarVersion,
            };

        // The calendar found the last time, when its address still answers.
        async Task<ServicePage?> StillOpensAsync() =>
            known is { Url: { } url } && known.Outcome == EnumText.ToSnake(ServiceOutcome.Found) && await web.GetAsync(new Uri(url), cancellationToken) is { Ok: true }
                ? known with { ReadAt = now, AttemptedAt = now, Reason = null, Problem = null, Failures = 0, ReaderVersion = CalendarVersion }
                : null;

        // What was found now, and of what was found the last time the pages that still open.
        async Task<IReadOnlyList<PlaceSheet>> StillThereAsync(IReadOnlyList<PlaceSheet> found)
        {
            var all = found.ToList();
            foreach (var old in (known?.Places ?? []).Where(o => !found.Any(f => f.Kind == o.Kind)))
            {
                if (await web.GetAsync(new Uri(old.Url), cancellationToken) is { Ok: true })
                {
                    all.Add(old);
                }
            }

            return all.OrderBy(s => s.Kind != WasteCalendars.RecyclingCentre).ToList();
        }
    }

    /// <summary>A calendar of this year is only opened again, one request, until December: then the next one comes out, and it is searched for.</summary>
    private static bool IsStillGood(ServicePage calendar, DateTimeOffset now) =>
        calendar.Outcome == EnumText.ToSnake(ServiceOutcome.Found) && calendar.ReaderVersion == CalendarVersion
        && (calendar.Year is { } year ? year > now.Year || (year == now.Year && now.Month < 12) : now.Month is > 1 and < 12);

    private async Task<IReadOnlyList<ServicePage>> ReadListsAsync(ServiceVisit visit, Func<Task<WebPage>> homePage, CancellationToken cancellationToken)
    {
        // A page that opened last time is asked directly; the home page is opened when one of them must be found, or found again.
        var links = visit.Datasets.ToDictionary(d => d, d => Page(visit, d) is { Url: { } known, Reason: null } ? new Uri(known) : null, StringComparer.Ordinal);
        if (links.Values.Any(u => u is null))
        {
            var home = await homePage();
            if (!home.Ok)
            {
                var closed = visit.Datasets.Where(d => links[d] is null).Select(d => Failed(visit, d, Page(visit, d)?.Url, home, null)).ToList();
                var open = visit with { Datasets = visit.Datasets.Where(d => links[d] is not null).ToList() };
                return open.Datasets.Count == 0 ? closed : [.. closed, .. await ReadPagesAsync(open, links, cancellationToken)];
            }

            var anchors = HtmlLinks.Anchors(home.Html!, home.FinalUrl!);
            foreach (var dataset in visit.Datasets.Where(d => links[d] is null))
            {
                links[dataset] = ServicePageFinder.Link(anchors, home.FinalUrl!, dataset);
            }
        }

        return await ReadPagesAsync(visit, links, cancellationToken);
    }

    private async Task<IReadOnlyList<ServicePage>> ReadPagesAsync(ServiceVisit visit, Dictionary<string, Uri?> links, CancellationToken cancellationToken)
    {
        var pages = new List<ServicePage>();
        var opened = new Dictionary<Uri, WebPage>();
        foreach (var dataset in visit.Datasets)
        {
            if (links[dataset] is not { } url)
            {
                pages.Add(new ServicePage { IstatCode = visit.IstatCode, Dataset = dataset, Outcome = EnumText.ToSnake(ServiceOutcome.NoLink), ReadAt = clock(), AttemptedAt = clock(), ReaderVersion = VersionOf(dataset) });
                continue;
            }

            var page = await OpenAsync(url);
            if (page.Ok && ServicePageFinder.ListLink(HtmlLinks.Anchors(page.Html!, page.FinalUrl!), page.FinalUrl!, dataset) is { } list && await OpenAsync(list) is { Ok: true } whole
                && HtmlLinks.SameSite(whole.FinalUrl!.Host, list.Host))
            {
                (url, page) = (list, whole);
            }

            if (!page.Ok || !HtmlLinks.SameSite(page.FinalUrl!.Host, url.Host))
            {
                pages.Add(Failed(visit, dataset, url.AbsoluteUri, page, page.Ok ? $"it leads to another site ({page.FinalUrl!.Host})" : null));
                continue;
            }

            var (outcome, items, isTotal) = ServicePageFinder.Read(page.Html!, page.FinalUrl!, dataset);
            var places = dataset == ServicePageFinder.Places && outcome != ServiceOutcome.Empty ? await PlacesAsync(page, isTotal ? items : null) : [];
            pages.Add(new ServicePage
            {
                IstatCode = visit.IstatCode,
                Dataset = dataset,
                Url = url.AbsoluteUri,
                Outcome = EnumText.ToSnake(outcome),
                Items = items,
                IsTotal = isTotal,
                Places = places,
                ReadAt = clock(),
                AttemptedAt = clock(),
                ReaderVersion = VersionOf(dataset),
            });
        }

        return pages;

        async Task<IReadOnlyList<PlaceSheet>> PlacesAsync(WebPage list, int? total)
        {
            if (await PlaceIndexes.FindAsync(web, list.Html!, list.FinalUrl!, cancellationToken) is { } own)
            {
                return own;
            }

            foreach (var address in PlaceSheets.MapsOf(list.Html!, list.FinalUrl!))
            {
                if (await web.DownloadAsync(address, 5 << 20, cancellationToken) is { Ok: true, Content: { } bytes } && PlaceSheets.InMap(System.Text.Encoding.UTF8.GetString(bytes), list.FinalUrl!) is { Count: > 0 } map)
                {
                    return PlaceSheets.Find(list.Html!, list.FinalUrl!, total, map);
                }
            }

            return PlaceSheets.Find(list.Html!, list.FinalUrl!, total, map: null);
        }

        async Task<WebPage> OpenAsync(Uri url) => opened.TryGetValue(url, out var known) ? known : opened[url] = await web.GetAsync(url, cancellationToken);
    }

    /// <summary>The attempt that failed, over what was known.</summary>
    private ServicePage Failed(ServiceVisit visit, string dataset, string? url, WebPage? page, string? problem)
    {
        var reason = page is { RobotsBlocked: true } ? Reason.RobotsTxt : page is { Ok: true } ? Reason.NotFound : Reasons.OfRequest(page?.Status is >= 400 ? page.Status : null, problem ?? page?.Problem);
        var known = Page(visit, dataset);
        return (known ?? new ServicePage { IstatCode = visit.IstatCode, Dataset = dataset, AttemptedAt = clock() }) with
        {
            Url = url,
            AttemptedAt = clock(),
            Reason = Reasons.ToText(reason),
            Problem = problem ?? page?.Problem ?? "robots.txt forbids automated access",
            Failures = (known?.Failures ?? 0) + 1,
            ReaderVersion = VersionOf(dataset),
        };
    }
}
