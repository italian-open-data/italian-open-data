using ItalianOpenData.Checks;
using ItalianOpenData.Database;
using ItalianOpenData.Discovery;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.Scoring;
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

        var result = Build(Sources([template, noted, program]));

        Assert.Equal(2, result.Rows["record"]);
        Assert.Equal(
            ["A01|program|published|", "B01|person|to_verify|@someone"],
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
        var log = Write("observations.csv", string.Join(',', ObservationLog.Header) + "\n"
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

    [Fact]
    public void The_csv_files_quote_what_needs_it()
    {
        Build(Sources([], discoveries: [Discovery(Item("Bilancio, \"previsione\" 2026", Budget))]));

        var rows = DatabaseExport.Write(DatabasePath, _folder);

        Assert.Equal(1, rows["documents.csv"]);
        Assert.Equal(1, rows["municipalities.csv"]);
        var lines = File.ReadAllLines(Path.Combine(_folder, "documents.csv"));
        Assert.StartsWith("istat_code,municipality,dataset_id,period,title", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("071020,Cerignola,A01,2026,\"Bilancio, \"\"previsione\"\" 2026\"", lines[1], StringComparison.Ordinal);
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
