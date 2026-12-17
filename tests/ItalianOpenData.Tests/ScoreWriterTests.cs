using ItalianOpenData.Scoring;

namespace ItalianOpenData.Tests;

public class ScoreWriterTests
{
    private static ScoresFile Scores(DateTimeOffset at, double? index) => new()
    {
        MethodVersion = "0.2",
        CatalogVersion = "0.1",
        GeneratedAt = at,
        ReferenceDate = new DateOnly(2026, 12, 17),
        Municipalities = [new MunicipalityScore { IstatCode = "071006", Name = "Biccari", Province = "Foggia", Region = "Puglia", SizeClass = "small", Directory = "x", Datasets = [], PublicationIndex = index }],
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
}
