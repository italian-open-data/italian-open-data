using System.Globalization;
using System.Net;
using ItalianOpenData;
using ItalianOpenData.Checks;
using ItalianOpenData.Database;
using ItalianOpenData.Loading;
using ItalianOpenData.Scoring;
using ItalianOpenData.Site;
using ItalianOpenData.Discovery;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Survey;
using ItalianOpenData.Util;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

const string Usage = """
    Italian Open Data — index and score the open data of Italian municipalities.

    Usage: iod <command> [options]

    Commands:
      validate               Check the catalog, municipalities and dataset records
      scaffold <istat-code>  Create a 'to_verify' record for every catalog entry a municipality lacks
      check                  Check every link; append to observations/ and update state/latest/
      score                  Compute scores/latest/ (one file per province) and scores/history/ (one per day)
      site                   Build the statistics site into site/
      run                    validate, check, score and site, in this order
      database               Build the SQLite database of the index from the files of the repository, into
                             database/ (never committed: docs/STORAGE.md)
      expired                Of the release tags given on the standard input, one per line, print the versions
                             of the database that are no longer to be kept
      survey                 Recognise the software platforms of municipalities (list from IndicePA);
                             writes survey/latest.json and survey/README.md; with no option, every
                             province already in the index
      apply                  Turn discoveries/latest/ into records (new municipalities included), marked
                             'verified_by: iod-discover' until a person reviews them; every surveyed
                             municipality without a folder gets one, with 'to_verify' records
      discover               Read the transparency sections of surveyed municipalities whose platform has
                             an adapter; writes proposals to discoveries/latest/ and discoveries/README.md

    Options:
      --root <dir>       Repository root (default: found from the current folder)
      --today <date>     Reference date YYYY-MM-DD for timeliness (default: today, UTC)
      --only <istat>     check: only this municipality
      --delay <seconds>  check: pause between two requests to the same host (default 2)
      --timeout <secs>   check: per-request timeout (default 30)
      --max-mb <n>       check: largest file to download, in MB (default 100)
      --max-age <days>   survey, discover, check: rotation. Only what is due is read: never read, read over
                         <days> ago (±15%, fixed per item), or failed and due for a retry (after 1 h, 2 h,
                         4 h… for temporary failures, 6 h… for refusals, 1 day… for broken links)
      --budget <minutes> survey, discover, check: start nothing new after this many minutes; what is left
                         comes first in the next run
      --province <code>  survey, discover, apply: the municipalities of this province (3-digit ISTAT code, e.g. 071)
      --istat <code>     survey, discover, apply: a single municipality (6-digit ISTAT code)
                         (discover and apply with neither: every surveyed municipality)
      --database <file>  site: build it from this database instead of the files of the repository
      --out <dir>        database: the folder to write (default: database/ in the repository)
      --commit <id>      database: the commit the files come from, to write in the database
      --previous <file>  database: the last version published; fail if a municipality is missing, or if
                         records, documents or links are over 5% fewer
      --allow-drops yes  database: with --previous, only say what went missing
    """;

if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
{
    Console.WriteLine(Usage);
    return args.Length == 0 ? 2 : 0;
}

var command = args[0];
var positional = new List<string>();
var options = new Dictionary<string, string>(StringComparer.Ordinal);
for (var i = 1; i < args.Length; i++)
{
    if (args[i].StartsWith("--", StringComparison.Ordinal))
    {
        if (i + 1 >= args.Length)
        {
            return UsageError($"option {args[i]} needs a value");
        }

        options[args[i][2..]] = args[++i];
    }
    else
    {
        positional.Add(args[i]);
    }
}

string[] known = ["root", "today", "only", "delay", "timeout", "max-mb", "province", "istat", "max-age", "budget", "out", "commit", "previous", "allow-drops", "database"];
foreach (var key in options.Keys.Where(k => !known.Contains(k)))
{
    return UsageError($"unknown option --{key}");
}

var root = options.TryGetValue("root", out var rootOption) ? Path.GetFullPath(rootOption) : RepoPaths.FindRoot(Environment.CurrentDirectory);
if (root is null || !File.Exists(Path.Combine(root, RepoPaths.CatalogFile)))
{
    Console.Error.WriteLine($"error: cannot find {RepoPaths.CatalogFile}; run inside the repository or pass --root");
    return 2;
}

// Whole seconds: keeps timestamps in the committed files short and the diffs readable.
var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
var today = DateOnly.FromDateTime(now.UtcDateTime);
if (options.TryGetValue("today", out var todayOption))
{
    if (!DateOnly.TryParseExact(todayOption, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out today))
    {
        return UsageError("--today must be a date in the form YYYY-MM-DD");
    }
}

try
{
    switch (command)
    {
        case "validate":
            return Validate(out _) ? 0 : 1;

        case "scaffold":
            return RunScaffold();

        case "check":
            {
                if (!Validate(out var repository))
                {
                    return 1;
                }

                return await Check(repository!) ? 0 : 3;
            }

        case "score":
            {
                if (!Validate(out var repository))
                {
                    return 1;
                }

                Score(repository!);
                return 0;
            }

        case "site":
            return Site() ? 0 : 3;

        case "run":
            {
                if (!Validate(out var repository))
                {
                    return 1;
                }

                var checkedOk = await Check(repository!);
                Score(repository!);
                var ok = Site();
                return checkedOk && ok ? 0 : 3;
            }

        case "database":
            return RunDatabase();

        case "expired":
            {
                var tags = Console.In.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                foreach (var tag in Retention.Expired(tags, now))
                {
                    Console.WriteLine(tag);
                }

                return 0;
            }

        case "survey":
            return await RunSurvey();

        case "discover":
            return await RunDiscover();

        case "apply":
            return await RunApply();

        default:
            return UsageError($"unknown command '{command}'");
    }
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or HttpRequestException or InvalidDataException or Microsoft.Data.Sqlite.SqliteException)
{
    Console.Error.WriteLine($"error: {ex.Message}");
    return 3;
}

bool Validate(out Repository? repository)
{
    var diagnostics = new Diagnostics();
    repository = RepositoryLoader.Load(root, diagnostics);

    // The platforms catalog is only used by `survey`, but a broken signature should fail CI like any other file.
    var platforms = File.Exists(Path.Combine(root, PlatformCatalog.FileName)) ? PlatformCatalog.Load(root, diagnostics) : null;
    if (repository is not null && File.Exists(Path.Combine(root, TransparencySections.FileName)))
    {
        TransparencySections.Load(root, repository.Catalog, diagnostics);
    }
    var annotate = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
    foreach (var d in diagnostics.Items)
    {
        Console.Error.WriteLine(annotate ? d.ToGitHubAnnotation() : d.ToString());
    }

    if (repository is not null)
    {
        var records = repository.Municipalities.Sum(m => m.Datasets.Count);
        Console.WriteLine($"validate: catalog v{repository.Catalog.Version} ({repository.Catalog.Datasets.Count} datasets), {repository.Municipalities.Count} municipalities, {records} records{(platforms is null ? "" : $", {platforms.Platforms.Count} platforms")}; {diagnostics.ErrorCount} errors, {diagnostics.WarningCount} warnings");
    }

    return repository is not null && !diagnostics.HasErrors;
}

int RunScaffold()
{
    if (positional.Count != 1)
    {
        return UsageError("scaffold needs exactly one ISTAT code");
    }

    if (!Validate(out var repository))
    {
        return 1;
    }

    var municipality = repository!.Municipalities.FirstOrDefault(m => m.Info.IstatCode == positional[0]);
    if (municipality is null)
    {
        Console.Error.WriteLine($"error: no municipality with ISTAT code {positional[0]} (create its municipality.yaml first)");
        return 2;
    }

    var created = Scaffold.Run(repository, municipality);
    foreach (var file in created)
    {
        Console.WriteLine($"  created {file}");
    }

    Console.WriteLine($"scaffold: {created.Count} records created for {municipality.Info.Name}");
    return 0;
}

async Task<bool> Check(Repository repository)
{
    var checkOptions = new CheckOptions
    {
        DelayPerHost = TimeSpan.FromSeconds(Number("delay", 2)),
        Timeout = TimeSpan.FromSeconds(Number("timeout", 30)),
        MaxBytes = (long)(Number("max-mb", 100) * 1024 * 1024),
        OnlyIstatCode = options.GetValueOrDefault("only"),
        MaxAge = options.ContainsKey("only") ? null : MaxAge(),
        Deadline = Deadline(),
        UserAgent = $"{CheckOptions.ProductToken}/0.1 (+{RepositoryUrl() ?? "local run"})",
    };

    using var handler = new SocketsHttpHandler
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 5,
        AutomaticDecompression = DecompressionMethods.All,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
    };

    var statePath = Path.Combine(root, RepoPaths.StateFile);
    var previous = StateFile.Load(statePath);
    var targets = Checker.CollectTargets(repository, checkOptions.OnlyIstatCode);
    Console.WriteLine($"check: {targets.Select(t => t.Url).Distinct(StringComparer.Ordinal).Count()} links from {targets.Count} references"
        + (checkOptions.MaxAge is { } age ? $"; rotation: only the links due (checked over {age.TotalDays:0} days ago, or failed and due for a retry)" : "")
        + (checkOptions.Deadline is { } end ? $"; budget until {end:HH:mm} UTC" : ""));

    var checker = new Checker(handler, checkOptions, () => DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()), Console.Out, WebProviders());
    var result = await checker.RunAsync(repository, previous, CancellationToken.None);
    result.State.Save(statePath);
    var log = result.Targets.Count == 0 ? null : ObservationLog.Append(root, result, previous, repository.Catalog.Version);

    var summary = string.Join(", ", result.OutcomeCounts.OrderBy(c => c.Key).Select(c => $"{c.Value} {EnumText.ToSnake(c.Key)}"));
    Console.WriteLine($"check: {result.UrlsChecked} links checked ({(summary.Length == 0 ? "none" : summary)}); {result.UrlsChanged} changed since last run");
    ReportLeft("check", "links", result.UrlsDue - result.UrlsChecked, result.UrlsRefused);
    if (log is not null)
    {
        Console.WriteLine($"check: observations appended to {RepoPaths.Relative(root, log)}");
    }

    return true;
}

async Task<int> RunSurvey()
{
    var province = options.GetValueOrDefault("province");
    var istat = options.GetValueOrDefault("istat");
    if (province is not null && istat is not null)
    {
        return UsageError("survey takes either --province or --istat, not both");
    }

    if ((province is not null && (province.Length != 3 || !province.All(char.IsAsciiDigit)))
        || (istat is not null && (istat.Length != 6 || !istat.All(char.IsAsciiDigit))))
    {
        return UsageError("--province takes a 3-digit ISTAT code (e.g. 071), --istat a 6-digit one (e.g. 071020)");
    }

    var diagnostics = new Diagnostics();
    var platforms = PlatformCatalog.Load(root, diagnostics);
    foreach (var d in diagnostics.Items)
    {
        Console.Error.WriteLine(d.ToString());
    }

    if (platforms is null)
    {
        return 1;
    }

    using var handler = new SocketsHttpHandler
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 8,
        AutomaticDecompression = DecompressionMethods.All,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
    };
    using var client = new HttpClient(handler) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
    var userAgent = $"{CheckOptions.ProductToken}/0.1 (+{RepositoryUrl() ?? "local run"})";
    client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", userAgent);

    // With no option: every province already in the index, so that the automatic run reads them all again.
    var provinces = province is not null
        ? [province]
        : (RepositoryLoader.Load(root, new Diagnostics())?.Municipalities ?? []).Select(m => m.Info.IstatCode[..3]).Distinct().ToList();
    if (istat is null && provinces.Count == 0)
    {
        return UsageError("survey needs --province <3-digit code> or --istat <6-digit code> while the index has no municipality");
    }

    var all = await IndicePa.FetchMunicipalitiesAsync(client, CancellationToken.None);
    var candidates = all.Where(m => istat is not null ? m.IstatCode == istat : provinces.Any(p => m.IstatCode.StartsWith(p, StringComparison.Ordinal))).ToList();
    var previousSurvey = SurveyWriter.Load(root).Municipalities.ToDictionary(e => e.IstatCode, StringComparer.Ordinal);
    var discovered = DiscoveryWriter.Load(root).Municipalities;
    var misread = discovered.Where(m => m.NothingRecognised).Select(m => (m.IstatCode, m.Platform)).ToHashSet();
    var ownIndex = discovered.Where(m => m.Platform == SectionIndexAdapter.Platform ? m.Datasets.Any(d => d.Outcome == EnumText.ToSnake(DiscoveryOutcome.Found)) : m.NothingRecognised).Select(m => m.IstatCode).ToHashSet(StringComparer.Ordinal);
    var selected = MaxAge() is { } maxAge && istat is null
        ? Rotation.Select(
            candidates,
            m => previousSurvey.GetValueOrDefault(m.IstatCode) is { } previous && !OnVendorSite(previous) ? previous.Attempt(platforms.Version, misread.Contains((m.IstatCode, previous.TransparencyPlatform ?? string.Empty)) || NotOnItsPortal(previous)) : null,
            m => m.IstatCode,
            maxAge,
            now)
        : candidates;
    Console.WriteLine($"survey: {selected.Count} municipalities selected out of {all.Count} in IndicePA{Rotated(selected.Count, candidates.Count)}");
    if (selected.Count == 0)
    {
        if (candidates.Count > 0)
        {
            Console.WriteLine("survey: nothing is due");
            return 0;
        }

        return 2;
    }

    // A page of the municipality once taken for the platform it only links, as the archive of the years before.
    bool NotOnItsPortal(SurveyEntry entry) =>
        platforms.Platforms.FirstOrDefault(p => p.Kind == PlatformKind.Transparency && p.Id == entry.TransparencyPlatform) is { Adapter: AdapterStatus.None, MatchHost.Count: > 0 } platform
        && Uri.TryCreate(entry.TransparencyUrl, UriKind.Absolute, out var url) && !platform.MatchesHost(url);

    // Taken for a municipality's section before the catalogue knew the vendor's site: to be done again at once.
    bool OnVendorSite(SurveyEntry entry) => Uri.TryCreate(entry.TransparencyUrl, UriKind.Absolute, out var url) && platforms.IsVendorSite(url);

    var records = RepositoryLoader.Load(root, new Diagnostics())?.Municipalities ?? [];
    var surveyOptions = new SurveyOptions
    {
        DelayPerHost = TimeSpan.FromSeconds(Number("delay", 2)),
        Timeout = TimeSpan.FromSeconds(Number("timeout", 25)),
        UserAgent = userAgent,
        KnownTransparency = KnownTransparency(records.Select(m => (m.Info.IstatCode, m.Info.TransparencySection))),
        Provinces = records.Where(m => m.Info.Province.Code is not null).ToDictionary(m => m.Info.IstatCode, m => m.Info.Province.Code!, StringComparer.Ordinal),
        OwnIndex = ownIndex,
    };
    var web = WebProviders();
    var surveyor = new Surveyor(client, platforms, surveyOptions, () => DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()), Console.Out, web);
    var entries = await surveyor.RunAsync(selected, CancellationToken.None, Rotation.Stop(Deadline(), () => DateTimeOffset.UtcNow));
    var done = entries.Select(e => e.IstatCode).ToHashSet(StringComparer.Ordinal);
    ReportLeft("survey", "municipalities", selected.Count - entries.Count, selected.Count(m => !done.Contains(m.IstatCode) && HtmlLinks.NormalizeWebsite(m.Website) is { } url && web.IsRefusing(url)));

    var merged = SurveyWriter.Merge(SurveyWriter.Load(root), entries, platforms, now);
    SurveyWriter.Save(root, merged);
    SurveyWriter.WriteReport(root, merged, platforms);
    var counts = entries.GroupBy(e => e.Result).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {g.Key.Replace('_', ' ')}");
    Console.WriteLine($"survey: {string.Join(", ", counts)}");
    Console.WriteLine($"survey: written {SurveyWriter.LatestFile} and {SurveyWriter.ReportFile}");
    return 0;
}

// The transparency addresses written in the municipalities' records. The home page of a portal written for several of them
// ("https://servizionline.asmecal.it/") is none's own: their pages are below it, and the survey looks for them again.
Dictionary<string, Uri> KnownTransparency(IEnumerable<(string IstatCode, string? Section)> records)
{
    var known = new Dictionary<string, Uri>(StringComparer.Ordinal);
    foreach (var (istatCode, section) in records)
    {
        if (Uri.TryCreate(section, UriKind.Absolute, out var url) && url.Scheme is "http" or "https")
        {
            known[istatCode] = url;
        }
    }

    foreach (var shared in known.Where(k => k.Value.PathAndQuery == "/").GroupBy(k => k.Value).Where(g => g.Count() > 1).SelectMany(g => g).ToList())
    {
        known.Remove(shared.Key);
    }

    return known;
}

async Task<int> RunDiscover()
{
    var province = options.GetValueOrDefault("province");
    var istat = options.GetValueOrDefault("istat");
    if ((province is not null && (province.Length != 3 || !province.All(char.IsAsciiDigit)))
        || (istat is not null && (istat.Length != 6 || !istat.All(char.IsAsciiDigit))))
    {
        return UsageError("--province takes a 3-digit ISTAT code (e.g. 071), --istat a 6-digit one (e.g. 071020)");
    }

    if (!Validate(out var repository))
    {
        return 1;
    }

    var diagnostics = new Diagnostics();
    var sections = TransparencySections.Load(root, repository!.Catalog, diagnostics);
    foreach (var d in diagnostics.Items)
    {
        Console.Error.WriteLine(d.ToString());
    }

    if (sections is null)
    {
        return 1;
    }

    var survey = SurveyWriter.Load(root);
    if (survey.Municipalities.Count == 0)
    {
        Console.Error.WriteLine($"error: {SurveyWriter.LatestFile} is empty: run 'iod survey' first");
        return 3;
    }

    using var handler = new SocketsHttpHandler
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 8,
        AutomaticDecompression = DecompressionMethods.All,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
    };
    using var client = new HttpClient(handler) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
    var userAgent = $"{CheckOptions.ProductToken}/0.1 (+{RepositoryUrl() ?? "local run"})";
    var web = new PoliteFetcher(client, new FetcherOptions
    {
        UserAgent = userAgent,
        DelayPerHost = TimeSpan.FromSeconds(Number("delay", 2)),
        Timeout = TimeSpan.FromSeconds(Number("timeout", 25)),
    }, WebProviders());
    var discoverer = new Discoverer(
        web,
        [new ParsecAdapter(), new HypersicAdapter(), new JCityGovAdapter(), new TraspareAdapter(), new SiscomAdapter(), new WordPressPagesAdapter(), new WordPressPagesAdapter("wordpress-wpgov-trasparenza"), new AsmenetAdapter(), new OpenCityAdapter(), new MyPortalAdapter(), new ActaGovAdapter(), new PloneAdapter(), new ComWebAdapter(), new HalleyAdapter(), new OpenWebAdapter(), new IswebAdapter(),
            new ContrasparenzaAdapter(), new DgEgovAdapter(), new SipalAdapter(), new Pa33Adapter(), new OnlinePaAdapter(), new GvccAdapter(),
            new SectionPagesAdapter(SectionPagesAdapter.MyCity), new SectionPagesAdapter(SectionPagesAdapter.ComuneFacile), new SectionPagesAdapter(SectionPagesAdapter.Cic), new SectionPagesAdapter(SectionPagesAdapter.Csc), new SectionPagesAdapter(SectionPagesAdapter.TrasparenzaPa), new SectionPagesAdapter(SectionPagesAdapter.Mem),
            new SectionIndexAdapter()],
        sections,
        repository.Catalog,
        new DiscoveryOptions(),
        () => DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
        Console.Out);

    var candidates = survey.Municipalities
        .Where(e => istat is not null ? e.IstatCode == istat : province is null || e.IstatCode.StartsWith(province, StringComparison.Ordinal))
        .Where(e => discoverer.HasAdapter(e.TransparencyPlatform) && e.TransparencyUrl is not null && e.Result != EnumText.ToSnake(SurveyClass.RobotsBlocked))
        .ToList();
    var previousDiscoveries = DiscoveryWriter.Load(root).Municipalities.ToDictionary(m => m.IstatCode, StringComparer.Ordinal);
    var selected = MaxAge() is { } maxAge && istat is null
        ? Rotation.Select(
            candidates,
            e => previousDiscoveries.GetValueOrDefault(e.IstatCode) is { } previous && previous.Platform == e.TransparencyPlatform && !discoverer.ReaderImproved(previous) ? previous.Attempt() : null,
            e => e.IstatCode,
            maxAge,
            now)
        : candidates;
    Console.WriteLine($"discover: {selected.Count} municipalities on a platform with an adapter{Rotated(selected.Count, candidates.Count)}");
    if (selected.Count == 0)
    {
        if (candidates.Count > 0)
        {
            Console.WriteLine("discover: nothing is due");
            return 0;
        }

        return 2;
    }

    var results = await discoverer.RunAsync(selected, CancellationToken.None, Rotation.Stop(Deadline(), () => DateTimeOffset.UtcNow));
    var done = results.Select(r => r.IstatCode).ToHashSet(StringComparer.Ordinal);
    ReportLeft("discover", "municipalities", selected.Count - results.Count, selected.Count(e => !done.Contains(e.IstatCode) && web.Providers.IsRefusing(new Uri(e.TransparencyUrl!))));
    var merged = DiscoveryWriter.Merge(DiscoveryWriter.Load(root), results, sections.Version, now);
    DiscoveryWriter.Save(root, merged);
    DiscoveryWriter.WriteReport(root, merged, repository.Catalog);
    Console.WriteLine($"discover: written {JsonShards.FolderOf(DiscoveryWriter.LatestFile)}/ and {DiscoveryWriter.ReportFile}");
    return 0;
}

async Task<int> RunApply()
{
    var province = options.GetValueOrDefault("province");
    var istat = options.GetValueOrDefault("istat");
    if (!Validate(out var repository))
    {
        return 1;
    }

    var diagnostics = new Diagnostics();
    var sections = TransparencySections.Load(root, repository!.Catalog, diagnostics);
    if (sections is null)
    {
        return 1;
    }

    var discoveries = DiscoveryWriter.Load(root);
    discoveries.Municipalities = discoveries.Municipalities
        .Where(m => istat is not null ? m.IstatCode == istat : province is null || m.IstatCode.StartsWith(province, StringComparison.Ordinal))
        .ToList();
    var surveyed = SurveyWriter.Load(root).Municipalities
        .Where(e => istat is not null ? e.IstatCode == istat : province is null || e.IstatCode.StartsWith(province, StringComparison.Ordinal))
        .ToList();
    if (discoveries.Municipalities.Count == 0 && surveyed.Count == 0)
    {
        Console.Error.WriteLine($"error: nothing to apply in {JsonShards.FolderOf(DiscoveryWriter.LatestFile)}/: run 'iod discover' first");
        return 3;
    }

    // Only platforms whose adapter the catalog marks 'available' become records; others stay proposals to look at.
    var platforms = PlatformCatalog.Load(root, diagnostics);
    var held = discoveries.Municipalities
        .Where(m => platforms?.Platforms.FirstOrDefault(p => p.Kind == PlatformKind.Transparency && p.Id == m.Platform)?.Adapter != AdapterStatus.Available)
        .ToList();
    foreach (var m in held)
    {
        Console.WriteLine($"apply: held {m.IstatCode} {m.Name}: the adapter for '{m.Platform}' is not marked 'available' in {PlatformCatalog.FileName}");
    }

    discoveries.Municipalities = discoveries.Municipalities.Except(held).ToList();
    using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", $"{CheckOptions.ProductToken}/0.1 (+{RepositoryUrl() ?? "local run"})");

    // Province and region of a province the index does not have yet: from the ISTAT list, read once and only if needed.
    IReadOnlyDictionary<string, Areas>? istatAreas = null;
    async Task<Areas?> AreasOf(string province)
    {
        istatAreas ??= await IstatAreas.FetchAsync(client, CancellationToken.None);
        return istatAreas.GetValueOrDefault(province);
    }

    var result = await DiscoveryApplier.ApplyAsync(
        repository, discoveries, SurveyWriter.Load(root), sections, code => DiscoveryApplier.FetchPopulationAsync(client, code), AreasOf, today);
    foreach (var skipped in result.Skipped)
    {
        Console.WriteLine($"apply: skipped {skipped}");
    }

    // Every surveyed municipality gets a folder, even when nothing could be read: method v0.2 scores it too.
    if (Validate(out var current))
    {
        result.CreatedMunicipalities.AddRange(await DiscoveryApplier.CreateSurveyedAsync(
            current!, surveyed, code => DiscoveryApplier.FetchPopulationAsync(client, code), AreasOf, today));
    }

    // The datasets outside the transparency map (B, C) get 'to_verify' records, as `iod scaffold` would.
    var scaffolded = 0;
    if (result.CreatedMunicipalities.Count > 0 && Validate(out var reloaded))
    {
        foreach (var directory in result.CreatedMunicipalities)
        {
            var entry = reloaded!.Municipalities.First(m => m.RelativeDirectory == directory);
            scaffolded += Scaffold.Run(reloaded, entry).Count;
        }
    }

    foreach (var kept in result.Held)
    {
        Console.WriteLine($"apply: held {kept}");
    }

    foreach (var newer in result.NewerThanReviewed)
    {
        Console.WriteLine($"apply: newer edition for a reviewed record {newer}");
    }

    Console.WriteLine($"apply: {result.CreatedMunicipalities.Count} municipalities created, {result.WrittenRecords.Count} records written from discoveries, {scaffolded} to research by hand, {result.KeptRecords.Count} kept (already verified by a person), {result.Held.Count} held (the new reading found less), {result.NewerThanReviewed.Count} reviewed records with a newer edition to add by hand");
    return Validate(out _) ? 0 : 1;
}

void Score(Repository repository)
{
    var state = StateFile.Load(Path.Combine(root, RepoPaths.StateFile));
    var scores = Scorer.Score(repository, state, today, now, SurveyWriter.Load(root).Municipalities);
    ScoreWriter.WriteLatest(root, scores);
    ScoreWriter.AppendHistory(root, scores);
    foreach (var m in scores.Municipalities)
    {
        Console.WriteLine($"score: {m.Name,-12} publication {Show(m.PublicationIndex),5}  coverage {Show(m.CoverageIndex),5}  census {Show(m.CensusProgress),5}%");
    }
}

// Says what a step did not reach. Only the work the time was not enough for starts another run at once: a provider that asks to
// slow down would answer the same, run after run, so its sites wait for the schedule.
void ReportLeft(string step, string what, int left, int refused)
{
    if (refused > 0)
    {
        Console.WriteLine($"{step}: {refused} {what} left in peace: their provider keeps answering \"too many requests\"");
    }

    if (left > refused)
    {
        Console.WriteLine($"{step}: time budget spent: the other {left - refused} {what} due come first next time");
        Console.WriteLine(WorkLeft());
    }
}

// Who answers behind each address: a few requests at once to the same vendor, many to different ones.
Providers WebProviders()
{
    // Each question to the DNS keeps a thread busy until it is answered.
    ThreadPool.GetMinThreads(out var workers, out var ports);
    ThreadPool.SetMinThreads(Math.Max(workers, 64), ports);
    return new Providers(new ProviderOptions { Resolve = Providers.ResolveAsync });
}

int RunDatabase()
{
    var allowDrops = options.GetValueOrDefault("allow-drops");
    if (allowDrops is not (null or "yes" or "no"))
    {
        return UsageError("--allow-drops takes yes or no");
    }

    var previous = options.GetValueOrDefault("previous");
    if (previous is not null && !File.Exists(previous))
    {
        return UsageError($"--previous: there is no file {previous}");
    }

    if (!Validate(out var repository))
    {
        return 1;
    }

    var scores = ScoreWriter.ReadLatest(root);
    if (scores is null)
    {
        Console.Error.WriteLine($"error: {JsonShards.FolderOf(RepoPaths.ScoresLatestFile)}/ not found: run 'iod score' first");
        return 3;
    }

    var folder = options.TryGetValue("out", out var outOption) ? Path.GetFullPath(outOption) : Path.Combine(root, RepoPaths.DatabaseDir);
    var path = Path.Combine(folder, DatabaseBuilder.FileName);
    var result = DatabaseBuilder.Build(DatabaseSources.Load(repository!, scores, options.GetValueOrDefault("commit")), path, now);
    foreach (var (table, rows) in result.Rows.OrderByDescending(r => r.Value))
    {
        Console.WriteLine($"  {table,-20} {rows.ToString("N0", CultureInfo.InvariantCulture),10}");
    }

    foreach (var left in result.LeftOut)
    {
        Console.WriteLine($"database: left out {left}");
    }

    var size = (new FileInfo(path).Length / 1e6).ToString("0.0", CultureInfo.InvariantCulture);
    Console.WriteLine($"database: written {path} ({size} MB), checked and equal to the files");
    if (previous is null)
    {
        return 0;
    }

    var drops = DatabaseComparison.Drops(previous, path);
    foreach (var drop in drops)
    {
        Console.Error.WriteLine($"{(allowDrops == "yes" ? "warning" : "error")}: compared with the previous version, {drop}");
    }

    if (drops.Count == 0)
    {
        Console.WriteLine("database: nothing went missing since the previous version");
    }

    return drops.Count == 0 || allowDrops == "yes" ? 0 : 3;
}

bool Site()
{
    // The pages also show the records, the survey and the discoveries; problems in them are reported by `validate`.
    var quiet = new Diagnostics();
    var source = options.TryGetValue("database", out var file) ? SiteSources.FromDatabase(root, file, quiet) : SiteSources.FromFiles(root, quiet);
    if (source is null)
    {
        Console.Error.WriteLine($"error: {JsonShards.FolderOf(RepoPaths.ScoresLatestFile)}/ not found: run 'iod score' first");
        return false;
    }

    var aggregates = Aggregates.Compute(source.Scores, source.State, source.History);
    var input = new SitePages.Inputs(
        source.Scores,
        source.Repository,
        source.State,
        source.Survey,
        source.Discoveries,
        File.Exists(Path.Combine(root, PlatformCatalog.FileName)) ? PlatformCatalog.Load(root, quiet) : null,
        RepositoryUrl());
    var written = SiteGenerator.Write(root, aggregates, input);
    Console.WriteLine($"site: {written.Count} files written to {RepoPaths.SiteDir}/{(file is null ? "" : $", from {file}")}");

    // The same figures, in short, on the repository's main page (README.md and README.it.md).
    var readmes = ReadmeStats.Update(root, aggregates, source.Survey, ReadmeStats.SiteUrl());
    Console.WriteLine(readmes.Count == 0 ? "site: README figures unchanged" : $"site: figures updated in {string.Join(", ", readmes)}");
    return true;
}

// Printed when a time budget ran out with work still due: the workflow then starts another run straight away.
static string WorkLeft() => "iod: work left for the next run";

// Rotation: --max-age <days> is the normal refresh interval; only what is due is read (null: everything is read).
TimeSpan? MaxAge() => options.ContainsKey("max-age") ? TimeSpan.FromDays(Number("max-age", 0)) : null;

// Time budget: --budget <minutes>, counted from the start of the command; nothing new is started after it.
DateTimeOffset? Deadline() => options.ContainsKey("budget") ? now.AddMinutes(Number("budget", 0)) : null;

string Rotated(int selected, int candidates) =>
    selected == candidates ? "" : $" ({selected} of {candidates} by rotation: the ones refreshed longest ago)";

double Number(string key, double fallback)
{
    if (!options.TryGetValue(key, out var text))
    {
        return fallback;
    }

    if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value >= 0)
    {
        return value;
    }

    throw new ArgumentException($"--{key} must be a non-negative number");
}

static string? RepositoryUrl()
{
    var explicitUrl = Environment.GetEnvironmentVariable("IOD_REPOSITORY_URL");
    if (!string.IsNullOrEmpty(explicitUrl))
    {
        return explicitUrl;
    }

    var server = Environment.GetEnvironmentVariable("GITHUB_SERVER_URL");
    var repository = Environment.GetEnvironmentVariable("GITHUB_REPOSITORY");
    return string.IsNullOrEmpty(server) || string.IsNullOrEmpty(repository) ? null : $"{server}/{repository}";
}

static string Show(double? value) => value?.ToString("0.0", CultureInfo.InvariantCulture) ?? "–";

static int UsageError(string message)
{
    Console.Error.WriteLine($"error: {message}");
    Console.Error.WriteLine("run 'iod --help' for usage");
    return 2;
}
