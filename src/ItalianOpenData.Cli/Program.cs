using System.Globalization;
using System.Net;
using System.Text.Json;
using ItalianOpenData;
using ItalianOpenData.Checks;
using ItalianOpenData.Database;
using ItalianOpenData.Loading;
using ItalianOpenData.National;
using ItalianOpenData.Scoring;
using ItalianOpenData.Site;
using ItalianOpenData.Discovery;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Services;
using ItalianOpenData.Survey;
using ItalianOpenData.Transit;
using ItalianOpenData.Util;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

const string Usage = """
    Italian Open Data — index and score the open data of Italian municipalities.

    Usage: iod <command> [options]

    Commands:
      validate               Check the catalogs and the corrections
      survey                 Recognise the software platforms of municipalities (list from IndicePA); with no option,
                             every province already in the index. A municipality the index lacks is added
      discover               Read the transparency sections of surveyed municipalities whose platform has
                             an adapter
      apply                  Turn the discoveries into records, 'verified_by: iod-discover'; what people wrote in
                             corrections/ is never touched
      transit [<feed>…]      Read the official bus timetables of catalog/transit-feeds.yaml (or only these): stops and
                             lines in each municipality; no timetable is kept
      national [<source>…]   Read the national lists of catalog/national-sources.yaml (or only these): how many residents,
                             pharmacies, schools, employees, digital projects, fuel stations… each has, where its
                             waste figures are, when it last voted; no list is kept.
                             With the name of a portal of catalog/portals.yaml: how much that has for each
      services               Read the pages of places and events of the municipalities' sites: where they are and how
                             much they list, never what
      check                  Check every link
      portals                Check that the national portals of catalog/portals.yaml still have the pages and files the site leads to
      score                  Compute the scores again
      site                   Build the statistics site into site/, and the figures of the README
      run                    check, score and site, in this order
      extract                Copy a few municipalities (--istat or --province) to a small database, to try something
      compare <old> <new>    Compare two databases; fail if a municipality is missing, or if records, documents or
                             links are over 5% fewer
      expired                Of the release tags given on the standard input, one per line, print the versions
                             of the database that are no longer to be kept

    survey, discover, apply, transit, national, services, check, score, site and run read the database of the index; all but site save it too,
    whole and checked, when something changed.

    Several commands can share one reading of the database and one save: iod survey --budget 45 then discover then apply then run.
    Each has its own options. The work that fails stops the others, after saving what they did; bus timetables, national lists and pages of services do not.

    Options:
      --root <dir>       Repository root (default: found from the current folder)
      --today <date>     Reference date YYYY-MM-DD for timeliness (default: today, UTC)
      --only <istat>     check: only this municipality
      --delay <seconds>  check: pause between two requests to the same host (default 2)
      --timeout <secs>   check: per-request timeout (default 30)
      --max-mb <n>       check: largest file to download, in MB (default 100)
      --max-age <days>   survey, discover, transit, national, services, check: rotation. Only what is due is read: never read, read over
                         <days> ago (±15%, fixed per item), or failed and due for a retry (after 1 h, 2 h,
                         4 h… for temporary failures, 6 h… for refusals, 1 day… for broken links)
      --max-age-stable <days>  check: the longest wait of what stays the same. A file that never changed waits this
                         long; a web page, or a file that did change, as long as it has stayed the same
      --budget <minutes> survey, discover, transit, national, services, check: start nothing new after this many minutes; what is left
                         comes first in the next run
      --province <code>  survey, discover, apply: the municipalities of this province (3-digit ISTAT code, e.g. 071)
      --istat <code>     survey, discover, apply, services: a single municipality (6-digit ISTAT code)
                         (discover and apply with neither: every surveyed municipality)
      --database <file>  The database to work on (default: database/italian-open-data.sqlite in the repository)
      --language <code>  site: the language of the pages, it (default) or en
      --out <file>       extract: the database to write
      --commit <id>      The commit of the program and of the corrections, to write in the database
      --run <number>     The update a command belongs to: its commands share one row of the table 'run', which
                         'iod run' closes (default: every command is an update of its own)
      --pages yes        On the first of several commands: meanwhile, read what national bodies publish with a page for each
                         municipality (pages of catalog/national-sources.yaml, files of catalog/portals.yaml), until the others end
      --slow <minutes>   discover, check, with other commands: read the slow platforms (catalog/platforms.yaml), or their links,
                         while those work, and for so long at least
      --save-after <minutes>  With several commands: every so long, once a step ends, save and go on
      --skip <number>    With several commands: the first ones, already done
      --allow-drops yes  compare: only say what went missing
    """;

if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
{
    Console.WriteLine(Usage);
    return args.Length == 0 ? 2 : 0;
}

var (steps, problem) = CommandLine.Parse(args);
if (problem is not null)
{
    return UsageError(problem);
}

// Of the command at work: with several on the line, each has its own.
var (command, positional, options) = steps[0];
var root = options.TryGetValue("root", out var rootOption) ? Path.GetFullPath(rootOption) : RepoPaths.FindRoot(Environment.CurrentDirectory);
if (root is null || !File.Exists(Path.Combine(root, RepoPaths.CatalogFile)))
{
    Console.Error.WriteLine($"error: cannot find {RepoPaths.CatalogFile}; run inside the repository or pass --root");
    return 2;
}

// Whole seconds: keeps timestamps in the committed files short and the diffs readable.
var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
var today = DateOnly.FromDateTime(now.UtcDateTime);
var started = now;
StepCount? counted = null; // what the command had to read, for the table run_step
BackgroundReading<MunicipalityDiscovery>? slowReading = null; // the slow platforms, read while the steps go on
(DateTimeOffset StartedAt, TimeSpan AtLeast, List<SurveyEntry> Due) slowWork = (default, default, []);
BackgroundReading<CheckedLink>? slowLinks = null; // the same for their links
(DateTimeOffset StartedAt, TimeSpan AtLeast, IReadOnlyList<string> Due) slowLinkWork = (default, default, []);
var last = true; // whether no other step does the same work after this one
Providers? providers = null;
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
            return Validate() ? 0 : 1;

        case "site":
            return options.TryGetValue("language", out var language) && !L.Languages.Contains(language)
                ? UsageError($"--language must be one of: {string.Join(", ", L.Languages)}")
                : Site();

        case "portals":
            return await CheckPortals();

        case "extract":
            return Extract();

        case "compare":
            return Compare();

        case "expired":
            {
                var tags = Console.In.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                foreach (var tag in Retention.Expired(tags, now))
                {
                    Console.WriteLine(tag);
                }

                return 0;
            }

        default:
            return Work(command) is null ? UsageError($"unknown command '{command}'") : await Update();
    }
}
catch (Exception ex) when (IsExpected(ex))
{
    Console.Error.WriteLine($"error: {ex.Message}");
    return 3;
}

static void Print(Diagnostics diagnostics)
{
    var annotate = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
    foreach (var d in diagnostics.Items)
    {
        Console.Error.WriteLine(annotate ? d.ToGitHubAnnotation() : d.ToString());
    }
}

bool Validate()
{
    var diagnostics = new Diagnostics();
    var catalog = RepositoryLoader.LoadCatalog(root, diagnostics);
    var corrections = catalog is null ? default : Corrections.Check(root, catalog, diagnostics);

    // The platforms catalog is only used by `survey`, but a broken signature should fail CI like any other file.
    var platforms = File.Exists(Path.Combine(root, PlatformCatalog.FileName)) ? PlatformCatalog.Load(root, diagnostics) : null;
    if (catalog is not null && File.Exists(Path.Combine(root, TransparencySections.FileName)))
    {
        TransparencySections.Load(root, catalog, diagnostics);
    }

    var transit = File.Exists(Path.Combine(root, TransitCatalog.FileName)) ? TransitCatalog.Load(root, diagnostics) : null;
    var national = catalog is not null && File.Exists(Path.Combine(root, NationalCatalog.FileName)) ? NationalCatalog.Load(root, catalog, diagnostics) : null;
    var portals = catalog is not null && File.Exists(Path.Combine(root, PortalCatalog.FileName)) ? PortalCatalog.Load(root, catalog, diagnostics) : null;
    if (File.Exists(Path.Combine(root, FormerCodes.FileName)))
    {
        FormerCodes.Load(root, diagnostics);
    }

    Print(diagnostics);
    if (catalog is not null)
    {
        Console.WriteLine($"validate: catalog v{catalog.Version} ({catalog.Datasets.Count} datasets), {corrections.Records} records corrected in {corrections.Municipalities} municipalities{(platforms is null ? "" : $", {platforms.Platforms.Count} platforms")}{(transit is null ? "" : $", {transit.Feeds.Count} bus timetables, {transit.Feeds.Count(f => f.Realtime is not null)} with live data")}{(national is null ? "" : $", {national.Sources.Count} national lists")}{(portals is null ? "" : $", {portals.Links.Count} datasets with a link to a national portal")}; {diagnostics.ErrorCount} errors, {diagnostics.WarningCount} warnings");
    }

    return catalog is not null && !diagnostics.HasErrors;
}

// One page of each portal: a link to every municipality is worth a look now and then.
async Task<int> CheckPortals()
{
    var diagnostics = new Diagnostics();
    var catalog = RepositoryLoader.LoadCatalog(root, diagnostics);
    var portals = catalog is null ? null : PortalCatalog.Load(root, catalog, diagnostics);
    Print(diagnostics);
    var transit = TransitCatalog.Load(root, diagnostics);
    if (portals is null || transit is null)
    {
        Print(diagnostics);
        return 1;
    }

    using var client = FileClient();
    var web = FileFetcher(client);
    var problems = (await portals.CheckAsync(web, CancellationToken.None)).ToList();
    var timetables = await TimetablePages.CheckAsync(transit, web, CancellationToken.None);
    foreach (var look in timetables.Where(l => !l.IsProblem))
    {
        Console.WriteLine($"timetable page: {look.Address}: {look.Says}");
    }

    problems.AddRange(timetables.Where(l => l.IsProblem).Select(l => $"timetable page: {l.Address}: {l.Says}"));
    foreach (var problem in problems)
    {
        Console.Error.WriteLine((Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" ? "::error::" : "") + problem);
    }

    Console.WriteLine($"portals: {portals.Links.Count} datasets, {timetables.Count} timetable pages, {problems.Count} problems");
    return problems.Count == 0 ? 0 : 1;
}

string DatabasePath() => options.TryGetValue("database", out var file) ? Path.GetFullPath(file) : Path.Combine(root, RepoPaths.DatabaseDir, DatabaseBuilder.FileName);

// What the index knows; null when the catalog or the corrections have errors, which are printed.
IndexData? Load()
{
    var diagnostics = new Diagnostics();
    var index = IndexData.Load(root, DatabasePath(), diagnostics);
    Print(diagnostics);
    return index;
}

// What a command does on the database; null for one that does not work on it.
Func<IndexData, Task<int>>? Work(string name) => name switch
{
    "survey" => RunSurvey,
    "discover" => RunDiscover,
    "apply" => index => Task.FromResult(RunApply(index)),
    "transit" => RunTransit,
    "national" => RunNational,
    "services" => RunServices,
    "check" or "run" => Check,
    "score" => index =>
    {
        index.Changed = true;
        return Task.FromResult(0);
    },
    _ => null,
};

static bool IsExpected(Exception ex) => ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or HttpRequestException or InvalidDataException or Microsoft.Data.Sqlite.SqliteException;

// The commands on the database: read it, do the work of each, save it if something changed. The work that fails saves nothing,
// but what the steps before it learned is saved.
async Task<int> Update()
{
    long? run = null;
    if (options.TryGetValue("run", out var number))
    {
        if (!long.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            return UsageError("--run takes a number");
        }

        run = id;
    }

    var (skip, saveAfter) = ((int)Number("skip", 0), options.ContainsKey("save-after") ? TimeSpan.FromMinutes(Number("save-after", 0)) : (TimeSpan?)null);
    if (skip >= steps.Count)
    {
        return UsageError($"--skip {skip} leaves nothing to do");
    }

    if (Load() is not { } index)
    {
        return 1;
    }

    // With --pages, the pages of catalog/national-sources.yaml and the files of catalog/portals.yaml are read while the steps do the rest, on sites of their own:
    // one every two seconds, they take hours, and this way no update gets longer.
    var stopPages = false;
    Task<List<NationalSourceState>>? pagesRead = null;
    Task<List<PortalState>>? portalsRead = null;
    StartPages();
    var (learned, lastSaved, slowRead, slowFailed) = (new List<StepRow>(), started, new HashSet<string>(StringComparer.Ordinal), 0);
    var (slowLinksRead, slowLinksFailed) = (new HashSet<string>(StringComparer.Ordinal), 0);
    for (var i = skip; i < steps.Count; i++)
    {
        (command, positional, options) = steps[i];
        counted = null;
        last = !steps.Skip(i + 1).Any(s => s.Work == steps[i].Work);
        if (i > skip)
        {
            if (!TakeSlow(i))
            {
                return 1;
            }

            now = Clock();
            now = learned.Exists(s => s.StartedAt >= now) ? learned.Max(s => s.StartedAt).AddSeconds(1) : now; // two steps never begin together in run_step
            today = options.ContainsKey("today") ? today : DateOnly.FromDateTime(now.UtcDateTime);

            // As when each command read the database again.
            var diagnostics = new Diagnostics();
            var settled = index.Settle(root, diagnostics);
            Print(diagnostics);
            if (!settled)
            {
                return 1;
            }
        }

        var changed = index.Changed;
        index.Changed = false;
        int result;
        try
        {
            result = await Work(command)!(index);
        }
        catch (Exception ex) when (steps.Count > 1 && IsExpected(ex))
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            result = 3;
        }

        if (result != 0)
        {
            index.Changed = changed;
            if (steps.Count > 1 && command is "transit" or "national" or "services")
            {
                // It stays due, and never stops the rest.
                Console.WriteLine($"{(Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" ? "::warning::" : "")}{command}: failed, the update goes on");
                continue;
            }

            var kept = await EndSlow(i, wait: false);
            if (kept && (i > skip || index.Changed))
            {
                await Save(ended: false);
            }

            return result;
        }

        if (index.Changed)
        {
            learned.Add(new StepRow(0, steps[i].Work, now, Clock(), counted?.Due, counted?.Done, counted?.Failed, counted?.LeftAlone));
        }

        index.Changed |= changed;
        if (i < steps.Count - 1 && Clock() - lastSaved >= saveAfter)
        {
            if (!TakeSlow(i + 1))
            {
                return 1;
            }

            await SaveAndGoOn();
        }
    }

    if (slowReading is not null || slowLinks is not null)
    {
        if (saveAfter is not null && (slowReading?.IsOver == false || slowLinks?.IsOver == false))
        {
            if (!TakeSlow(steps.Count))
            {
                return 1;
            }

            await SaveAndGoOn(); // what the others learned does not wait for the slow ones
        }

        if (!await EndSlow(steps.Count, wait: true))
        {
            return 1;
        }
    }

    // `run` closes the update: the site comes after.
    await Save(ended: command == "run" || run is null);
    return command == "run" ? Site(index) : 0;

    void StartPages()
    {
        if (!steps[0].Options.ContainsKey("pages"))
        {
            return;
        }

        Volatile.Write(ref stopPages, false);
        var diagnostics = new Diagnostics();
        if (NationalCatalog.Load(root, index.Repository.Catalog, diagnostics) is { } pagesOf && FormerCodes.Load(root, diagnostics) is { } former)
        {
            pagesRead = ReadPages(index, pagesOf.Pages, pagesOf.Sources.Where(s => s.Calendars?.Parts is not null).ToList(), former, () => Volatile.Read(ref stopPages)); // it takes what it needs of the index before its first request
        }

        if (File.Exists(Path.Combine(root, PortalCatalog.FileName)) && PortalCatalog.Load(root, index.Repository.Catalog, diagnostics) is { } portals)
        {
            portalsRead = ReadPortals(index, portals, null, () => Volatile.Read(ref stopPages));
        }

        Print(diagnostics);
    }

    async Task SaveAndGoOn()
    {
        if (await Save(ended: false))
        {
            Console.WriteLine("iod: saved, and going on"); // update-index.sh publishes it
        }

        lastSaved = Clock();
        StartPages();
    }

    // Between two steps nobody else works on the index: what was read of the slow platforms goes in, and among the records too
    // when `apply` was already done. False when the corrections have errors.
    bool TakeSlow(int done)
    {
        if (slowLinks?.Take() is { Count: > 0 } links)
        {
            slowLinksRead.UnionWith(links.Select(l => l.Url));
            slowLinksFailed += links.Count(l => l.Fetch.Outcome is Outcome.NetworkError or Outcome.Timeout or Outcome.ServerError);
            index.Links = Checker.Keep(index.Links, links, slowLinkWork.StartedAt);
            index.Changed = true;
        }

        if (slowReading?.Take() is not { Count: > 0 } read)
        {
            return true;
        }

        slowRead.UnionWith(read.Select(r => r.IstatCode));
        slowFailed += read.Count(r => Reasons.IsTemporary(r.Attempt().Reason));
        index.Discoveries = DiscoveryWriter.Merge(index.Discoveries, read, index.Discoveries.SectionsVersion ?? "", Clock());
        index.Changed = true;
        var diagnostics = new Diagnostics();
        var settled = index.Settle(root, diagnostics);
        if (settled && steps.Take(done).Any(s => s.Command == "apply"))
        {
            settled = RunApply(index, read.Select(r => r.IstatCode).ToHashSet(StringComparer.Ordinal)) == 0 && index.Settle(root, diagnostics);
        }

        if (!index.Excerpt)
        {
            DiscoveryWriter.WriteReport(root, index.Discoveries, index.Repository.Catalog);
        }

        Print(diagnostics);
        return settled;
    }

    // Like TakeSlow, once nothing more is read.
    async Task<bool> EndSlow(int done, bool wait)
    {
        // A municipality takes up to half an hour: those at work are worth waiting for, a little. The links go on meanwhile.
        var problems = new List<Exception?>
        {
            slowReading is null ? null : await slowReading.EndAsync(More(slowWork.StartedAt + slowWork.AtLeast), wait ? TimeSpan.FromMinutes(20) : TimeSpan.Zero),
            slowLinks is null ? null : await slowLinks.EndAsync(More(slowLinkWork.StartedAt + slowLinkWork.AtLeast), wait ? TimeSpan.FromMinutes(2) : TimeSpan.Zero),
        };
        foreach (var problem in problems.OfType<Exception>())
        {
            Console.Error.WriteLine($"the slow platforms were not all read: {problem.Message}");
        }

        var settled = TakeSlow(done);
        var providers = WebProviders();
        last = true; // no other step reads them
        if (slowReading is not null)
        {
            slowReading = null;
            Report("discover_slow", "discover, slow platforms", "municipalities", slowWork.StartedAt, new StepCount(slowWork.Due.Count, slowRead.Count, slowFailed,
                slowWork.Due.Count(e => !slowRead.Contains(e.IstatCode) && providers.IsLeftAlone(new Uri(e.TransparencyUrl!)))));
        }

        if (slowLinks is not null)
        {
            slowLinks = null;
            Report("check_slow", "check, slow platforms", "links", slowLinkWork.StartedAt, new StepCount(slowLinkWork.Due.Count, slowLinksRead.Count, slowLinksFailed,
                slowLinkWork.Due.Count(url => !slowLinksRead.Contains(url) && providers.IsLeftAlone(new Uri(url)))));
        }

        return settled;

        TimeSpan More(DateTimeOffset until) => wait ? until - Clock() : TimeSpan.Zero;

        void Report(string step, string name, string what, DateTimeOffset since, StepCount count)
        {
            if (count.Done > 0)
            {
                learned.Add(new StepRow(0, step, since, Clock(), count.Due, count.Done, count.Failed, count.LeftAlone));
            }

            Console.WriteLine($"{name}: {count.Done} of {count.Due} {what} read, {count.Failed} without an answer");
            ReportStep(name, what, count);
        }
    }

    // Whether there was something to save.
    async Task<bool> Save(bool ended)
    {
        if (pagesRead is not null)
        {
            Volatile.Write(ref stopPages, true);
            try
            {
                var states = await pagesRead;
                index.National = new NationalFile { Sources = index.National.Sources.Where(s => states.TrueForAll(p => p.Id != s.Id)).Concat(states).OrderBy(s => s.Id, StringComparer.Ordinal).ToList() };
                index.Changed |= states.Count > 0;
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                Console.Error.WriteLine($"national: the pages were not read: {ex.Message}"); // they stay due, and never stop the rest
            }

            pagesRead = null;
        }

        if (portalsRead is not null)
        {
            Volatile.Write(ref stopPages, true);
            try
            {
                KeepPortals(index, await portalsRead);
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                Console.Error.WriteLine($"portal: the files were not read: {ex.Message}");
            }

            portalsRead = null;
        }

        var path = DatabasePath();
        if (index.Save(path, today, started, Clock(), options.GetValueOrDefault("commit"), run, ended, learned) is { } saved)
        {
            PrintSaved(path, saved);
            learned.Clear(); // they are written
            return true;
        }

        Console.WriteLine($"{command}: nothing changed, the database stays as it was");
        return false;
    }
}

void PrintSaved(string path, DatabaseResult result)
{
    foreach (var left in result.LeftOut)
    {
        Console.WriteLine($"database: left out {left}");
    }

    var size = (new FileInfo(path).Length / 1e6).ToString("0.0", CultureInfo.InvariantCulture);
    Console.WriteLine($"database: written {path} ({size} MB), read back and equal");
}

// Whole seconds, as in the database.
static DateTimeOffset Clock() => DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());

async Task<int> Check(IndexData index)
{
    var checkOptions = new CheckOptions
    {
        DelayPerHost = TimeSpan.FromSeconds(Number("delay", 2)),
        Timeout = TimeSpan.FromSeconds(Number("timeout", 30)),
        MaxBytes = (long)(Number("max-mb", 100) * 1024 * 1024),
        OnlyIstatCode = options.GetValueOrDefault("only"),
        MaxAge = options.ContainsKey("only") ? null : MaxAge(),
        MaxAgeStable = options.ContainsKey("max-age-stable") ? TimeSpan.FromDays(Number("max-age-stable", 0)) : null,
        Deadline = Deadline(),
        SlowPatience = SlowPatience(5),
        UserAgent = $"{CheckOptions.ProductToken}/0.1 (+{RepositoryUrl() ?? "local run"})",
    };
    if (SlowSites(checkOptions) is { } slow)
    {
        checkOptions = checkOptions with { Where = uri => !slow(uri) };
    }

    using var handler = Handler();

    var targets = Checker.CollectTargets(index.Repository, checkOptions.OnlyIstatCode);
    Console.WriteLine($"check: {targets.Select(t => t.Url).Distinct(StringComparer.Ordinal).Count()} links from {targets.Count} references"
        + (checkOptions.MaxAge is { } age ? $"; rotation: only the links due (checked over {age.TotalDays:0} days ago{(checkOptions.MaxAgeStable is { } stable ? $", up to {stable.TotalDays:0} for what stays the same" : "")}, or failed and due for a retry)" : "")
        + (checkOptions.Deadline is { } end ? $"; budget until {end:HH:mm} UTC" : ""));

    var checker = new Checker(handler, checkOptions, Clock, Console.Out, WebProviders());
    var result = await checker.RunAsync(index.Repository, index.Links, CancellationToken.None);
    if (result.UrlsChecked > 0)
    {
        index.Links = result.State;
        index.Changed = true;
    }

    var summary = string.Join(", ", result.OutcomeCounts.OrderBy(c => c.Key).Select(c => $"{c.Value} {EnumText.ToSnake(c.Key)}"));
    Console.WriteLine($"check: {result.UrlsChecked} links checked ({(summary.Length == 0 ? "none" : summary)}); {result.UrlsChanged} changed since last run");
    var failed = result.OutcomeCounts.Where(c => c.Key is Outcome.NetworkError or Outcome.Timeout or Outcome.ServerError).Sum(c => c.Value);
    ReportStep("check", "links", new StepCount(result.UrlsDue, result.UrlsChecked, failed, result.UrlsRefused));
    return 0;

    static SocketsHttpHandler Handler() => new()
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 5,
        AutomaticDecompression = DecompressionMethods.All,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
    };

    // With --slow, whether a site belongs to a slow platform: this check leaves it to the reading in the background, which the first one starts.
    Func<Uri, bool>? SlowSites(CheckOptions common)
    {
        if (steps.Count < 2 || !options.ContainsKey("slow") || PlatformCatalog.Load(root, new Diagnostics()) is not { } catalog)
        {
            return null;
        }

        var platforms = catalog.Platforms.Where(p => p.Kind == PlatformKind.Transparency && p.Slow).ToList();
        var ids = platforms.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var portals = index.Discoveries.Municipalities // many are on the municipality's own address
            .Where(m => ids.Contains(m.Platform) && m.TransparencyUrl is not null)
            .Select(m => new Uri(m.TransparencyUrl!).Host)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool IsSlow(Uri uri) => portals.Contains(uri.Host) || platforms.Exists(p => p.MatchesHost(uri));
        if (slowLinkWork.StartedAt != default)
        {
            return IsSlow;
        }

        // One link at a time for each provider: the other places are for the municipalities still to read. Not disposed: it goes on when the step ends.
        Checker Links(Func<bool>? stop) => new(
            Handler(), common with { Where = IsSlow, Stop = stop, PerProvider = 1, Deadline = null, SlowPatience = null }, Clock, Console.Out, WebProviders());
        var (repository, links) = (index.Repository, index.Links);
        slowLinkWork = (Clock(), TimeSpan.FromMinutes(Number("slow", 0)), Links(null).Due(repository, links));
        if (slowLinkWork.Due.Count > 0)
        {
            Console.WriteLine($"check: {slowLinkWork.Due.Count} links due on slow platforms, read while the next steps work");
            slowLinks = new BackgroundReading<CheckedLink>((read, stop, cancel) => Links(stop).RunAsync(repository, links, cancel, read));
        }

        return IsSlow;
    }
}

async Task<int> RunSurvey(IndexData index)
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
        : index.Repository.Municipalities.Select(m => m.Info.IstatCode[..3]).Distinct().ToList();
    if (istat is null && provinces.Count == 0)
    {
        return UsageError("survey needs --province <3-digit code> or --istat <6-digit code> while the index has no municipality");
    }

    var all = await IndicePa.FetchMunicipalitiesAsync(client, warning => Console.WriteLine($"survey: {warning}"), CancellationToken.None);
    foreach (var replaced in ReplacedMunicipalities.Forget(index, all))
    {
        Console.WriteLine($"survey: {replaced}: read again from nothing");
    }

    var corrected = Corrections.Websites(root);
    var candidates = all.Where(m => istat is not null ? m.IstatCode == istat : provinces.Any(p => m.IstatCode.StartsWith(p, StringComparison.Ordinal)))
        .Select(m => corrected.TryGetValue(m.IstatCode, out var website) ? m with { Website = website } : m).ToList();
    var previousSurvey = index.Survey.Municipalities.ToDictionary(e => e.IstatCode, StringComparer.Ordinal);
    var discovered = index.Discoveries.Municipalities;
    var misread = discovered.Where(m => m.NothingRecognised).Select(m => (m.IstatCode, m.Platform)).ToHashSet();
    var ownIndex = discovered.Where(m => m.Platform == SectionIndexAdapter.Platform ? m.Datasets.Any(d => d.Outcome == EnumText.ToSnake(DiscoveryOutcome.Found)) : m.NothingRecognised).Select(m => m.IstatCode).ToHashSet(StringComparer.Ordinal);
    var selected = MaxAge() is { } maxAge && istat is null
        ? Rotation.Select(
            candidates,
            m => previousSurvey.GetValueOrDefault(m.IstatCode) is { } previous && !OnVendorSite(previous) && !OfAnotherBody(previous, m) ? previous.Attempt(platforms.Version, misread.Contains((m.IstatCode, previous.TransparencyPlatform ?? string.Empty)) || NotOnItsPortal(previous)) : null,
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

    // Surveyed as another body with the same ISTAT code, on that body's website: to be done again at once.
    static bool OfAnotherBody(SurveyEntry entry, IpaMunicipality listed) => entry.IpaCode is { } code && !code.Equals(listed.IpaCode, StringComparison.OrdinalIgnoreCase);

    // Taken for a municipality's section before the catalogue knew the vendor's site: to be done again at once.
    bool OnVendorSite(SurveyEntry entry) => Uri.TryCreate(entry.TransparencyUrl, UriKind.Absolute, out var url) && platforms.IsVendorSite(url);

    var surveyOptions = new SurveyOptions
    {
        DelayPerHost = TimeSpan.FromSeconds(Number("delay", 2)),
        Timeout = TimeSpan.FromSeconds(Number("timeout", 25)),
        UserAgent = userAgent,
        SlowPatience = SlowPatience(5),
        KnownTransparency = KnownTransparency(index.Repository),
        Provinces = index.Repository.Municipalities.Where(m => m.Info.Province.Code is not null).ToDictionary(m => m.Info.IstatCode, m => m.Info.Province.Code!, StringComparer.Ordinal),
        OwnIndex = ownIndex,
        LastTransparency = previousSurvey.Values
            .Select(e => (e.IstatCode, Url: Uri.TryCreate(e.TransparencyUrl, UriKind.Absolute, out var url) ? url : null))
            .Where(e => e.Url is not null)
            .ToDictionary(e => e.IstatCode, e => e.Url!, StringComparer.Ordinal),
    };
    var web = WebProviders();
    var surveyor = new Surveyor(client, platforms, surveyOptions, Clock, Console.Out, web);
    var entries = await surveyor.RunAsync(selected, CancellationToken.None, Rotation.Stop(Deadline(), () => DateTimeOffset.UtcNow));
    foreach (var entry in entries.Where(e => corrected.ContainsKey(e.IstatCode)))
    {
        entry.WebsiteListed = all.First(m => m.IstatCode == entry.IstatCode).Website; // what IndicePA lists stays written as it is
    }

    var done = entries.Select(e => e.IstatCode).ToHashSet(StringComparer.Ordinal);
    ReportStep("survey", "municipalities", new StepCount(selected.Count, entries.Count, entries.Count(e => Reasons.IsTemporary(e.Attempt().Reason)), selected.Count(m => !done.Contains(m.IstatCode) && surveyor.IsLeftAlone(m))));

    index.Survey = SurveyWriter.Merge(index.Survey, entries, platforms, now);
    index.Changed |= entries.Count > 0;
    if (!index.Excerpt)
    {
        SurveyWriter.WriteReport(root, index.Survey, platforms);
    }

    await AddMunicipalities(index, client, entries);
    var counts = entries.GroupBy(e => e.Result).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {g.Key.Replace('_', ' ')}");
    Console.WriteLine($"survey: {string.Join(", ", counts)}");
    return 0;
}

// Every surveyed municipality is in the index, even when nothing could be read: method v0.2 scores it too.
async Task AddMunicipalities(IndexData index, HttpClient client, IReadOnlyList<SurveyEntry> entries)
{
    // Province and region of a province the index does not have yet: from the ISTAT list, read once and only if needed.
    IReadOnlyDictionary<string, Areas>? istatAreas = null;
    async Task<Areas?> AreasOf(string province)
    {
        istatAreas ??= await IstatAreas.FetchAsync(client, CancellationToken.None);
        return istatAreas.GetValueOrDefault(province);
    }

    var unknown = new List<string>();
    var added = await DiscoveryApplier.NewMunicipalitiesAsync(index.Repository, entries, code => DiscoveryApplier.FetchPopulationAsync(client, code), AreasOf, unknown);
    foreach (var name in unknown)
    {
        Console.WriteLine($"survey: left out {name}: its province is not in the ISTAT list");
    }

    if (added.Count > 0)
    {
        index.Repository = new Repository
        {
            Root = index.Repository.Root,
            Catalog = index.Repository.Catalog,
            Municipalities = index.Repository.Municipalities.Concat(added).OrderBy(m => m.Info.IstatCode, StringComparer.Ordinal).ToList(),
        };
        Console.WriteLine($"survey: {added.Count} municipalities added to the index");
    }
}

// The transparency addresses written in the municipalities' records. The home page of a portal written for several of them
// ("https://servizionline.asmecal.it/") is none's own: their pages are below it, and the survey looks for them again.
static Dictionary<string, Uri> KnownTransparency(Repository repository)
{
    var known = new Dictionary<string, Uri>(StringComparer.Ordinal);
    foreach (var m in repository.Municipalities)
    {
        if (Uri.TryCreate(m.Info.TransparencySection, UriKind.Absolute, out var url) && url.Scheme is "http" or "https")
        {
            known[m.Info.IstatCode] = url;
        }
    }

    foreach (var shared in known.Where(k => k.Value.PathAndQuery == "/").GroupBy(k => k.Value).Where(g => g.Count() > 1).SelectMany(g => g).ToList())
    {
        known.Remove(shared.Key);
    }

    return known;
}

async Task<int> RunDiscover(IndexData index)
{
    var province = options.GetValueOrDefault("province");
    var istat = options.GetValueOrDefault("istat");
    if ((province is not null && (province.Length != 3 || !province.All(char.IsAsciiDigit)))
        || (istat is not null && (istat.Length != 6 || !istat.All(char.IsAsciiDigit))))
    {
        return UsageError("--province takes a 3-digit ISTAT code (e.g. 071), --istat a 6-digit one (e.g. 071020)");
    }

    var diagnostics = new Diagnostics();
    var sections = TransparencySections.Load(root, index.Repository.Catalog, diagnostics);
    foreach (var d in diagnostics.Items)
    {
        Console.Error.WriteLine(d.ToString());
    }

    if (sections is null)
    {
        return 1;
    }

    if (index.Survey.Municipalities.Count == 0)
    {
        Console.Error.WriteLine("error: no municipality was surveyed: run 'iod survey' first");
        return 3;
    }

    // Not disposed: with --slow they are still at work when the step ends.
    var handler = new SocketsHttpHandler
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 8,
        AutomaticDecompression = DecompressionMethods.All,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
    };
    var client = new HttpClient(handler) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
    var userAgent = $"{CheckOptions.ProductToken}/0.1 (+{RepositoryUrl() ?? "local run"})";
    var web = new PoliteFetcher(client, new FetcherOptions
    {
        UserAgent = userAgent,
        DelayPerHost = TimeSpan.FromSeconds(Number("delay", 2)),
        Timeout = TimeSpan.FromSeconds(Number("timeout", 25)),
    }, WebProviders());
    var discoverer = new Discoverer(
        web,
        [new ParsecAdapter(), new HypersicAdapter(), new JCityGovAdapter(), new TraspareAdapter(), new SiscomAdapter(), new WordPressPagesAdapter(), new WordPressPagesAdapter("wordpress-wpgov-trasparenza"), new AsmenetAdapter(), new OpenCityAdapter(), new MyPortalAdapter(), new ActaGovAdapter(), new PloneAdapter(), new DrupalEntityAdapter(), new ComWebAdapter(), new HalleyAdapter(), new OpenWebAdapter(), new IswebAdapter(),
            new ContrasparenzaAdapter(), new DgEgovAdapter(), new SipalAdapter(), new Pa33Adapter(), new OnlinePaAdapter(), new GvccAdapter(),
            new SectionPagesAdapter(SectionPagesAdapter.MyCity), new SectionPagesAdapter(SectionPagesAdapter.ComuneFacile), new SectionPagesAdapter(SectionPagesAdapter.Cic), new SectionPagesAdapter(SectionPagesAdapter.Csc), new SectionPagesAdapter(SectionPagesAdapter.TrasparenzaPa), new SectionPagesAdapter(SectionPagesAdapter.Mem),
            new SectionIndexAdapter()],
        sections,
        index.Repository.Catalog,
        new DiscoveryOptions { SlowPatience = SlowPatience(10) },
        Clock,
        Console.Out);

    var candidates = index.Survey.Municipalities
        .Where(e => istat is not null ? e.IstatCode == istat : province is null || e.IstatCode.StartsWith(province, StringComparison.Ordinal))
        .Where(e => discoverer.HasAdapter(e.TransparencyPlatform) && e.TransparencyUrl is not null && e.Result != EnumText.ToSnake(SurveyClass.RobotsBlocked))
        .ToList();
    var previousDiscoveries = index.Discoveries.Municipalities.ToDictionary(m => m.IstatCode, StringComparer.Ordinal);
    var selected = MaxAge() is { } maxAge && istat is null
        ? Rotation.Select(
            candidates,
            e => previousDiscoveries.GetValueOrDefault(e.IstatCode) is { } previous && previous.Platform == e.TransparencyPlatform && !discoverer.ReaderImproved(previous) ? previous.Attempt() : null,
            e => e.IstatCode,
            maxAge,
            now)
        : candidates;

    // Then those read before a dataset was added, or with a record that waits for a second reading, the oldest reading first.
    if (MaxAge() is not null && istat is null)
    {
        var due = selected.Select(e => e.IstatCode).ToHashSet(StringComparer.Ordinal);
        var entries = index.Repository.Municipalities.ToDictionary(m => m.Info.IstatCode, StringComparer.Ordinal);
        var incomplete = candidates
            .Where(e => !due.Contains(e.IstatCode) && previousDiscoveries.GetValueOrDefault(e.IstatCode) is { Problem: null } previous
                && (discoverer.MissesDatasets(previous) || (entries.TryGetValue(e.IstatCode, out var entry) && DiscoveryApplier.AwaitsSecondReading(entry, previous, now))))
            .OrderBy(e => previousDiscoveries[e.IstatCode].DiscoveredAt)
            .ToList();
        if (incomplete.Count > 0)
        {
            Console.WriteLine($"discover: {incomplete.Count} municipalities read before the last datasets were added, or with a reading to confirm: read again now");
            selected = [.. selected, .. incomplete];
        }
    }

    // Due only because the program reads better, or looks for more, than the last time: 992 municipalities on 28 December 2026, for 1,665 sections of
    // 34,720. Only those sections are read. One whose turn has come, or with a reading to confirm, is read whole.
    var inPart = new Dictionary<string, MunicipalityDiscovery>(StringComparer.Ordinal);
    if (MaxAge() is { } wholeAge && istat is null)
    {
        var entries = index.Repository.Municipalities.ToDictionary(m => m.Info.IstatCode, StringComparer.Ordinal);
        inPart = selected
            .Where(e => previousDiscoveries.GetValueOrDefault(e.IstatCode) is { } previous
                && discoverer.CanReadInPart(e, previous)
                && Rotation.DueAt(previous.Attempt(), e.IstatCode, wholeAge) > now
                && !(entries.TryGetValue(e.IstatCode, out var entry) && DiscoveryApplier.AwaitsSecondReading(entry, previous, now)))
            .ToDictionary(e => e.IstatCode, e => previousDiscoveries[e.IstatCode], StringComparer.Ordinal);
    }

    Console.WriteLine($"discover: {selected.Count} municipalities on a platform with an adapter{Rotated(selected.Count, candidates.Count)}{(inPart.Count > 0 ? $"; {inPart.Count} of them only for the sections we now read better" : "")}");
    if (selected.Count == 0)
    {
        if (candidates.Count > 0)
        {
            Console.WriteLine("discover: nothing is due");
            return 0;
        }

        return 2;
    }

    if (steps.Count > 1 && options.ContainsKey("slow") && PlatformCatalog.Load(root, diagnostics) is { } platforms)
    {
        var slow = platforms.Platforms.Where(p => p.Kind == PlatformKind.Transparency && p.Slow).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        if (selected.Where(e => slow.Contains(e.TransparencyPlatform!)).ToList() is { Count: > 0 } apart)
        {
            Console.WriteLine($"discover: {apart.Count} of them on a slow platform, read while the next steps work");
            selected = selected.Where(e => !slow.Contains(e.TransparencyPlatform!)).ToList();
            slowWork = (Clock(), TimeSpan.FromMinutes(Number("slow", 0)), apart);
            slowReading = new BackgroundReading<MunicipalityDiscovery>((read, stop, cancel) => discoverer.RunAsync(apart, cancel, stop, inPart: e => inPart.GetValueOrDefault(e.IstatCode), read: read, background: true));
        }
    }

    var results = await discoverer.RunAsync(
        selected,
        CancellationToken.None,
        Rotation.Stop(Deadline(), () => DateTimeOffset.UtcNow),
        Rotation.Stop(Deadline() - TimeSpan.FromMinutes(Number("budget", 0) / 3), () => DateTimeOffset.UtcNow),
        e => inPart.GetValueOrDefault(e.IstatCode),
        Deadline() is { } end ? () => end - DateTimeOffset.UtcNow : null);
    var done = results.Select(r => r.IstatCode).ToHashSet(StringComparer.Ordinal);
    ReportStep("discover", "municipalities", new StepCount(selected.Count, results.Count, results.Count(r => Reasons.IsTemporary(r.Attempt().Reason)), selected.Count(e => !done.Contains(e.IstatCode) && web.Providers.IsLeftAlone(new Uri(e.TransparencyUrl!)))));
    index.Discoveries = DiscoveryWriter.Merge(index.Discoveries, results, sections.Version, now);
    index.Changed |= results.Count > 0;
    if (!index.Excerpt)
    {
        DiscoveryWriter.WriteReport(root, index.Discoveries, index.Repository.Catalog);
    }

    return 0;
}

async Task<int> RunTransit(IndexData index)
{
    var diagnostics = new Diagnostics();
    var catalog = TransitCatalog.Load(root, diagnostics);
    Print(diagnostics);
    if (catalog is null)
    {
        return 1;
    }

    if (positional.FirstOrDefault(id => catalog.Feeds.All(f => f.Id != id)) is { } unknown)
    {
        return UsageError($"'{unknown}' is not a feed of {TransitCatalog.FileName}");
    }

    var due = positional.Count > 0 ? catalog.Feeds.Where(f => positional.Contains(f.Id)).ToList()
        : MaxAge() is { } maxAge ? TransitIndexer.Due(catalog, index.Transit, maxAge, now)
        : catalog.Feeds.ToList();

    // The live data first: a few seconds, at every run.
    var live = RealtimeChecker.Due(catalog, index.Transit, now).Where(x => positional.Count == 0 || positional.Contains(x.Feed.Id)).ToList();
    Console.WriteLine($"transit: {live.Count} addresses of live data{Rotated(live.Count, RealtimeChecker.All(catalog).Count())}");
    IReadOnlyList<RealtimeState> asked = [];
    if (live.Count > 0)
    {
        using var client = FileClient();
        asked = await new RealtimeChecker(LiveFetcher(client), Clock, Console.Out).RunAsync(live, index.Transit, CancellationToken.None);
    }

    Console.WriteLine($"transit: {due.Count} bus timetables{(positional.Count > 0 ? "" : Rotated(due.Count, catalog.Feeds.Count))}");
    IReadOnlyList<TransitFeedState> read = [];
    if (due.Count > 0)
    {
        using var client = FileClient();
        var web = FileFetcher(client);

        // Without the boundaries no stop has a municipality: the timetables stay due, and the rest of the update goes on.
        var boundaries = await web.DownloadAsync(new Uri(MunicipalityMap.Address), TransitIndexer.MaxBytes, CancellationToken.None);
        if (!boundaries.Ok)
        {
            Console.WriteLine($"transit: nothing read, the boundaries of the municipalities did not arrive: {boundaries.Problem}");
            index.Changed |= RealtimeChecker.IsNews(index.Transit, asked);
            index.Transit.Realtime = RealtimeChecker.Merge(catalog, index.Transit, asked);
            return 0;
        }

        var map = MunicipalityMap.Parse(boundaries.Content);
        read = await new TransitIndexer(web, Clock, Console.Out).RunAsync(due, index.Transit, map, Rotation.Stop(Deadline(), () => DateTimeOffset.UtcNow), CancellationToken.None);
        ReportStep("transit", "bus timetables", new StepCount(due.Count, read.Count, read.Count(f => Reasons.IsTemporary(Reasons.Parse(f.Reason))), 0));
    }

    var merged = TransitIndexer.Merge(catalog, index.Transit, read);
    merged.Realtime = RealtimeChecker.Merge(catalog, merged, asked);
    index.Changed |= read.Count > 0 || RealtimeChecker.IsNews(index.Transit, asked) || !merged.Realtime.Select(r => (r.FeedId, r.Kind, r.License, r.LandingPage)).SequenceEqual(index.Transit.Realtime.Select(r => (r.FeedId, r.Kind, r.License, r.LandingPage))) || !merged.Feeds.Select(f => (f.Id, f.Publisher, f.PublisherType, f.License, f.LandingPage))
        .SequenceEqual(index.Transit.Feeds.Select(f => (f.Id, f.Publisher, f.PublisherType, f.License, f.LandingPage)));
    index.Transit = merged;
    return 0;
}

async Task<int> RunNational(IndexData index)
{
    var diagnostics = new Diagnostics();
    var catalog = NationalCatalog.Load(root, index.Repository.Catalog, diagnostics);
    var former = FormerCodes.Load(root, diagnostics);
    Print(diagnostics);
    if (catalog is null || former is null)
    {
        return 1;
    }

    // A portal too, when it is named: `iod national cruscotto-italia --budget 5` reads its files for five minutes.
    var portals = positional.Count > 0 && File.Exists(Path.Combine(root, PortalCatalog.FileName)) ? PortalCatalog.Load(root, index.Repository.Catalog, diagnostics) : null;
    if (positional.FirstOrDefault(id => catalog.Sources.All(s => s.Id != id) && catalog.Pages.All(p => p.Id != id) && portals?.Links.Values.Any(l => l.Portal.Id == id) != true) is { } unknown)
    {
        return UsageError($"'{unknown}' is not a source of {NationalCatalog.FileName}");
    }

    var due = positional.Count > 0 ? catalog.Sources.Where(s => positional.Contains(s.Id) && s.Calendars?.Parts is null).ToList()
        : (MaxAge() is { } maxAge ? NationalIndexer.Due(catalog, index.National, maxAge, now) : catalog.Sources).Where(s => s.Calendars?.Parts is null).ToList(); // those are read with the pages
    Console.WriteLine($"national: {due.Count} national lists{(positional.Count > 0 ? "" : Rotated(due.Count, catalog.Sources.Count))}");
    IReadOnlyList<NationalSourceState> read = [];
    if (due.Count > 0)
    {
        using var client = FileClient();
        var web = FileFetcher(client);
        var places = PlacesOf(index, former, web);
        async Task<IReadOnlyDictionary<string, string>?> TaxCodes()
        {
            try
            {
                var known = index.Repository.Municipalities.Select(m => m.Info.IstatCode).ToHashSet(StringComparer.Ordinal);
                return (await IndicePa.FetchMunicipalitiesAsync(client, _ => { }, CancellationToken.None)).Where(m => m.TaxCode is { Length: 11 } && known.Contains(m.IstatCode))
                    .DistinctBy(m => m.TaxCode).ToDictionary(m => m.TaxCode!, m => m.IstatCode, StringComparer.Ordinal);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or JsonException)
            {
                Console.WriteLine($"national: IndicePA did not answer: {ex.Message}");
                return null;
            }
        }

        read = await new NationalIndexer(web, () => places.Value, Clock, Console.Out, TaxCodes).RunAsync(due, index.National, Rotation.Stop(Deadline(), () => DateTimeOffset.UtcNow), CancellationToken.None);
        ReportStep("national", "national lists", new StepCount(due.Count, read.Count, read.Count(s => Reasons.IsTemporary(Reasons.Parse(s.Reason))), 0));
    }

    if (positional.Count > 0)
    {
        read = [.. read, .. await ReadPages(index, catalog.Pages.Where(p => positional.Contains(p.Id)).ToList(), catalog.Sources.Where(s => s.Calendars?.Parts is not null && positional.Contains(s.Id)).ToList(),
            former, Rotation.Stop(Deadline(), () => DateTimeOffset.UtcNow))];
    }

    if (portals is not null)
    {
        KeepPortals(index, await ReadPortals(index, portals, positional, Rotation.Stop(Deadline(), () => DateTimeOffset.UtcNow)));
    }

    var merged = NationalIndexer.Merge(catalog, index.National, read);
    index.Changed |= read.Count > 0 || !merged.Sources.Select(Description).SequenceEqual(index.National.Sources.Select(Description));
    index.National = merged;
    return 0;

    static (string, string, string, string?, string, string?, string, string?) Description(NationalSourceState s) => (s.Id, s.Dataset, s.Title, s.TitleIt, s.Publisher, s.License, s.LandingPage, s.MunicipalityPage);
}

// The places, the events and the waste calendar on the municipalities' own sites: where the page is, and how much it lists.
async Task<int> RunServices(IndexData index)
{
    var istat = options.GetValueOrDefault("istat");
    using var handler = new SocketsHttpHandler
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 8,
        AutomaticDecompression = DecompressionMethods.All,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
    };
    using var client = new HttpClient(handler) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
    var web = new PoliteFetcher(client, new FetcherOptions
    {
        UserAgent = $"{CheckOptions.ProductToken}/0.1 (+{RepositoryUrl() ?? "local run"})",
        DelayPerHost = TimeSpan.FromSeconds(Number("delay", 2)),
        Timeout = TimeSpan.FromSeconds(Number("timeout", 25)),
    }, WebProviders());
    var known = index.Repository.Municipalities.Select(m => m.Info.IstatCode).ToHashSet(StringComparer.Ordinal);
    var surveys = index.Survey.Municipalities.Where(e => known.Contains(e.IstatCode) && (istat is null || e.IstatCode == istat)).ToList();
    var due = ServicePageReader.Due(surveys, index.Services, istat is null ? MaxAge() : null, now);
    Console.WriteLine($"services: {due.Count} municipalities with a page of places, events or waste calendar due, out of {surveys.Count}");
    if (due.Count == 0)
    {
        return 0;
    }

    var reader = new ServicePageReader(web, Clock, Console.Out, SlowPatience(3));
    var read = await reader.RunAsync(due, Rotation.Stop(Deadline(), () => DateTimeOffset.UtcNow), CancellationToken.None);
    var done = read.Select(p => p.IstatCode).ToHashSet(StringComparer.Ordinal);
    ReportStep("services", "municipalities", new StepCount(due.Count, done.Count, read.Where(p => Reasons.IsTemporary(p.Attempt().Reason)).DistinctBy(p => p.IstatCode).Count(), due.Count(v => !done.Contains(v.IstatCode) && reader.IsLeftAlone(v))));
    Console.WriteLine($"services: {string.Join(", ", read.GroupBy(p => $"{p.Dataset} {p.Reason ?? p.Outcome}").OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key.Replace('_', ' ')} {g.Count()}"))}");
    index.Services = ServicePageReader.Merge(index.Services, read);
    index.Changed |= read.Count > 0;
    return 0;
}

// How to give the items of a list to the municipalities; the boundaries are asked for only when something needs them.
Lazy<Task<NationalPlaces?>> PlacesOf(IndexData index, FormerCodes former, PoliteFetcher web)
{
    var municipalities = index.Repository.Municipalities; // now: the index can change while the pages are read
    return new Lazy<Task<NationalPlaces?>>(async () =>
    {
        var boundaries = await web.DownloadAsync(new Uri(MunicipalityMap.Address), TransitIndexer.MaxBytes, CancellationToken.None);
        return boundaries.Ok ? new NationalPlaces(municipalities.Select(m => (m.Info.IstatCode, m.Info.Name, m.Info.Region.Name)), former, MunicipalityMap.Parse(boundaries.Content), municipalities.Where(m => m.Info.Province.Code is not null).DistinctBy(m => m.Info.Province.Code).ToDictionary(m => m.Info.Province.Code!, m => m.Info.Region.Name, StringComparer.Ordinal)) : null;
    });
}

// What national bodies, and the waste companies, publish with a page for each municipality. One after the other for the former; the
// companies meanwhile, each on a site of its own.
async Task<List<NationalSourceState>> ReadPages(IndexData index, IReadOnlyList<NationalPages> pages, IReadOnlyList<NationalSource> companies, FormerCodes former, Func<bool> stop)
{
    using var client = FileClient();
    var web = FileFetcher(client);
    var known = index.National.Sources.ToDictionary(s => s.Id, StringComparer.Ordinal);
    var reader = new MunicipalityPages(web, former, index.Repository.Municipalities.Select(m => (m.Info.IstatCode, m.Info.Name, m.Info.Region.Name)).ToList(), Clock, Console.Out);
    var places = PlacesOf(index, former, web);
    var lists = new NationalIndexer(web, () => places.Value, Clock, Console.Out);
    var company = new CalendarPages(
        web, async (source, before) => (await lists.RunAsync([source], new NationalFile { Sources = before is null ? [] : [before] }, stop, CancellationToken.None)).FirstOrDefault(), Clock, Console.Out);
    var companiesRead = Task.WhenAll(companies.Select(c => company.RunAsync(c, known.GetValueOrDefault(c.Id), stop, CancellationToken.None)));
    var states = new List<NationalSourceState>();
    foreach (var page in pages)
    {
        if (!stop() && await reader.RunAsync(page, known.GetValueOrDefault(page.Id), stop, CancellationToken.None) is { } state)
        {
            states.Add(state);
        }
    }

    states.AddRange((await companiesRead).OfType<NationalSourceState>());
    return states;
}

// The file each portal has for a municipality, for how much there is and of when; only these portals, when some are named.
async Task<List<PortalState>> ReadPortals(IndexData index, PortalCatalog catalog, IReadOnlyList<string>? only, Func<bool> stop)
{
    using var client = FileClient();
    var reader = new PortalReader(FileFetcher(client), index.Repository.Municipalities.Select(m => m.Info.IstatCode).ToList(), Clock, Console.Out);
    var states = new List<PortalState>();
    foreach (var portal in catalog.Links.Values.GroupBy(l => l.Portal).Where(g => only?.Contains(g.Key.Id) != false))
    {
        if (!stop() && await reader.RunAsync(portal.Key, portal.ToList(), index.Portals.Portals.Find(p => p.Id == portal.Key.Id), stop, CancellationToken.None) is { } state)
        {
            states.Add(state);
        }
    }

    return states;
}

static void KeepPortals(IndexData index, List<PortalState> read)
{
    index.Portals = new PortalFile { Portals = index.Portals.Portals.Where(p => read.TrueForAll(r => r.Id != p.Id)).Concat(read).OrderBy(p => p.Id, StringComparer.Ordinal).ToList() };
    index.Changed |= read.Count > 0;
}

// For the large files of a few publishers: no limit on the whole download, only on the wait for an answer.
HttpClient FileClient() => new(new SocketsHttpHandler
{
    AllowAutoRedirect = true,
    MaxAutomaticRedirections = 8,
    AutomaticDecompression = DecompressionMethods.All,
    ConnectTimeout = TimeSpan.FromSeconds(15),
    SslOptions = OlderTls.Options(),
})
{ Timeout = System.Threading.Timeout.InfiniteTimeSpan };

// For live data: an answer that takes long is of no use to who waits for a bus. The pages that would like to read it are the site's.
PoliteFetcher LiveFetcher(HttpClient client) => new(client, new FetcherOptions
{
    UserAgent = $"{CheckOptions.ProductToken}/0.1 (+{RepositoryUrl() ?? "local run"})",
    DelayPerHost = TimeSpan.FromSeconds(Number("delay", 2)),
    Timeout = TimeSpan.FromSeconds(15),
    DownloadTimeout = TimeSpan.FromSeconds(25),
    Origin = Uri.TryCreate(RepositoryUrl(), UriKind.Absolute, out var url) && url.Segments.Length > 1 ? $"https://{url.Segments[1].Trim('/')}.github.io" : null,
}, WebProviders());

PoliteFetcher FileFetcher(HttpClient client) => new(client, new FetcherOptions
{
    UserAgent = $"{CheckOptions.ProductToken}/0.1 (+{RepositoryUrl() ?? "local run"})",
    DelayPerHost = TimeSpan.FromSeconds(Number("delay", 2)),
    Timeout = TimeSpan.FromSeconds(Number("timeout", 25)),
}, WebProviders());

// `only`: those read after the others were done.
int RunApply(IndexData index, IReadOnlySet<string>? only = null)
{
    var province = options.GetValueOrDefault("province");
    var istat = options.GetValueOrDefault("istat");
    var diagnostics = new Diagnostics();
    var sections = TransparencySections.Load(root, index.Repository.Catalog, diagnostics);
    var platforms = PlatformCatalog.Load(root, diagnostics);
    Print(diagnostics);
    if (sections is null || platforms is null)
    {
        return 1;
    }

    // Only platforms whose adapter the catalog marks 'available' become records; others stay proposals to look at.
    var available = platforms.Platforms.Where(p => p.Kind == PlatformKind.Transparency && p.Adapter == AdapterStatus.Available).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
    var discoveries = index.Discoveries.Municipalities
        .Where(m => only?.Contains(m.IstatCode) ?? (istat is not null ? m.IstatCode == istat : province is null || m.IstatCode.StartsWith(province, StringComparison.Ordinal)))
        .ToLookup(m => available.Contains(m.Platform));
    foreach (var m in discoveries[false])
    {
        Console.WriteLine($"apply: held {m.IstatCode} {m.Name}: the adapter for '{m.Platform}' is not marked 'available' in {PlatformCatalog.FileName}");
    }

    var result = DiscoveryApplier.Apply(index.Repository, discoveries[true], sections);
    foreach (var skipped in result.Skipped)
    {
        Console.WriteLine($"apply: skipped {skipped}");
    }

    foreach (var kept in result.Held)
    {
        Console.WriteLine($"apply: held {kept}");
    }

    foreach (var newer in result.NewerThanReviewed)
    {
        Console.WriteLine($"apply: newer edition for a reviewed record {newer}");
    }

    index.Repository = result.Repository;
    index.Changed |= result.Written + result.Doubts > 0;
    Console.WriteLine($"apply: {result.Written} records written from discoveries, {result.Kept} kept (verified by a person), {result.Held.Count} held (the new reading found less), {result.NewerThanReviewed.Count} reviewed records with a newer edition to add by hand");
    return 0;
}

// Says what a step did not reach. Only the work the time was not enough for starts another run at once: a provider that asks to
// slow down would answer the same, run after run, so its sites wait for the schedule.
void ReportStep(string step, string what, StepCount count)
{
    counted = count;
    if (count.LeftAlone > 0)
    {
        Console.WriteLine($"{step}: {count.LeftAlone} {what} left in peace: their provider keeps answering \"too many requests\", or does not answer at all");
    }

    if (count.Due - count.Done - count.LeftAlone is > 0 and var left)
    {
        Console.WriteLine($"{step}: {(Deadline() > DateTimeOffset.UtcNow ? "only slow providers or a few sites were left" : "time budget spent")}: the other {left} {what} due come first next time");
        if (last)
        {
            Console.WriteLine(WorkLeft());
        }
    }
}

// Who answers behind each address: a few requests at once to the same vendor, many to different ones. The steps share it: who
// did not answer one is not waited for by the next.
Providers WebProviders()
{
    if (providers is not null)
    {
        return providers;
    }

    // Each question to the DNS keeps a thread busy until it is answered.
    ThreadPool.GetMinThreads(out var workers, out var ports);
    ThreadPool.SetMinThreads(Math.Max(workers, 64), ports);
    return providers = new Providers(new ProviderOptions { Resolve = Providers.ResolveAsync });
}

int Extract()
{
    var code = options.GetValueOrDefault("istat") ?? options.GetValueOrDefault("province");
    if (code is null || !options.TryGetValue("out", out var file) || Path.GetFullPath(file) == DatabasePath())
    {
        return UsageError("extract needs --istat or --province, and --out <file>, another file than the one it reads");
    }

    if (Load() is not { } index)
    {
        return 1;
    }

    index.KeepOnly(istat => istat.StartsWith(code, StringComparison.Ordinal));
    if (index.Repository.Municipalities.Count == 0)
    {
        return UsageError($"no municipality of the index has a code that starts with {code}");
    }

    PrintSaved(Path.GetFullPath(file), index.Save(Path.GetFullPath(file), today, now, now, options.GetValueOrDefault("commit"))!);
    return 0;
}

int Compare()
{
    var allowDrops = options.GetValueOrDefault("allow-drops");
    if (positional.Count != 2 || allowDrops is not (null or "yes" or "no"))
    {
        return UsageError("compare takes two databases, the old and the new; --allow-drops takes yes or no");
    }

    if (positional.FirstOrDefault(f => !File.Exists(f)) is { } missing)
    {
        return UsageError($"there is no file {missing}");
    }

    var drops = DatabaseComparison.Drops(positional[0], positional[1]);
    foreach (var drop in drops)
    {
        Console.Error.WriteLine($"{(allowDrops == "yes" ? "warning" : "error")}: compared with the previous version, {drop}");
    }

    if (drops.Count == 0)
    {
        Console.WriteLine("compare: nothing went missing since the previous version");
    }

    return drops.Count == 0 || allowDrops == "yes" ? 0 : 3;
}

int Site(IndexData? index = null)
{
    // Problems in the catalogs are reported by `validate`.
    var quiet = new Diagnostics();
    index ??= Load();
    if (index is null)
    {
        return 1;
    }

    var source = SiteSources.FromIndex(index);
    var aggregates = Aggregates.Compute(source.Scores, source.State, source.History);
    var input = new SitePages.Inputs(
        source.Scores,
        source.Repository,
        source.State,
        source.Survey,
        source.Discoveries,
        File.Exists(Path.Combine(root, PlatformCatalog.FileName)) ? PlatformCatalog.Load(root, quiet) : null,
        RepositoryUrl(),
        Overview.ReadChecked(root),
        index.Transit,
        index.National,
        index.Services)
    {
        CorrectedWebsites = Corrections.Websites(root),
        Portals = File.Exists(Path.Combine(root, PortalCatalog.FileName)) ? PortalCatalog.Load(root, index.Repository.Catalog, quiet) : null,
        PortalFigures = index.Portals,
        TimetablePages = TransitCatalog.Load(root, quiet)?.TimetablePages ?? new Dictionary<string, string>(),
    };
    var written = SiteGenerator.Write(root, aggregates, input, options.GetValueOrDefault("language", L.Languages[0]));
    Console.WriteLine($"site: {written.Count} files written to {RepoPaths.SiteDir}/");

    if (index.Excerpt)
    {
        return 0;
    }

    // The same figures, in short, on the repository's main page (README.md and README.it.md).
    var readmes = ReadmeStats.Update(root, aggregates, source.Survey, ReadmeStats.SiteUrl());
    Console.WriteLine(readmes.Count == 0 ? "site: README figures unchanged" : $"site: figures updated in {string.Join(", ", readmes)}");
    return 0;
}

// Printed when a time budget ran out with work still due: the workflow then starts another run straight away.
static string WorkLeft() => "iod: work left for the next run";

// Rotation: --max-age <days> is the normal refresh interval; only what is due is read (null: everything is read).
TimeSpan? MaxAge() => options.ContainsKey("max-age") ? TimeSpan.FromDays(Number("max-age", 0)) : null;

// Time budget: --budget <minutes>, counted from the start of the step; nothing new is started after it.
DateTimeOffset? Deadline() => options.ContainsKey("budget") ? now.AddMinutes(Number("budget", 0)) : null;

// With a time budget, slow providers are not waited for alone: how many minutes to go on for them once the others are done.
TimeSpan? SlowPatience(int minutes) => options.ContainsKey("budget") ? TimeSpan.FromMinutes(minutes) : null;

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

static int UsageError(string message)
{
    Console.Error.WriteLine($"error: {message}");
    Console.Error.WriteLine("run 'iod --help' for usage");
    return 2;
}
