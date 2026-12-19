using ItalianOpenData.Scoring;

namespace ItalianOpenData.Tests;

public class ScoreWriterTests
{
    private static ScoresFile Scores(DateTimeOffset at, double? index, double? bari = 40) => new()
    {
        MethodVersion = "0.2",
        CatalogVersion = "0.1",
        GeneratedAt = at,
        ReferenceDate = new DateOnly(2026, 12, 17),
        Municipalities =
        [
            new MunicipalityScore { IstatCode = "071006", Name = "Biccari", Province = "Foggia", Region = "Puglia", SizeClass = "small", Directory = "x", Datasets = [], PublicationIndex = index },
            new MunicipalityScore { IstatCode = "072006", Name = "Bari", Province = "Bari", Region = "Puglia", SizeClass = "large", Directory = "y", Datasets = [], PublicationIndex = bari },
        ],
    };

    [Fact]
    public void A_run_that_learned_nothing_keeps_the_file_and_its_time()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var first = new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);
            Assert.True(ScoreWriter.WriteLatest(root, Scores(first, 50)));

            var idle = Scores(first.AddHours(2), 50);
            Assert.False(ScoreWriter.WriteLatest(root, idle));
            Assert.Equal(first, idle.GeneratedAt);
            Assert.Equal(first, ScoreWriter.ReadLatest(root)!.GeneratedAt);

            Assert.True(ScoreWriter.WriteLatest(root, Scores(first.AddHours(4), 60)));
            Assert.Equal(first.AddHours(4), ScoreWriter.ReadLatest(root)!.GeneratedAt);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Writes_one_file_per_province_and_rewrites_only_the_one_that_changed()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var first = new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);
            ScoreWriter.WriteLatest(root, Scores(first, 50));
            var folder = Path.Combine(root, "scores", "latest");
            Assert.Equal(["071.json", "072.json"], Directory.GetFiles(folder).Select(Path.GetFileName).Order());

            var bari = File.ReadAllText(Path.Combine(folder, "072.json"));
            Assert.True(ScoreWriter.WriteLatest(root, Scores(first.AddHours(2), 60)));
            Assert.Equal(bari, File.ReadAllText(Path.Combine(folder, "072.json"))); // only Foggia's changed

            var read = ScoreWriter.ReadLatest(root)!;
            Assert.Equal(first.AddHours(2), read.GeneratedAt);
            Assert.Equal([60.0, 40.0], read.Municipalities.Select(m => m.PublicationIndex!.Value));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Reads_the_old_single_file_and_replaces_it_at_the_first_write()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var first = new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);
            var legacy = Path.Combine(root, "scores", "latest.json");
            Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
            File.WriteAllText(legacy, System.Text.Json.JsonSerializer.Serialize(Scores(first, 50), ItalianOpenData.Util.AppJsonContext.Default.ScoresFile));

            Assert.Equal(2, ScoreWriter.ReadLatest(root)!.Municipalities.Count);
            Assert.True(ScoreWriter.WriteLatest(root, Scores(first.AddHours(2), 50)));
            Assert.False(File.Exists(legacy));
            Assert.Equal(2, ScoreWriter.ReadLatest(root)!.Municipalities.Count);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Splits_the_old_history_into_one_file_per_day()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var legacy = Path.Combine(root, "scores", "history.csv");
            Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
            File.WriteAllText(legacy, "date,istat_code,method_version,metric,value\n2026-12-15,071006,0.2,publication_index,30.0\n2026-12-16,071006,0.2,publication_index,40.0\n");

            ScoreWriter.AppendHistory(root, Scores(new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.Zero), 50));

            Assert.False(File.Exists(legacy));
            Assert.Equal(["2026-12-15.csv", "2026-12-16.csv", "2026-12-17.csv"], ScoreWriter.HistoryFiles(root).Select(Path.GetFileName));
            Assert.Contains("071006,0.2,publication_index,50.0", File.ReadAllText(ScoreWriter.HistoryFile(root, "2026-12-17")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Link_state_round_trips_through_its_parts()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var path = Path.Combine(root, "state", "latest.json");
            var state = new ItalianOpenData.Checks.StateFile { UpdatedAt = new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.Zero) };
            foreach (var n in Enumerable.Range(0, 100))
            {
                state.Urls[$"https://e.org/{n}.csv"] = new ItalianOpenData.Checks.UrlState { Url = $"https://e.org/{n}.csv", Outcome = "ok" };
            }

            state.Save(path);
            Assert.Equal(16, Directory.GetFiles(Path.Combine(root, "state", "latest")).Length);
            var read = ItalianOpenData.Checks.StateFile.Load(path);
            Assert.Equal(state.Urls.Keys, read.Urls.Keys);
            Assert.Equal(state.UpdatedAt, read.UpdatedAt);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
