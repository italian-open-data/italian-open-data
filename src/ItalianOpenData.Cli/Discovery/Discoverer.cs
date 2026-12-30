using System.Diagnostics;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Model;
using ItalianOpenData.Survey;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Discovery;

public sealed class DiscoveryOptions
{
    /// <summary>Most recent editions kept per dataset (older ones are not read).</summary>
    public int MaxPeriods { get; init; } = 3;

    /// <summary>Requests a municipality may cost for loading documents, on top of the section pages.</summary>
    public int MaxDocumentRequests { get; init; } = 240;

    /// <summary>Of those, how many one dataset may use, so a long list does not starve the next datasets.</summary>
    public int MaxDocumentRequestsPerDataset { get; init; } = 8;

    /// <summary>The same for a dataset that has no periods (the statute, a service charter): a record lists at most three files of it.</summary>
    public int MaxDocumentRequestsWithoutPeriods { get; init; } = 4;

    /// <summary>Publications without a period in the title whose files are opened to find the periods in their names.</summary>
    public int MaxUnperiodisedItems { get; init; } = 3;

    /// <summary>Municipalities read at once, all providers together: how many of one provider is decided by <see cref="Web.Providers"/>.
    /// With 16 the first five or six providers in line held every place, and the others, free, waited behind them.</summary>
    public int MaxParallel { get; init; } = 48;

    /// <summary>How long to go on once only slow providers are left (<see cref="SlowTail{T}"/>); null: until the end.</summary>
    public TimeSpan? SlowPatience { get; init; }
}

/// <summary>
/// Finds, for each municipality on a platform with an adapter, the editions of the catalog datasets in its
/// "Amministrazione trasparente". The search for sections is the same for every platform (by the names fixed
/// by Allegato 1); only reading a section's listing is platform-specific.
/// Results are proposals: a person reviews them before they become records.
/// </summary>
public sealed partial class Discoverer
{
    private readonly PoliteFetcher _web;
    private readonly IReadOnlyDictionary<string, ITransparencyAdapter> _adapters;
    private readonly TransparencySections _sections;
    private readonly Catalog _catalog;
    private readonly DiscoveryOptions _options;
    private readonly Func<DateTimeOffset> _clock;
    private readonly TextWriter _log;
    private readonly Lock _logLock = new();

    public Discoverer(
        PoliteFetcher web,
        IEnumerable<ITransparencyAdapter> adapters,
        TransparencySections sections,
        Catalog catalog,
        DiscoveryOptions options,
        Func<DateTimeOffset> clock,
        TextWriter log)
    {
        _web = web;
        _adapters = adapters.ToDictionary(a => a.PlatformId, StringComparer.Ordinal);
        _sections = sections;
        _catalog = catalog;
        _options = options;
        _clock = clock;
        _log = log;
    }

    public bool HasAdapter(string? platform) => platform is not null && _adapters.ContainsKey(platform);

    /// <summary>
    /// True when a discovery left sections unreadable, or did not find their index, or recognised none of them, or left a
    /// dataset the adapter now says it may read better, and the platform's adapter has learnt to read more since.
    /// </summary>
    public bool ReaderImproved(MunicipalityDiscovery previous) =>
        _adapters.TryGetValue(previous.Platform, out var adapter)
        && previous.ReaderVersion < adapter.ReaderVersion
        && (previous.Datasets.Any(d => d.Outcome == EnumText.ToSnake(DiscoveryOutcome.SectionUnreadable))
            || previous.Problem?.Contains(NoneRecognised, StringComparison.Ordinal) == true
            || previous.Problem?.Contains(NotFound, StringComparison.Ordinal) == true
            || previous.Datasets.Any(adapter.ReadsMoreOf));

    /// <summary>
    /// True when a reading that went well did not look for a dataset we look for now: it was added after. The municipality is read
    /// again without waiting for its turn, or a new dataset would take a month to arrive.
    /// </summary>
    public bool MissesDatasets(MunicipalityDiscovery previous) =>
        previous.Problem is null
        && _sections.Targets.Any(t => _catalog.Dataset(t.Dataset) is not null && previous.Datasets.All(d => d.Dataset != t.Dataset));

    /// <summary>
    /// Whether a municipality that is due only because we read better, or look for more, than the last time can be read in part: the
    /// datasets that can change, on the index that worked, while the others stay as they were found.
    /// </summary>
    public bool CanReadInPart(SurveyEntry entry, MunicipalityDiscovery previous) =>
        previous.Problem is null
        && previous.Platform == entry.TransparencyPlatform
        && _adapters.TryGetValue(previous.Platform, out var adapter)
        && Address(entry) is { } transparency
        && Uri.TryCreate(previous.TransparencyUrl, UriKind.Absolute, out var read) && (read == adapter.Root(transparency) || read == adapter.OtherRoot(transparency));

    /// <summary>A dataset nobody looked for the last time, or that this version of the adapter may read better.</summary>
    private static bool CanChange(ITransparencyAdapter adapter, MunicipalityDiscovery previous, DatasetDiscovery? found) =>
        found is null || (previous.ReaderVersion < adapter.ReaderVersion && (found.Outcome == EnumText.ToSnake(DiscoveryOutcome.SectionUnreadable) || adapter.ReadsMoreOf(found)));

    private const string NoneRecognised = "none of the sections was recognised";

    private const string NotFound = "HTTP 404";

    /// <summary>Reads many municipalities at once, few of each provider. Those of a provider that keeps asking to slow down are left for the next run.</summary>
    /// <param name="stop">Checked before each municipality: once true, the rest are left for the next run.</param>
    /// <param name="stopSlow">The same for those of slow providers, which take up to 25 minutes each: earlier, to end near the time budget.</param>
    /// <param name="inPart">The last discovery of a municipality to read only in part (<see cref="CanReadInPart"/>); null for one to read whole.</param>
    /// <param name="left">What is left of the time budget: a municipality whose platform takes longer, by those read so far, waits for the next run.</param>
    /// <param name="read">Told each municipality as soon as it is read, from any thread.</param>
    /// <param name="background">Nobody waits for them: slow providers are read as long as the others.</param>
    public async Task<IReadOnlyList<MunicipalityDiscovery>> RunAsync(IEnumerable<SurveyEntry> entries, CancellationToken cancellationToken, Func<bool>? stop = null, Func<bool>? stopSlow = null,
        Func<SurveyEntry, MunicipalityDiscovery?>? inPart = null, Func<TimeSpan>? left = null, Action<MunicipalityDiscovery>? read = null, bool background = false)
    {
        var pace = new ConcurrentDictionary<string, (int Count, TimeSpan Total)>(StringComparer.Ordinal);
        var results = await LaneQueue.RunAsync(
            entries,
            entry => Address(entry) is { } url ? _web.Providers.LanesAsync(url) : Task.FromResult<IReadOnlyList<Lane>>([]),
            _options.MaxParallel,
            ReadAndTimeAsync,
            skip: entry => (Address(entry) is { } url && _web.Providers.IsLeftAlone(url)) || EndsTooLate(entry),
            stop,
            !background && _options.SlowPatience is { } patience
                ? new SlowTail<SurveyEntry>(entry => Address(entry) is { } url && _web.Providers.IsSlow(url), patience, () => DateTimeOffset.UtcNow, stopSlow)
                : null);
        return results.OrderBy(r => r.IstatCode, StringComparer.Ordinal).ToList();

        async Task<MunicipalityDiscovery> ReadAndTimeAsync(SurveyEntry entry)
        {
            var (previous, watch) = (inPart?.Invoke(entry), Stopwatch.StartNew());
            var result = await DiscoverAndLogAsync(entry, previous, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested(); // halfway: it would look like a site that does not answer
            read?.Invoke(result);
            if (previous is null && result.Problem is null)
            {
                pace.AddOrUpdate(result.Platform, (1, watch.Elapsed), (_, before) => (before.Count + 1, before.Total + watch.Elapsed));
            }

            return result;
        }

        // On 28 December 2026 one site of 28 minutes, started just before the end, kept a whole update waiting. Three readings say how long a platform takes.
        bool EndsTooLate(SurveyEntry entry) =>
            left is not null && pace.TryGetValue(entry.TransparencyPlatform ?? "", out var platform) && platform.Count >= 3 && platform.Total / platform.Count > left() && inPart?.Invoke(entry) is null;
    }

    private static Uri? Address(SurveyEntry entry) => Uri.TryCreate(entry.TransparencyUrl, UriKind.Absolute, out var url) ? url : null;

    private async Task<MunicipalityDiscovery> DiscoverAndLogAsync(SurveyEntry entry, MunicipalityDiscovery? previous, CancellationToken cancellationToken)
    {
        MunicipalityDiscovery result;
        try
        {
            result = await DiscoverAsync(entry, cancellationToken, previous);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // One municipality that fails in a way nobody foresaw is that municipality's failure: the run goes on.
            result = new MunicipalityDiscovery
            {
                IstatCode = entry.IstatCode,
                Name = entry.Name,
                Platform = entry.TransparencyPlatform ?? "?",
                TransparencyUrl = entry.TransparencyUrl,
                DiscoveredAt = _clock(),
                Problem = $"error of the discovery itself: {ex.GetType().Name}: {ex.Message}",
            };
        }

        lock (_logLock)
        {
            var found = result.Datasets.Count(d => d.Outcome == EnumText.ToSnake(DiscoveryOutcome.Found));
            _log.WriteLine($"  {result.IstatCode} {result.Name,-30} {found,2}/{result.Datasets.Count} datasets found {(previous is null ? "" : "(read again in part) ")}{result.Problem}");
        }

        return result;
    }

    /// <param name="previous">The last discovery, to read only what can change in it; null to read everything.</param>
    public async Task<MunicipalityDiscovery> DiscoverAsync(SurveyEntry entry, CancellationToken cancellationToken, MunicipalityDiscovery? previous = null)
    {
        var result = new MunicipalityDiscovery
        {
            IstatCode = entry.IstatCode,
            Name = entry.Name,
            Platform = entry.TransparencyPlatform ?? "?",
            TransparencyUrl = entry.TransparencyUrl,
            DiscoveredAt = _clock(),
        };

        if (entry.TransparencyPlatform is null || !_adapters.TryGetValue(entry.TransparencyPlatform, out var adapter))
        {
            result.Problem = "no adapter for this platform";
            return result;
        }

        if (entry.TransparencyUrl is null || !Uri.TryCreate(entry.TransparencyUrl, UriKind.Absolute, out var transparency))
        {
            result.Problem = "the survey found no transparency address";
            return result;
        }

        result.ReaderVersion = adapter.ReaderVersion;
        if (previous is not null)
        {
            await ReadAsync(result, adapter, new Uri(previous.TransparencyUrl!), previous, cancellationToken);
            if (result.Problem is null)
            {
                result.DiscoveredAt = previous.DiscoveredAt; // its turn to be read whole comes when it would have come
            }

            return result;
        }

        var root = adapter.Root(transparency);
        await ReadAsync(result, adapter, root, null, cancellationToken);
        if ((result.Problem?.Contains(NotFound, StringComparison.Ordinal) == true || result.Problem?.Contains(NoneRecognised, StringComparison.Ordinal) == true)
            && adapter.OtherRoot(transparency) is { } other && other != root)
        {
            var second = new MunicipalityDiscovery { IstatCode = result.IstatCode, Name = result.Name, Platform = result.Platform, DiscoveredAt = result.DiscoveredAt, ReaderVersion = result.ReaderVersion };
            await ReadAsync(second, adapter, other, null, cancellationToken);
            return second.Problem is null ? second : result;
        }

        return result;
    }

    /// <summary>Reads the sections from an index into a discovery, or says why it could not.</summary>
    private async Task ReadAsync(MunicipalityDiscovery result, ITransparencyAdapter adapter, Uri root, MunicipalityDiscovery? previous, CancellationToken cancellationToken)
    {
        var run = new Run(this, adapter);
        result.TransparencyUrl = root.AbsoluteUri;
        var rootPage = await run.PageAsync(root, cancellationToken);
        if (rootPage.Ok)
        {
            rootPage = await adapter.IndexAsync(_web, rootPage, cancellationToken);
        }

        if (!rootPage.Ok)
        {
            result.Problem = $"transparency root: {rootPage.Problem}{(AsksForLogin(rootPage.FinalUrl) ? " (it asks for a login)" : string.Empty)}";
            return;
        }

        run.Index = rootPage;
        var lost = false; // in part: a section that was there the last time is not on the index
        foreach (var target in _sections.Targets)
        {
            var dataset = _catalog.Dataset(target.Dataset);
            if (dataset is null)
            {
                continue;
            }

            var before = previous?.Datasets.Find(d => d.Dataset == target.Dataset);
            if (previous is not null && !CanChange(adapter, previous, before))
            {
                result.Datasets.Add(before!);
                continue;
            }

            var found = await DiscoverDatasetAsync(run, rootPage, target, dataset, cancellationToken);
            if (previous is not null)
            {
                found.ReadAt = _clock();
            }

            result.Datasets.Add(found);
            lost |= found.Outcome == EnumText.ToSnake(DiscoveryOutcome.SectionNotFound) && before is { SectionUrls.Count: > 0 };
        }

        // The provider stopped answering halfway: what was not read would look like something missing.
        if (_web.Providers.IsRefusing(root))
        {
            result.Datasets.Clear();
            result.Problem = "transparency section: HTTP 429 while reading it (the provider keeps asking to slow down); try again later";
            return;
        }

        if (_web.Providers.IsSilent(root))
        {
            result.Datasets.Clear();
            result.Problem = "transparency section: connection lost while reading it (its server stopped answering); try again later";
            return;
        }

        // A portal always has some of these sections: when not one is recognised, the page was most
        // likely served incomplete (a server hiccup, a maintenance page). Reporting it as a problem
        // keeps `iod apply` from turning a bad night into a dozen "missing" records.
        if (lost || (result.Datasets.Count > 0 && result.Datasets.All(d => d.Outcome == EnumText.ToSnake(DiscoveryOutcome.SectionNotFound))))
        {
            result.Problem = $"transparency root: {NoneRecognised} on the page (it may have been served incomplete); try again later";
        }
    }

    /// <summary>True when a request ended on a login page (<c>/Login.aspx?ReturnUrl=…</c>): the section is closed to the public.</summary>
    internal static bool AsksForLogin(Uri? url) =>
        url is not null && (url.AbsolutePath.Contains("login", StringComparison.OrdinalIgnoreCase) || url.Query.Contains("ReturnUrl=", StringComparison.OrdinalIgnoreCase));

    /// <summary>Why no section page could be read: what each attempt said, or, when none said anything, that the page is not a listing the adapter knows.</summary>
    internal static string UnreadableNote(IReadOnlyList<SectionListing> listings)
    {
        var notes = listings.Select(l => l.Note).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.Ordinal).ToList();
        return notes.Count > 0 ? string.Join("; ", notes) : "the section page is not a listing the adapter knows";
    }

    private async Task<DatasetDiscovery> DiscoverDatasetAsync(Run run, WebPage rootPage, SectionTarget target, ExpectedDataset dataset, CancellationToken cancellationToken)
    {
        var discovery = new DatasetDiscovery { Dataset = target.Dataset, Outcome = EnumText.ToSnake(DiscoveryOutcome.SectionNotFound) };
        var (urls, inParent) = await run.LocateAsync(rootPage, target, cancellationToken);
        if (urls.Count == 0)
        {
            return discovery;
        }

        discovery.SectionUrls = urls.Select(u => u.AbsoluteUri).ToList();
        var listings = new List<SectionListing>();
        foreach (var url in urls)
        {
            var listing = await run.ListingAsync(url, cancellationToken);
            if (listing is not null)
            {
                listings.Add(listing);
            }
        }

        // The budget portal Siscom hosts is linked from the sites of several vendors: read here unless the adapter did.
        if (target.Dataset is "A01" or "A02" && !listings.Any(l => l.Items.Any(i => i.Documents.Any(d => SiscomBilanci.IsFile(d.Url)))))
        {
            foreach (var url in urls)
            {
                var page = await run.PageAsync(url, cancellationToken);
                if (page.Ok && SiscomBilanci.Link(page.Html!, page.FinalUrl!) is { } budget && await run.ListingAsync(budget, cancellationToken) is { } listing)
                {
                    listings.Add(listing);
                    break;
                }
            }
        }

        // Two addresses of the same section lead to the same listing: read its publications once.
        listings = listings.DistinctBy(l => l.Url.AbsoluteUri).ToList();
        if (listings.Count == 0 || listings.All(l => !l.Recognised))
        {
            discovery.Outcome = EnumText.ToSnake(DiscoveryOutcome.SectionUnreadable);
            discovery.Note = UnreadableNote(listings);
            return discovery;
        }

        discovery.Note = string.Join("; ", listings.Select(l => l.Note).Where(n => n is not null).Distinct());
        if (discovery.Note.Length == 0)
        {
            discovery.Note = null;
        }

        if (listings.All(l => l.Items.Count == 0))
        {
            discovery.Outcome = EnumText.ToSnake(DiscoveryOutcome.SectionEmpty);
            return discovery;
        }

        // Which publications are this dataset, and of which period.
        var kind = dataset.Frequency.ExpectedPeriodKind() ?? PeriodKind.Current;
        var byPeriod = new SortedDictionary<Period, List<(SectionListing Listing, Publication Item)>>(Comparer<Period>.Create((a, b) => b.CompareTo(a)));
        var wholeYears = new HashSet<Period>();
        void Add(Period period, bool coarser, SectionListing listing, Publication item)
        {
            if (coarser)
            {
                wholeYears.Add(period);
            }

            if (!byPeriod.TryGetValue(period, out var list))
            {
                byPeriod[period] = list = [];
            }

            list.Add((listing, item));
        }

        // The same file is often in two sections of a dataset (the PIAO under corruption prevention and under performance):
        // it counts once. Within a section repeated addresses stay: many grants may share the page that lists them.
        var elsewhere = new HashSet<string>(StringComparer.Ordinal);
        var unperiodised = new List<(SectionListing Listing, Publication Item)>();
        var old = 0;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        foreach (var listing in listings)
        {
            var accepted = listing.Items.Where(i => target.Accepts(i.Text) && (!inParent || target.InParent!.IsMatch(i.Text)) && !(Keys(i) is { Count: > 0 } keys && keys.All(elsewhere.Contains))).ToList();
            elsewhere.UnionWith(accepted.SelectMany(Keys));
            foreach (var item in target.RecentMonths is null ? accepted : accepted.OrderByDescending(i => i.PublishedOn ?? DateOnly.MinValue).ToList())
            {
                switch (target.IsRecent(item, today))
                {
                    case false:
                        old++;
                        continue;
                    case null:
                        discovery.WithoutPeriodWithheld++; // no date at all: not opened, in doubt it stays out
                        continue;
                }

                var period = TitleParser.Period(item.Text, kind, out var coarser);
                if (period is null)
                {
                    unperiodised.Add((listing, item));
                    continue;
                }

                Add(period.Value, coarser, listing, item);
            }
        }

        // A publication whose title gives no period ("Dati sui pagamenti", updated over the years) often names the
        // period in its files ("pagamenti I trimestre 2026.pdf"): load the files of a few and sort them by period.
        var datasetBudget = kind == PeriodKind.Current ? Math.Min(_options.MaxDocumentRequestsWithoutPeriods, _options.MaxDocumentRequestsPerDataset) : _options.MaxDocumentRequestsPerDataset;
        var opened = 0;
        foreach (var (listing, item) in unperiodised)
        {
            if (target.PersonalData)
            {
                discovery.WithoutPeriodWithheld++; // their files name people: not opened
                continue;
            }

            if (item.Documents.Count == 0 && item.DocumentsKey is not null && opened < _options.MaxUnperiodisedItems && datasetBudget > 0
                && run.TakeDocumentBudget(1) == 1)
            {
                datasetBudget--;
                opened++;
                await run.Adapter.LoadDocumentsAsync(_web, listing, [item], cancellationToken);
            }

            Keep(target, item);
            var dated = item.Documents
                .Select(d => (Document: d, Period: TitleParser.Period($"{d.Name} {Uri.UnescapeDataString(d.Url)}", kind, out var coarser), Coarser: coarser))
                .Where(x => x.Period is not null)
                .ToList();
            if (dated.Count == 0)
            {
                discovery.WithoutPeriod.Add(item.Title);
                continue;
            }

            foreach (var group in dated.GroupBy(x => (x.Period!.Value, x.Coarser)))
            {
                var part = new Publication { Title = item.Title, Content = item.Content, PublishedOn = item.PublishedOn, ModifiedOn = item.ModifiedOn };
                part.Documents.AddRange(group.Select(x => x.Document));
                Add(group.Key.Value, group.Key.Coarser, listing, part);
            }
        }

        if (byPeriod.Count == 0)
        {
            var withoutPeriod = discovery.WithoutPeriod.Count + discovery.WithoutPeriodWithheld;
            discovery.Outcome = EnumText.ToSnake(withoutPeriod > 0 ? DiscoveryOutcome.Found : old > 0 ? DiscoveryOutcome.NothingRecent : DiscoveryOutcome.NoMatchingItems);
            return discovery;
        }

        // Only the latest editions: they are what the score looks at, and each costs requests.
        foreach (var (period, items) in byPeriod.Take(_options.MaxPeriods))
        {
            var notLoaded = 0;
            foreach (var group in items.GroupBy(i => i.Listing))
            {
                // What names people and has no period is only counted: the formats alone are not worth the requests.
                var needing = target.PersonalData && kind == PeriodKind.Current ? []
                    : group.Select(g => g.Item).Where(i => i.DocumentsKey is not null && i.Documents.Count == 0).ToList();
                var allowed = run.TakeDocumentBudget(Math.Min(needing.Count, datasetBudget));
                datasetBudget -= allowed;
                if (allowed > 0)
                {
                    await run.Adapter.LoadDocumentsAsync(_web, group.Key, needing.Take(allowed).ToList(), cancellationToken);
                }

                // One request may bring the files of other rows too (a page of the list).
                notLoaded += needing.Skip(allowed).Count(i => i.Documents.Count == 0);
            }

            items.ForEach(i => Keep(target, i.Item));
            var edition = new DiscoveredEdition
            {
                Period = period.ToString(),
                WholeYear = wholeYears.Contains(period),
                ItemCount = items.Count,
                FilesNotLoaded = notLoaded,
                Withheld = target.PersonalData,
            };

            if (target.PersonalData)
            {
                // Titles and files of these publications name people: keep only how many and in which formats.
                discovery.WithheldFormats.AddRange(items.SelectMany(i => i.Item.Documents).Select(d => d.Format ?? "?"));
            }
            else
            {
                edition.Items = items.Select(i => new DiscoveredItem
                {
                    Title = i.Item.Title,
                    PublishedOn = i.Item.PublishedOn,
                    Documents = i.Item.Documents.DistinctBy(d => d.Url).ToList(),
                }).ToList();
            }

            discovery.Editions.Add(edition);
        }

        discovery.WithheldFormats = discovery.WithheldFormats.Distinct().Order(StringComparer.Ordinal).ToList();
        discovery.Outcome = EnumText.ToSnake(DiscoveryOutcome.Found);
        return discovery;
    }

    /// <summary>Leaves out the files of a publication that are about people, or that the dataset does not take.</summary>
    private static void Keep(SectionTarget target, Publication item)
    {
        var files = item.Documents.Count;
        item.Documents.RemoveAll(d => !target.AcceptsFile(item.Title, d, files));
    }

    /// <summary>What tells that two sections list the same publication: its files or, before they are loaded, title and date, or the end
    /// of its page's address (MyCity gives a publication an address below each section that lists it).</summary>
    private static List<string> Keys(Publication item) =>
        item.Documents.Count > 0 ? item.Documents.Select(d => d.Url).ToList()
        : item.PublishedOn is { } date ? [$"{item.Title}|{date}"]
        : item.DocumentsKey is { } page && Uri.TryCreate(page, UriKind.Absolute, out var url) && url.Scheme is "http" or "https" ? [string.Join('/', url.PathAndQuery.Split('/').TakeLast(2))]
        : [];

    /// <summary>The state of one municipality's discovery: pages already fetched, budget left.</summary>
    private sealed class Run(Discoverer owner, ITransparencyAdapter adapter)
    {
        private readonly Dictionary<string, Task<WebPage>> _pages = new(StringComparer.Ordinal);
        private readonly Dictionary<string, SectionListing?> _listings = new(StringComparer.Ordinal);
        private int _documentBudget = owner._options.MaxDocumentRequests;

        public ITransparencyAdapter Adapter => adapter;

        /// <summary>The page the municipality's sections are listed on, set before any section is read.</summary>
        public WebPage? Index { get; set; }

        public int TakeDocumentBudget(int wanted)
        {
            var granted = Math.Min(wanted, _documentBudget);
            _documentBudget -= granted;
            return granted;
        }

        public Task<WebPage> PageAsync(Uri url, CancellationToken cancellationToken)
        {
            var key = url.AbsoluteUri;
            if (!_pages.TryGetValue(key, out var page))
            {
                _pages[key] = page = owner._web.GetBestAsync(url, tryRoot: false, cancellationToken);
            }

            return page;
        }

        public async Task<SectionListing?> ListingAsync(Uri url, CancellationToken cancellationToken)
        {
            if (_listings.TryGetValue(url.AbsoluteUri, out var cached))
            {
                return cached;
            }

            var page = await PageAsync(url, cancellationToken);
            var listing = page.Ok && SiscomBilanci.IsPortal(page.Html!)
                ? await SiscomBilanci.ReadAsync(owner._web, page.FinalUrl!, page.Html!, cancellationToken)
                : page.Ok
                ? await adapter.ReadSectionAsync(owner._web, Index!, page.FinalUrl!, page.Html!, cancellationToken)
                : new SectionListing { Url = url, Recognised = false, Note = $"the section page could not be downloaded: {page.Problem}{(AsksForLogin(page.FinalUrl) ? " (it asks for a login)" : string.Empty)}" };
            _listings[url.AbsoluteUri] = listing;
            return listing;
        }

        /// <summary>
        /// The pages of a target's sections: links named like the subsection on the root page; failing that,
        /// on the page of the parent section (portals that show subsections only one level down). Failing that too, the page of
        /// the parent section, where the portal lists everything in it.
        /// </summary>
        public async Task<(IReadOnlyList<Uri> Urls, bool InParent)> LocateAsync(WebPage rootPage, SectionTarget target, CancellationToken cancellationToken)
        {
            var found = new List<Uri>();
            var parents = new List<WebPage>();
            var rootLinks = Links(rootPage);
            foreach (var path in target.Sections)
            {
                var names = new List<string> { path.Leaf };
                names.AddRange(target.Aliases);
                var here = Find(rootLinks, names);
                if (here.Count == 0 && path.Subsection is not null)
                {
                    foreach (var parent in Find(rootLinks, [path.Section]).Take(2))
                    {
                        var parentPage = await PageAsync(parent, cancellationToken);
                        if (parentPage.Ok)
                        {
                            here.AddRange(Find(Links(parentPage), names));
                            parents.Add(parentPage);
                        }
                    }
                }

                found.AddRange(here);
            }

            if (found.Count == 0 && target.OrElse.Count > 0)
            {
                found = [.. Find(rootLinks, target.OrElse), .. parents.SelectMany(p => Find(Links(p), target.OrElse))];
            }

            if (found.Count == 0 && target.InParent is not null && parents.FirstOrDefault(p => adapter.ListsWithoutSubsections(p.Html!, p.FinalUrl!)) is { } whole)
            {
                return ([Clean(whole.FinalUrl!)], true);
            }

            // A link back to the index is not a section (portals repeat the index under every menu entry).
            var rootUrl = Clean(rootPage.FinalUrl!).AbsoluteUri;
            return (found.DistinctBy(u => u.AbsoluteUri).Where(u => u.AbsoluteUri != rootUrl).Take(4).ToList(), false);
        }

        private List<(string Text, Uri Url)> Links(WebPage page) =>
            (adapter.SectionLinks(page.Html!, page.FinalUrl!) ?? HtmlLinks.Anchors(page.Html!, page.FinalUrl!).Select(l => (l.Text, l.Url)))
                .Where(l => HtmlLinks.SameSite(l.Url.Host, page.FinalUrl!.Host) || adapter.ReadsOffSite(l.Url) || SiscomBilanci.Is(l.Url))
                .Select(l => (SectionNames.Normalize(l.Text), Clean(l.Url)))
                .ToList();

        private static List<Uri> Find(List<(string Text, Uri Url)> links, IReadOnlyList<string> names) =>
            links.Where(l => names.Any(n => SectionNames.Matches(l.Text, n))).Select(l => l.Url).DistinctBy(u => u.AbsoluteUri).ToList();

        /// <summary>Drops session ids (";jsessionid=…") and fragments, which would make every run's address different.</summary>
        private static Uri Clean(Uri url)
        {
            var text = JsessionRegex().Replace(url.GetLeftPart(UriPartial.Query), string.Empty);
            return new Uri(text);
        }
    }

    [GeneratedRegex(@";jsessionid=[^?#/]*", RegexOptions.IgnoreCase)]
    private static partial Regex JsessionRegex();
}
