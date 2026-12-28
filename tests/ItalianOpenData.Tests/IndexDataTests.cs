using ItalianOpenData.Checks;
using ItalianOpenData.Database;
using ItalianOpenData.Discovery;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.Scoring;
using ItalianOpenData.Survey;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

/// <summary>Reading the database, learning something and saving it: what an update does.</summary>
public sealed class IndexDataTests : IDisposable
{
    private const string Budget = "https://example.it/bilancio-2026.pdf";
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 18, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 22);

    private readonly string _root = Directory.CreateTempSubdirectory().FullName;

    private string DatabasePath => Path.Combine(_root, "database", DatabaseBuilder.FileName);

    public IndexDataTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "catalog"));
        Directory.CreateDirectory(Path.Combine(_root, Corrections.Folder));
        File.Copy(Path.Combine(RepoPaths.FindRoot(AppContext.BaseDirectory)!, RepoPaths.CatalogFile), Path.Combine(_root, RepoPaths.CatalogFile));
        var link = new UrlState { Url = Budget, Outcome = "ok", FirstSeenAt = Now, LastCheckedAt = Now, Sha256 = "aa" };
        var links = new StateFile { UpdatedAt = Now };
        links.Urls[Budget] = link;
        DatabaseBuilder.Build(
            new DatabaseSources
            {
                Repository = Fixtures.Repository(Fixtures.Entry(Fixtures.Municipality(), Program("A01", "2026", Budget))),
                Survey = new SurveyFile { Municipalities = [Survey("siscom")] },
                Discoveries = new DiscoveryFile { Municipalities = [Discovery("2026")] },
                Links = links,
                History = new ScoreHistory(),
                Scores = new ScoresFile { MethodVersion = Scorer.MethodVersion, CatalogVersion = "test", GeneratedAt = Now, ReferenceDate = Today, Municipalities = [] },
            },
            DatabasePath,
            Now);
        Assert.NotNull(Load().Save(DatabasePath, Today, Now, Now)); // from now on it knows its catalog and corrections
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Nothing_learned_writes_nothing_but_a_new_day_does()
    {
        var written = File.GetLastWriteTimeUtc(DatabasePath);

        Assert.Null(Load().Save(DatabasePath, Today, Now.AddHours(1), Now.AddHours(1)));
        Assert.Equal(written, File.GetLastWriteTimeUtc(DatabasePath));

        Assert.NotNull(Load().Save(DatabasePath, Today.AddDays(1), Now.AddDays(1), Now.AddDays(1)));
        Assert.Equal(Today.AddDays(1), Load().ScoredOn.Date);
    }

    [Fact]
    public void A_code_that_passes_to_another_municipality_starts_from_nothing()
    {
        var index = Load();
        index.Survey.Municipalities[0].IpaCode = "c_c514";
        IpaMunicipality Listed(string name, string ipa) => new("071020", name, ipa, "www.comune.altro.it");
        Assert.Empty(ReplacedMunicipalities.Forget(index, [Listed("Cerignola", "new")])); // the same one, with another IndicePA code
        Assert.Empty(ReplacedMunicipalities.Forget(index, [Listed("Cerignola Nuova", "C_C514")])); // or with another name

        index.Survey.Municipalities[0].Name = "Unione dei Monti";
        Assert.Empty(ReplacedMunicipalities.Forget(index, [Listed("Cerignola", "new")])); // or whose survey had taken another body for it
        index.Survey.Municipalities[0].Name = "Cerignola";

        Assert.Equal(["071020 Cerignola is now Altro"], ReplacedMunicipalities.Forget(index, [Listed("Altro", "c_x999")]));
        var m = Assert.Single(index.Repository.Municipalities);
        Assert.Equal(("Altro", "Foggia", "https://www.comune.altro.it/", 0), (m.Info.Name, m.Info.Province.Name, m.Info.Website, m.Datasets.Count));
        Assert.True(index.Changed);
        Assert.Empty(index.Survey.Municipalities);
        Assert.Empty(index.Discoveries.Municipalities);
        Assert.NotNull(index.Save(DatabasePath, Today, Now.AddHours(1), Now.AddHours(1)));
        Assert.Equal("Altro", Assert.Single(Load().Repository.Municipalities).Info.Name);
    }

    [Fact]
    public void What_changed_is_written_down_and_only_that()
    {
        var index = Load();
        var before = index.Changes.Count;
        var later = Now.AddDays(1);
        index.Survey = new SurveyFile { Municipalities = [Survey("halley", later)] };
        index.Discoveries = new DiscoveryFile { Municipalities = [Discovery("2027", later)] };
        index.Links = new StateFile { Urls = { [Budget] = new UrlState { Url = Budget, Outcome = "timeout", FirstSeenAt = Now, LastCheckedAt = later, Sha256 = "aa" } } };
        index.Repository = Fixtures.Repository(Fixtures.Entry(Fixtures.Municipality(), Program("A01", "2027", Budget)));
        index.Changed = true;
        var step = new StepRow(0, "survey", later, later.AddMinutes(9), Due: 5, Done: 3, Failed: 1, LeftAlone: 2);
        index.Save(DatabasePath, Today, later, later, run: 77, finished: false, steps: [step]);

        var saved = Load();
        Assert.Equal(
            ["edition A01 period:2026>", "edition A01 period:>2027", "link A01 outcome:ok>timeout", "record A01 period:2026>2027", "survey  transparency_platform:siscom>halley"],
            saved.Changes.Skip(before).Select(c => $"{c.Entity} {c.DatasetId} {c.Field}:{c.OldValue}>{c.NewValue}").Order(StringComparer.Ordinal));
        Assert.All(saved.Changes.Skip(before), c => Assert.Equal((77, later, "071020"), (c.RunId, c.At, c.IstatCode)));
        Assert.Null(saved.Runs.Single(r => r.Id == 77).FinishedAt);
        Assert.Equal([step with { RunId = 77 }], saved.Steps);

        // The last command of the update closes it, even when it learned nothing; what was written stays.
        Assert.NotNull(saved.Save(DatabasePath, Today, later.AddHours(1), later.AddHours(2), run: 77, finished: true));
        var closed = Load();
        Assert.Equal((later, later.AddHours(2)), (closed.Runs.Single(r => r.Id == 77).StartedAt, closed.Runs.Single(r => r.Id == 77).FinishedAt!.Value));
        Assert.Equal(saved.Changes, closed.Changes);
        Assert.Equal(saved.Steps, closed.Steps);
    }

    [Fact]
    public void The_history_of_a_link_leaves_with_the_link()
    {
        var index = Load();
        index.Links = new StateFile { Urls = { [Budget] = new UrlState { Url = Budget, Outcome = "timeout", FirstSeenAt = Now, LastCheckedAt = Now } } };
        index.Changed = true;
        index.Save(DatabasePath, Today, Now, Now);
        Assert.Contains(Load().Changes, c => c.Url == Budget);

        index = Load();
        index.Discoveries = new DiscoveryFile();
        index.Repository = Fixtures.Repository(Fixtures.Entry(Fixtures.Municipality()));
        index.Changed = true;
        index.Save(DatabasePath, Today, Now, Now);

        Assert.Empty(Load().Links.Urls);
        Assert.DoesNotContain(Load().Changes, c => c.Url is not null);
    }

    [Fact]
    public void A_correction_wins_and_without_it_the_program_takes_care_of_the_record_again()
    {
        var file = Path.Combine(_root, Corrections.Folder, "071020.yaml");
        File.WriteAllText(file, "istat_code: \"071020\"\ndatasets:\n  A01:\n    status: missing\n    curation: { verified_by: \"@someone\", verified_on: 2026-12-22 }\n");
        var index = Load();
        Assert.NotNull(index.Save(DatabasePath, Today, Now, Now)); // a new correction is something learned
        Assert.Equal((DatasetStatus.Missing, "@someone"), (Record().Status, Record().Curation!.VerifiedBy));
        Assert.Contains(Load().Changes, c => (c.Field, c.OldValue, c.NewValue) == ("origin", "program", "person"));

        File.Delete(file);
        Assert.Empty(Load().Repository.Municipalities[0].Datasets);

        // A folder that is not here says nothing: the record of the person stays.
        Directory.Delete(Path.Combine(_root, Corrections.Folder));
        Assert.Equal("@someone", Record().Curation!.VerifiedBy);

        DatasetRecord Record() => Load().Repository.Municipalities[0].Datasets["A01"];
    }

    [Fact]
    public void A_correction_with_a_mistake_stops_the_update()
    {
        File.WriteAllText(Path.Combine(_root, Corrections.Folder, "071020.yaml"), "istat_code: \"071020\"\ndatasets:\n  A01:\n    status: maybe\n");
        var diagnostics = new Diagnostics();

        Assert.Null(IndexData.Load(_root, DatabasePath, diagnostics));
        Assert.True(diagnostics.HasErrors);
    }

    [Fact]
    public void An_excerpt_knows_it_is_one_and_the_corrections_of_the_others_do_not_matter()
    {
        var index = Load();
        index.KeepOnly(istat => istat == "071020");
        var path = Path.Combine(_root, "trial.sqlite");
        index.Save(path, Today, Now, Now);
        File.WriteAllText(Path.Combine(_root, Corrections.Folder, "071024.yaml"), "istat_code: \"071024\"\nmunicipality: { website: null }\n");

        Assert.True(IndexData.Load(_root, path, new Diagnostics())!.Excerpt);
        Assert.Null(IndexData.Load(_root, DatabasePath, new Diagnostics()));
        Assert.Equal(["it is an excerpt, made to try something: only the whole index is published"], DatabaseComparison.Drops(DatabasePath, path));
    }

    [Fact]
    public void The_score_history_has_the_days_a_value_changed_and_the_last_run_of_a_day()
    {
        var history = new ScoreHistory();
        foreach (var (day, value) in new (int, double?)[] { (20, 10), (21, 10), (22, 30), (22, 12.54), (23, null), (21, 99) })
        {
            history.Add(new ScoresFile
            {
                MethodVersion = "0.2", CatalogVersion = "test", GeneratedAt = Now, ReferenceDate = new DateOnly(2026, 12, day),
                Municipalities = [new MunicipalityScore { IstatCode = "071020", Name = "", Province = "", Region = "", SizeClass = "", Datasets = [], PublicationIndex = value }],
            });
        }

        Assert.Equal([("2026-12-20", 10), ("2026-12-22", 12.5), ("2026-12-23", null)], history.Values[("071020", "0.2", "publication_index")]);
    }

    [Fact]
    public void A_second_run_that_goes_back_to_the_value_of_the_day_before_leaves_no_trace()
    {
        var history = new ScoreHistory { Values = { [("071020", "0.2", "coverage_index")] = [("2026-12-20", 10), ("2026-12-21", 20)] } };
        history.Add(new ScoresFile
        {
            MethodVersion = "0.2", CatalogVersion = "test", GeneratedAt = Now, ReferenceDate = new DateOnly(2026, 12, 21),
            Municipalities = [new MunicipalityScore { IstatCode = "071020", Name = "", Province = "", Region = "", SizeClass = "", Datasets = [], CoverageIndex = 10 }],
        });

        Assert.Equal([("2026-12-20", 10)], history.Values[("071020", "0.2", "coverage_index")]);
    }

    [Fact]
    public void Findings_become_records_of_the_program_and_never_replace_those_of_a_person()
    {
        var person = new DatasetRecord { Expected = "A02", Status = DatasetStatus.Published, File = "", Editions = Program("A02", "2024", "https://e.org/24.pdf").Editions, Curation = new Curation("@someone", Today, null) };
        var repository = Fixtures.Repository(Fixtures.Entry(Fixtures.Municipality(), person));
        var discovery = Discovery("2026");
        discovery.Datasets.Add(new DatasetDiscovery { Dataset = "A02", Outcome = "found", SectionUrls = ["https://e.org/s"], Editions = discovery.Datasets[0].Editions });

        var result = DiscoveryApplier.Apply(repository, [discovery, Discovery("2026", istat: "071021")], Sections());

        var records = result.Repository.Municipalities[0].Datasets;
        Assert.Equal((1, 1), (result.Written, result.Kept));
        Assert.Equal(("Comune di Cerignola", DiscoveryApplier.MachineCurator, Budget), (records["A01"].Holder, records["A01"].Curation!.VerifiedBy, records["A01"].Editions[0].Distributions[0].Url));
        Assert.Same(person, records["A02"]);
        Assert.Equal(["071020 Cerignola, A02: 2026 found, the record lists up to 2024"], result.NewerThanReviewed);
        Assert.Equal(["071021 Cerignola: the municipality is not in the index"], result.Skipped);

        // The same findings again write nothing; a reading that finds less is held.
        Assert.Equal((0, 0), DiscoveryApplier.Apply(result.Repository, [discovery], Sections()) is var again ? (again.Written, again.Doubts) : default);
        var held = DiscoveryApplier.Apply(result.Repository, [Discovery("2025")], Sections());
        Assert.Equal((0, "071020 Cerignola, A01: the new reading goes up to 2025, the record lists up to 2026: kept until another reading says the same"), (held.Written, Assert.Single(held.Held)));
    }

    [Theory]
    [InlineData("2025", 24, "found", null, "2025", false)] // the same on another day: it is so
    [InlineData("2025", 1, "found", null, "2026", true)] // too soon: perhaps the same moment
    [InlineData("2026", 24, "found", null, "2026", false)] // it is back: no doubt left
    [InlineData("2025", 24, "section_unreadable", "the section page could not be downloaded: HTTP 503", "2026", true)] // says nothing
    [InlineData("2025", 24, "found", "a page of the section could not be read: HTTP 503", "2026", true)] // nor does half a section
    public void A_record_that_is_held_follows_a_second_reading_that_says_the_same(string period, int hoursLater, string outcome, string? note, string listed, bool inDoubt)
    {
        var start = Fixtures.Repository(Fixtures.Entry(Fixtures.Municipality(), Program("A01", "2026", "https://e.org/26.pdf")));
        var first = DiscoveryApplier.Apply(start, [Discovery("2025")], Sections());
        Assert.Equal((0, 1), (first.Written, first.Doubts));
        Assert.Equal(Now, first.Repository.Municipalities[0].Datasets["A01"].HeldSince);

        var reading = Discovery(period, Now.AddHours(hoursLater));
        reading.Datasets[0].Outcome = outcome;
        reading.Datasets[0].Note = note;
        var record = DiscoveryApplier.Apply(first.Repository, [reading], Sections()).Repository.Municipalities[0].Datasets["A01"];

        Assert.Equal((listed, inDoubt), (record.Editions[0].Period.ToString(), record.HeldSince is not null));
    }

    [Fact]
    public void A_dataset_read_alone_is_in_doubt_from_when_it_was_read()
    {
        var start = Fixtures.Repository(Fixtures.Entry(Fixtures.Municipality(), Program("A01", "2026", "https://e.org/26.pdf")));
        var reading = Discovery("2025", Now.AddDays(-9));
        reading.Datasets[0].ReadAt = Now;

        var held = DiscoveryApplier.Apply(start, [reading], Sections()).Repository;

        Assert.Equal(Now, held.Municipalities[0].Datasets["A01"].HeldSince); // the second reading comes on another day, not in the next update
        Assert.False(DiscoveryApplier.AwaitsSecondReading(held.Municipalities[0], reading, Now.AddHours(2)));
        Assert.True(DiscoveryApplier.AwaitsSecondReading(held.Municipalities[0], reading, Now.AddHours(21)));
    }

    [Fact]
    public void A_year_far_in_the_future_does_not_protect_a_record()
    {
        var start = Fixtures.Repository(Fixtures.Entry(Fixtures.Municipality(), Program("A01", "2094", "https://e.org/x.pdf")));

        var result = DiscoveryApplier.Apply(start, [Discovery("2025")], Sections());

        Assert.Equal((1, "2025"), (result.Written, result.Repository.Municipalities[0].Datasets["A01"].Editions[0].Period.ToString()));
    }

    [Fact]
    public void A_record_in_doubt_is_read_again_the_day_after()
    {
        var entry = DiscoveryApplier.Apply(Fixtures.Repository(Fixtures.Entry(Fixtures.Municipality(), Program("A01", "2026", "https://e.org/26.pdf"))), [Discovery("2025")], Sections()).Repository.Municipalities[0];

        Assert.False(DiscoveryApplier.AwaitsSecondReading(entry, Discovery("2025"), Now.AddHours(2)));
        Assert.True(DiscoveryApplier.AwaitsSecondReading(entry, Discovery("2025"), Now.AddHours(24)));
        Assert.False(DiscoveryApplier.AwaitsSecondReading(entry, Discovery("2025", Now.AddHours(24)), Now.AddHours(25)));
    }

    [Fact]
    public async Task A_surveyed_municipality_the_index_lacks_is_added_with_the_places_the_index_knows()
    {
        SurveyEntry[] entries =
        [
            Survey("siscom"), // already there
            new SurveyEntry { IstatCode = "071021", Name = "Deliceto", Result = "website_unreachable", SurveyedAt = Now, TransparencyUrl = "https://d.example.it/at" },
            new SurveyEntry { IstatCode = "999001", Name = "Nowhere", Result = "website_unreachable", SurveyedAt = Now },
        ];
        var unknown = new List<string>();

        var added = Assert.Single(await DiscoveryApplier.NewMunicipalitiesAsync(
            Fixtures.Repository(Fixtures.Entry(Fixtures.Municipality())), entries,
            _ => Task.FromResult<PopulationFigure?>(new PopulationFigure(12_000, 2026, "ISTAT")), _ => Task.FromResult<Areas?>(null), unknown));

        Assert.Equal(("Deliceto", "Foggia", "Puglia", SizeClass.Medium), (added.Info.Name, added.Info.Province.Name, added.Info.Region.Name, added.Info.SizeClass));
        Assert.Equal((null, "https://d.example.it/at"), (added.Info.Website, added.Info.TransparencySection));
        Assert.Empty(added.Datasets);
        Assert.Equal(["999001 Nowhere"], unknown);
    }

    private IndexData Load()
    {
        var diagnostics = new Diagnostics();
        var index = IndexData.Load(_root, DatabasePath, diagnostics);
        Assert.Empty(diagnostics.Items);
        return index!;
    }

    private static TransparencySections Sections() => new()
    {
        Version = "test",
        Targets = [new SectionTarget { Dataset = "A01", Sections = [SectionPath.Parse("Bilanci")] }, new SectionTarget { Dataset = "A02", Sections = [SectionPath.Parse("Bilanci")] }],
    };

    private static DatasetRecord Program(string id, string period, string url)
    {
        var published = Fixtures.Published(id, null, false, (period, url, "PDF"));
        return new DatasetRecord { Expected = id, Status = published.Status, File = "", Editions = published.Editions, Curation = new Curation(DiscoveryApplier.MachineCurator, Today, null) };
    }

    private static SurveyEntry Survey(string platform, DateTimeOffset? at = null) =>
        new() { IstatCode = "071020", Name = "Cerignola", Result = "known_platform", SurveyedAt = at ?? Now, TransparencyPlatform = platform };

    private static MunicipalityDiscovery Discovery(string period, DateTimeOffset? at = null, string istat = "071020") => new()
    {
        IstatCode = istat,
        Name = "Cerignola",
        Platform = "siscom",
        DiscoveredAt = at ?? Now,
        Datasets =
        [
            new DatasetDiscovery
            {
                Dataset = "A01",
                Outcome = "found",
                SectionUrls = ["https://e.org/s"],
                Editions = [new DiscoveredEdition { Period = period, ItemCount = 1, Items = [new DiscoveredItem { Title = "Bilancio", Documents = [new DiscoveredDocument(Budget, "Bilancio", "PDF")] }] }],
            },
        ],
    };
}
