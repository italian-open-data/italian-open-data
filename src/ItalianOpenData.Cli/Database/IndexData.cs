using System.Security.Cryptography;
using System.Text;
using ItalianOpenData.Checks;
using ItalianOpenData.Discovery;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.National;
using ItalianOpenData.Scoring;
using ItalianOpenData.Services;
using ItalianOpenData.Survey;
using ItalianOpenData.Transit;
using ItalianOpenData.Yaml;
using Microsoft.Data.Sqlite;

namespace ItalianOpenData.Database;

/// <summary>
/// Everything the index knows, read from its database, with the catalog and the corrections of people from git
/// (docs/STORAGE.md). A command reads it, adds what it learned and saves it whole: the scores are computed again at every
/// save, so any saved database is consistent and can be published.
/// </summary>
public sealed class IndexData
{
    /// <summary>In <c>meta</c>: the hash of the catalog and of the corrections the database was made with.</summary>
    internal const string InputsKey = "inputs_sha256";

    /// <summary>In <c>meta</c>: only some municipalities, to try something (`iod extract`). Never published.</summary>
    public const string ExcerptKey = "excerpt";

    private Known _saved;
    private readonly string _inputs;

    private IndexData(Known saved, string inputs)
    {
        (_saved, _inputs) = (saved, inputs);
        (Repository, Survey, Discoveries, Links) = (saved.Repository, saved.Survey, saved.Discoveries, saved.Links);
    }

    public Repository Repository { get; set; }

    public SurveyFile Survey { get; set; }

    public DiscoveryFile Discoveries { get; set; }

    public StateFile Links { get; set; }

    /// <summary>The bus timetables. Their changes are not written down (<see cref="ChangeLog"/>).</summary>
    public required TransitFile Transit { get; set; }

    public required NationalFile National { get; set; }

    public required ServiceFile Services { get; set; }

    /// <summary>How much the national portals have for each municipality.</summary>
    public required PortalFile Portals { get; set; }

    public required ScoreHistory History { get; init; }

    public required List<ChangeRow> Changes { get; init; }

    public required List<RunRow> Runs { get; init; }

    public required List<StepRow> Steps { get; init; }

    /// <summary>The date the scores refer to, and when they were computed.</summary>
    public required (DateOnly Date, DateTimeOffset Time) ScoredOn { get; set; }

    public bool Excerpt { get; private set; }

    /// <summary>Whether something was learned since the last save. A new day, catalog or correction counts too.</summary>
    public bool Changed { get; set; }

    /// <summary>
    /// Null when the catalog or the corrections have errors, which go to <paramref name="diagnostics"/>. A record verified by
    /// a person that is no longer among the corrections goes back to the program, which writes it again when it next applies
    /// its findings.
    /// </summary>
    public static IndexData? Load(string root, string path, Diagnostics diagnostics)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"there is no database {path}: see \"Using the tool locally\" in CONTRIBUTING.md to download it", path);
        }

        if (RepositoryLoader.LoadCatalog(root, diagnostics) is not { } catalog || diagnostics.HasErrors)
        {
            return null;
        }

        Task<T> Read<T>(Func<SqliteConnection, T> read) => Task.Run(() =>
        {
            using var connection = DatabaseReader.Open(path);
            return read(connection);
        });

        var repository = Read(c => DatabaseReader.Repository(c, catalog));
        var survey = Read(DatabaseReader.Survey);
        var discoveries = Read(DatabaseReader.Discoveries);
        var links = Read(DatabaseReader.Links);
        var transit = Read(DatabaseReader.Transit);
        var national = Read(DatabaseReader.National);
        var services = Read(DatabaseReader.Services);
        var portals = Read(DatabaseReader.Portals);
        var history = Read(DatabaseReader.ScoreHistory);
        var changes = Read(DatabaseReader.Changes);
        var rest = Read(c => (Runs: DatabaseReader.Runs(c), Steps: DatabaseReader.Steps(c), ScoredOn: DatabaseReader.ScoredOn(c), Excerpt: DatabaseReader.Meta(c, ExcerptKey), Inputs: DatabaseReader.Meta(c, InputsKey), Method: DatabaseReader.Meta(c, "method_version")));
        Task.WhenAll(repository, survey, discoveries, links, transit, national, services, portals, history, changes, rest).GetAwaiter().GetResult();

        var known = new Known(repository.Result, survey.Result, discoveries.Result, links.Result);
        var inputs = InputsHash(root);
        var index = new IndexData(known, inputs)
        {
            Transit = transit.Result,
            National = national.Result,
            Services = services.Result,
            Portals = portals.Result,
            History = new ScoreHistory { Values = history.Result },
            Changes = changes.Result,
            Runs = rest.Result.Runs,
            Steps = rest.Result.Steps,
            ScoredOn = rest.Result.ScoredOn,
            Excerpt = rest.Result.Excerpt is not null,
            Changed = rest.Result.Inputs != inputs || rest.Result.Method != Scorer.MethodVersion,
        };

        return index.Settle(root, diagnostics) ? index : null;
    }

    /// <summary>
    /// What a step can rely on, whatever the one before it wrote: no papers about one person, and the corrections of people over what
    /// the program found. False when the corrections have errors.
    /// </summary>
    public bool Settle(string root, Diagnostics diagnostics)
    {
        // A paper about one person that an earlier filter let through leaves the index as soon as the filter knows it.
        foreach (var municipality in Discoveries.Municipalities)
        {
            PersonalPapers.RemoveFrom(municipality);
        }

        foreach (var link in Links.Urls.Values.Where(l => l.FinalUrl is { } final && PersonalPapers.IsAddress(final)))
        {
            link.FinalUrl = null; // where a link led to
        }

        if (Repository.Municipalities.Select(PersonalPapers.RemoveFrom).ToList() is var clean && !clean.SequenceEqual(Repository.Municipalities))
        {
            Repository = new Repository { Root = Repository.Root, Catalog = Repository.Catalog, Municipalities = clean };
            Changed = true;
        }

        // Without the folder nobody can tell a correction that was removed from one that is not here.
        if (Directory.Exists(Path.Combine(root, Corrections.Folder)))
        {
            var found = Repository.Municipalities.Select(m => m.With(m.Datasets.Values.Where(r => DatabaseBuilder.Origin(r) == "program"))).ToList();
            Repository = new Repository
            {
                Root = root,
                Catalog = Repository.Catalog,
                Municipalities = Corrections.Apply(root, Repository.Catalog, found, diagnostics, partial: Excerpt),
            };
        }

        return !diagnostics.HasErrors;
    }

    /// <summary>
    /// Computes the scores, writes down what changed and replaces the database, once it is checked. Null, and nothing
    /// written, when nothing changed since it was read.
    /// </summary>
    /// <param name="run">The number of the update this save belongs to; without one, the save is an update of its own.</param>
    /// <param name="finished">Whether the update ends with this save.</param>
    /// <param name="steps">The steps that end with this save; their update is <paramref name="run"/>.</param>
    public DatabaseResult? Save(string path, DateOnly today, DateTimeOffset startedAt, DateTimeOffset now, string? commit = null, long? run = null, bool finished = true, IReadOnlyList<StepRow>? steps = null)
    {
        var open = run is null ? null : Runs.FirstOrDefault(r => r.Id == run);
        if (!Changed && today == ScoredOn.Date && !(finished && open is { FinishedAt: null }))
        {
            return null;
        }

        var id = run ?? (Runs.Count == 0 ? 1 : Runs.Max(r => r.Id) + 1);
        var scores = Scorer.Score(Repository, Links, today, now, Survey.Municipalities);
        History.Add(scores);
        var known = new Known(Repository, Survey, Discoveries, Links);
        Changes.AddRange(ChangeLog.Between(_saved, known, id, now));
        Runs.RemoveAll(r => r.Id == id);
        Runs.Add(new RunRow(id, open?.StartedAt ?? startedAt, finished || run is null ? now : null, commit));
        Steps.AddRange((steps ?? []).Select(s => s with { RunId = id }));

        var result = DatabaseBuilder.Build(
            new DatabaseSources
            {
                Repository = Repository,
                Survey = Survey,
                Discoveries = Discoveries,
                Links = Links,
                Transit = Transit,
                National = National,
                Services = Services,
                Portals = Portals,
                Scores = scores,
                History = History,
                Changes = Changes,
                Runs = Runs,
                Steps = Steps,
                SourceCommit = commit,
                Inputs = _inputs,
                Excerpt = Excerpt,
            },
            path,
            now);
        (_saved, ScoredOn, Changed) = (known, (today, now), false);
        return result;
    }

    /// <summary>Keeps only these municipalities, to try something without the weight of the others.</summary>
    public void KeepOnly(Func<string, bool> istatCode)
    {
        Repository = new Repository { Root = Repository.Root, Catalog = Repository.Catalog, Municipalities = Repository.Municipalities.Where(m => istatCode(m.Info.IstatCode)).ToList() };
        Survey = new SurveyFile { UpdatedAt = Survey.UpdatedAt, PlatformsVersion = Survey.PlatformsVersion, Municipalities = Survey.Municipalities.Where(e => istatCode(e.IstatCode)).ToList() };
        Discoveries = new DiscoveryFile { UpdatedAt = Discoveries.UpdatedAt, SectionsVersion = Discoveries.SectionsVersion, Municipalities = Discoveries.Municipalities.Where(m => istatCode(m.IstatCode)).ToList() };
        Transit = new TransitFile { Realtime = Transit.Realtime, Feeds = Transit.Feeds.Select(f => f with { Municipalities = f.Municipalities.Where(s => istatCode(s.IstatCode)).ToList() }).ToList() };
        National = new NationalFile { Sources = National.Sources.Select(s => s with { Municipalities = s.Municipalities.Where(c => istatCode(c.IstatCode)).ToList() }).ToList() };
        Services = new ServiceFile { Pages = Services.Pages.Where(p => istatCode(p.IstatCode)).ToList() };
        Portals = new PortalFile { Portals = Portals.Portals.Select(p => p with { Municipalities = p.Municipalities.Where(m => istatCode(m.IstatCode)).ToList() }).ToList() };
        foreach (var key in History.Values.Keys.Where(k => !istatCode(k.IstatCode)).ToList())
        {
            History.Values.Remove(key);
        }

        Changes.RemoveAll(c => c.IstatCode is null || !istatCode(c.IstatCode));
        _saved = new Known(Repository, Survey, Discoveries, Links); // the municipalities left out have not disappeared
        (Excerpt, Changed) = (true, true);
    }

    private static string InputsHash(string root)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var corrections = Path.Combine(root, Corrections.Folder);
        var files = Directory.Exists(corrections) ? Directory.EnumerateFiles(corrections).Order(StringComparer.Ordinal) : Enumerable.Empty<string>();
        foreach (var file in files.Prepend(Path.Combine(root, RepoPaths.CatalogFile)))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(RepoPaths.Relative(root, file) + "\n"));
            hash.AppendData(File.ReadAllBytes(file));
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
