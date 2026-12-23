using ItalianOpenData.Checks;
using ItalianOpenData.Database;
using ItalianOpenData.Discovery;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.Scoring;
using ItalianOpenData.Site;
using ItalianOpenData.Survey;
using Microsoft.Data.Sqlite;

namespace ItalianOpenData.Tests;

public sealed class DatabaseTests : IDisposable
{
    private const string Budget = "https://example.it/bilancio-2026.pdf";
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 18, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;

    private string DatabasePath => Path.Combine(_folder, DatabaseBuilder.FileName);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Templates_have_no_row_and_records_say_who_wrote_them()
    {
        var template = Fixtures.WithStatus("C01", DatasetStatus.ToVerify);
        var noted = Record("B01", DatasetStatus.ToVerify, new Curation("@someone", new DateOnly(2026, 12, 16), "the page does not open"));
        var program = Record("A01", DatasetStatus.Published, new Curation(DiscoveryApplier.MachineCurator, new DateOnly(2026, 12, 20), null));

        var unsigned = Record("A02", DatasetStatus.Missing, new Curation(null, null, null));

        var result = Build(Sources([template, noted, program, unsigned]));

        Assert.Equal(3, result.Rows["record"]);
        Assert.Equal(
            ["A01|program|published|", "A02|person|missing|", "B01|person|to_verify|@someone"],
            Query("SELECT dataset_id, origin, status, verified_by FROM record ORDER BY dataset_id"));
    }

    [Fact]
    public void An_address_is_written_once_and_found_by_its_hash()
    {
        var record = Fixtures.Published("A01", null, false, ("2026", Budget, "PDF"), ("2025", "https://example.it/2025.pdf", "PDF"));

        var result = Build(Sources([record], discoveries: [Discovery(Item("Bilancio 2026", Budget))]));

        Assert.Equal(2, result.Rows["url"]);
        Assert.Equal([Budget], Query($"SELECT url FROM url WHERE hash = {UrlTable.Hash(Budget)}"));
        Assert.Equal(["2025|https://example.it/2025.pdf", $"2026|{Budget}"], Query("SELECT period, url FROM record_file JOIN url ON url.id = url_id ORDER BY period"));
    }

    [Fact]
    public void The_hash_is_the_one_the_documentation_promises()
    {
        // Python: struct.unpack(">q", hashlib.sha256(b"https://example.it/").digest()[:8])
        Assert.Equal(3488161595343492953L, UrlTable.Hash("https://example.it/"));
    }

    [Fact]
    public void Publications_keep_their_files_and_those_without_a_period()
    {
        var discovery = Discovery(Item("Bilancio 2026", Budget));
        discovery.Datasets[0].WithoutPeriod.Add("Bilancio");

        Build(Sources([], discoveries: [discovery]));

        Assert.Equal(["|Bilancio||", $"2026|Bilancio 2026|{Budget}|PDF"], Query(
            "SELECT period, title, url, format FROM publication LEFT JOIN document ON publication_id = publication.id LEFT JOIN url ON url.id = url_id ORDER BY publication.id"));
    }

    [Fact]
    public void Only_changes_of_a_link_become_history()
    {
        var log = Write("observations.csv", "checked_at,istat_code,expected_id,period,url,outcome,problem,http_status,detected_format,bytes,sha256,content_changed,last_modified,etag,catalog_version" + "\n"
            + Observation("2026-12-18T00:00:00Z", Budget, "ok", "aa")
            + Observation("2026-12-19T00:00:00Z", Budget, "not_modified", "")   // the same content
            + Observation("2026-12-20T00:00:00Z", Budget, "ok", "bb")          // new content
            + Observation("2026-12-21T00:00:00Z", Budget, "timeout", "")
            + Observation("2026-12-22T00:00:00Z", Budget, "ok", "bb")          // back, unchanged
            + Observation("2026-12-22T00:00:00Z", "https://example.it/dropped.pdf", "ok", "cc")
            + Observation("2026-12-22T01:00:00Z", "https://example.it/dropped.pdf", "timeout", ""));

        Build(Sources([Fixtures.Published("A01", null, false, ("2026", Budget, "PDF"))], observations: [log]));

        Assert.Equal(
            ["2026-12-20T00:00:00Z|sha256|aa|bb", "2026-12-21T00:00:00Z|outcome|ok|timeout", "2026-12-22T00:00:00Z|outcome|timeout|ok"],
            Query("SELECT at, field, old_value, new_value FROM change ORDER BY id"));
        Assert.Empty(Query("SELECT url FROM url WHERE url LIKE '%dropped%'"));
    }

    [Fact]
    public void The_score_history_has_a_row_only_when_a_value_changes()
    {
        const string Header = "date,istat_code,method_version,metric,value\n";
        string[] days =
        [
            Write("2026-12-20.csv", Header + "2026-12-20,071020,0.2,publication_index,10.0\n2026-12-20,071020,0.2,coverage_index,5.0\n"),
            Write("2026-12-21.csv", Header + "2026-12-21,071020,0.2,publication_index,10.0\n2026-12-21,071020,0.2,coverage_index,7.5\n"),
            Write("2026-12-22.csv", Header + "2026-12-22,071020,0.2,coverage_index,7.5\n"), // publication_index is no longer assessed
        ];

        Build(Sources([], history: days));

        Assert.Equal(
            ["coverage_index|2026-12-20|5", "coverage_index|2026-12-21|7.5", "publication_index|2026-12-20|10", "publication_index|2026-12-22|"],
            Query("SELECT metric, date, value FROM score_history ORDER BY metric, date"));
    }

    [Fact]
    public void What_the_database_leaves_out_is_said()
    {
        var links = Fixtures.State(("https://example.it/old.pdf", "ok", "PDF"));
        links.Urls["https://example.it/old.pdf"].Sha256 = null;
        var stranger = Discovery();
        stranger.IstatCode = "001001";

        var result = Build(Sources([], discoveries: [stranger], links: links));

        Assert.Equal(["1 discoveries of municipalities without a folder", "1 links that no record or discovery lists any more"], result.LeftOut);
        Assert.Empty(Query("SELECT url_id FROM link"));
    }

    [Fact]
    public void A_failure_leaves_the_previous_database_as_it_was()
    {
        Build(Sources([Record("A01", DatasetStatus.Missing, null)]));

        // Z99 is not in the catalog: the record points to a dataset that does not exist.
        var error = Assert.Throws<InvalidDataException>(() => Build(Sources([Record("Z99", DatasetStatus.Missing, null)])));

        Assert.Contains("record points to a missing dataset", error.Message, StringComparison.Ordinal);
        Assert.Equal(["A01"], Query("SELECT dataset_id FROM record"));
        Assert.Equal([DatabasePath], Directory.GetFiles(_folder));
    }

    [Fact]
    public void Says_its_version_and_where_it_comes_from()
    {
        Build(Sources([]));

        Assert.Equal([DatabaseBuilder.SchemaVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)], Query("PRAGMA user_version"));
        Assert.Equal(["2026-12-22T18:00:00Z", "abc123"], Query("SELECT value FROM meta WHERE key IN ('built_at', 'source_commit') ORDER BY key"));
    }

    [Theory]
    [InlineData("UPDATE document SET name = 'altro'", "discovery 071020: datasets[0].editions[0].items[0].documents[0].name is \"Bilancio 2026\", but \"altro\" in the database")]
    [InlineData("DELETE FROM document", "discovery 071020: datasets[0].editions[0].items[0].documents is 1 items, but 0 items in the database")]
    [InlineData("UPDATE edition SET position = 1 - position", "discovery 071020: datasets[0].editions[0].period is \"2026\", but \"2025\" in the database")]
    [InlineData("UPDATE municipality SET name = 'Altro'", "municipality 071020: name is \"Cerignola\", but \"Altro\" in the database")]
    [InlineData("UPDATE municipality_score SET links_total = 9", "municipality score 071020: links_total is 1, but 9 in the database")]
    [InlineData("UPDATE score SET status = 'missing' WHERE dataset_id = 'A01'", "score 071020 A01: status is \"published\", but \"missing\" in the database")]
    [InlineData("UPDATE survey SET website_dns = NULL", "survey 071020: website_dns is [], but absent in the database")]
    [InlineData("UPDATE record_file SET status = 'missing'", "score computed from the database, 071020: ")]
    [InlineData("DELETE FROM score_history", "score history 071020 2026-12-20: coverage_index is 10, but absent in the database")]
    [InlineData("DELETE FROM record", "record 071020 A01: missing from the database")]
    [InlineData("UPDATE meta SET value = '2020-01-01T00:00:00Z' WHERE key = 'discoveries_updated_at'", "discoveries: updated_at is ")]
    public void What_the_database_does_not_hold_as_it_was_given_is_found(string change, string expected)
    {
        var discovery = Discovery(Item("Bilancio 2026", Budget));
        discovery.Datasets[0].Editions.Add(new DiscoveredEdition { Period = "2025", ItemCount = 1, Items = [Item("Bilancio 2025", "https://example.it/2025.pdf")] });
        var history = Write("2026.csv", "date,istat_code,method_version,metric,value\n2026-12-20,071020,0.2,coverage_index,10\n");
        var sources = Sources([Fixtures.Published("A01", null, false, ("2026", Budget, "PDF"))], discoveries: [discovery], history: [history]);
        sources.Survey.Municipalities[0].WebsiteDns = [];
        sources.Scores.Municipalities.AddRange(Scorer.Score(sources.Repository, sources.Links, sources.Scores.ReferenceDate, Now).Municipalities);
        Build(sources);
        Assert.Empty(DatabaseVerifier.Differences(DatabasePath, sources));

        using (var connection = DatabaseBuilder.Open(DatabasePath, SqliteOpenMode.ReadWrite))
        using (var command = new SqliteCommand(change, connection))
        {
            command.ExecuteNonQuery();
        }

        Assert.Contains(DatabaseVerifier.Differences(DatabasePath, sources), d => d.StartsWith(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void The_site_from_the_database_has_the_scores_the_links_and_the_address_of_the_folder()
    {
        var history = Write("2026.csv", "date,istat_code,method_version,metric,value\n2026-12-20,071020,0.2,publication_index,10\n2026-12-21,071020,0.2,publication_index,10\n2026-12-22,071020,0.2,publication_index,12.5\n");
        var sources = Sources([Fixtures.Published("A01", null, false, ("2026", Budget, "PDF"))], links: Fixtures.State((Budget, "ok", "PDF-TEXT")), history: [history]);
        sources.Links.Urls[Budget].Sha256 = null;
        Build(sources);

        var site = SiteSources.FromIndex(IndexData.Load(CatalogAlone(), DatabasePath, new Yaml.Diagnostics())!);

        var score = Assert.Single(site.Scores.Municipalities);
        Assert.Equal((new DateOnly(2026, 12, 22), Now), (site.Scores.ReferenceDate, site.Scores.GeneratedAt));
        Assert.Equal((1, 1), (score.LinksTotal, score.LinksWorking));
        Assert.Equal("territories/16-puglia/071-foggia/071020-cerignola", score.Directory);
        Assert.Equal([10, 12.5], site.History().Select(p => p.Value));
        Assert.Equal([Budget], DatabaseBuilder.ListedUrls(site.Repository!, site.Discoveries));
    }

    [Fact]
    public void A_database_of_another_version_is_not_read()
    {
        Build(Sources([]));
        using (var connection = DatabaseBuilder.Open(DatabasePath, SqliteOpenMode.ReadWrite))
        using (var command = new SqliteCommand("PRAGMA user_version = 99", connection))
        {
            command.ExecuteNonQuery();
        }

        Assert.Contains("schema version 99", Assert.Throws<InvalidDataException>(() => DatabaseReader.Open(DatabasePath)).Message, StringComparison.Ordinal);
    }

    /// <summary>A folder with the catalog of the repository and nothing else.</summary>
    private string CatalogAlone()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "catalog"));
        File.Copy(Path.Combine(RepoPaths.FindRoot(AppContext.BaseDirectory)!, RepoPaths.CatalogFile), Path.Combine(_folder, RepoPaths.CatalogFile));
        return _folder;
    }

    [Fact]
    public void A_version_with_the_same_data_or_a_little_less_can_be_published()
    {
        Assert.Empty(Drops(before: 100, after: 100));
        Assert.Empty(Drops(before: 100, after: 95));
    }

    [Fact]
    public void A_version_that_lost_too_much_cannot()
    {
        var drop = Assert.Single(Drops(before: 100, after: 94));

        Assert.Equal("document fell from 100 rows to 94 (6.0% fewer; at most 5% is allowed)", drop);
    }

    [Fact]
    public void A_missing_municipality_stops_the_publication()
    {
        Build(Sources([]));
        var previous = Path.Combine(_folder, "previous.sqlite");
        File.Copy(DatabasePath, previous);
        using (var connection = DatabaseBuilder.Open(previous, SqliteOpenMode.ReadWrite))
        using (var command = new SqliteCommand("INSERT INTO municipality (istat_code, province_code, name, size_class) VALUES ('071999', '071', 'X', 'small')", connection))
        {
            command.ExecuteNonQuery();
        }

        Assert.Equal(["1 municipalities are missing: 071999"], DatabaseComparison.Drops(previous, DatabasePath));
        Assert.Empty(DatabaseComparison.Drops(DatabasePath, previous)); // a new one is no problem
    }

    [Fact]
    public void Two_versions_of_the_schema_are_left_to_a_person()
    {
        Build(Sources([]));
        var previous = Path.Combine(_folder, "previous.sqlite");
        File.Copy(DatabasePath, previous);
        using (var connection = DatabaseBuilder.Open(previous, SqliteOpenMode.ReadWrite))
        using (var command = new SqliteCommand("DROP TABLE document; PRAGMA user_version = 99", connection))
        {
            command.ExecuteNonQuery();
        }

        Assert.StartsWith("the schema went from version 99 to 1", Assert.Single(DatabaseComparison.Drops(previous, DatabasePath)), StringComparison.Ordinal);
    }

    private IReadOnlyList<string> Drops(int before, int after)
    {
        var previous = Path.Combine(_folder, "previous.sqlite");
        DatabaseBuilder.Build(Sources([], discoveries: [Discovery(Items(before))]), previous, Now);
        Build(Sources([], discoveries: [Discovery(Items(after))]));
        return DatabaseComparison.Drops(previous, DatabasePath);

        static DiscoveredItem[] Items(int count) => Enumerable.Range(1, count).Select(i => Item($"Bilancio {i}", $"https://example.it/{i}.pdf")).ToArray();
    }

    private DatabaseResult Build(DatabaseSources sources) => DatabaseBuilder.Build(sources, DatabasePath, Now);

    private static DatabaseSources Sources(
        DatasetRecord[] records,
        MunicipalityDiscovery[]? discoveries = null,
        StateFile? links = null,
        string[]? history = null,
        string[]? observations = null)
    {
        var repository = Fixtures.Repository(Fixtures.Entry(Fixtures.Municipality(), records));
        return new DatabaseSources
        {
            Repository = repository,
            Survey = new SurveyFile { Municipalities = [new SurveyEntry { IstatCode = "071020", Name = "Cerignola", Result = "known_platform", SurveyedAt = Now }] },
            Discoveries = new DiscoveryFile { Municipalities = [.. discoveries ?? []] },
            Links = links ?? new StateFile(),
            Scores = new ScoresFile { MethodVersion = "0.2", CatalogVersion = "test", GeneratedAt = Now, ReferenceDate = new DateOnly(2026, 12, 22), Municipalities = [] },
            ScoreHistoryFiles = history ?? [],
            ObservationFiles = observations ?? [],
            SourceCommit = "abc123",
        };
    }

    private static DatasetRecord Record(string id, DatasetStatus status, Curation? curation) => new()
    {
        Expected = id,
        Status = status,
        Curation = curation,
        File = $"territories/16-puglia/071-foggia/071020-cerignola/datasets/{id}-x.yaml",
    };

    private static MunicipalityDiscovery Discovery(params DiscoveredItem[] items) => new()
    {
        IstatCode = "071020",
        Name = "Cerignola",
        Platform = "siscom",
        DiscoveredAt = Now,
        Datasets =
        [
            new DatasetDiscovery
            {
                Dataset = "A01",
                Outcome = "found",
                Editions = items.Length == 0 ? [] : [new DiscoveredEdition { Period = "2026", ItemCount = items.Length, Items = [.. items] }],
            },
        ],
    };

    private static DiscoveredItem Item(string title, string url) => new() { Title = title, Documents = [new DiscoveredDocument(url, title, "PDF")] };

    private static string Observation(string at, string url, string outcome, string sha256) =>
        $"{at},071020,A01,2026,{url},{outcome},,,,,{sha256},,,,test\n";

    private string Write(string name, string text)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_folder, "source")).FullName;
        File.WriteAllText(Path.Combine(folder, name), text);
        return Path.Combine(folder, name);
    }

    /// <summary>The rows, their columns joined by "|" (null as nothing).</summary>
    private List<string> Query(string sql)
    {
        using var connection = DatabaseBuilder.Open(DatabasePath);
        using var command = new SqliteCommand(sql, connection);
        using var reader = command.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read())
        {
            rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount)
                .Select(i => reader.IsDBNull(i) ? "" : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
        }

        return rows;
    }
}
