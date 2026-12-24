using ItalianOpenData.Site;

namespace ItalianOpenData.Tests;

public class ReadmeStatsTests
{
    private static Aggregates Sample() => new()
    {
        MethodVersion = "0.1",
        CatalogVersion = "0.1",
        GeneratedAt = new DateTimeOffset(2026, 12, 16, 3, 17, 0, TimeSpan.Zero),
        ReferenceDate = new DateOnly(2026, 12, 16),
        Municipalities = 2,
        DatasetsInCatalog = 10,
        ToVerify = 5,
        Published = 9,
        Missing = 5,
        NotApplicable = 1,
        LinksTotal = 8,
        LinksWorking = 6,
        FormatClasses = new(StringComparer.Ordinal) { ["machine_readable"] = 2, ["document"] = 4 },
        MunicipalityScores =
        [
            new MunicipalitySummary("071054", "Stornara", "071", "small", 22.7, 47.4, 70, 4, 4),
            new MunicipalitySummary("071024", "Foggia", "071", "large", 61.5, 75, 66.7, 2, 4),
        ],
    };

    [Fact]
    public void Replaces_only_the_text_between_the_markers()
    {
        const string readme = "# Title\n\nintro\n<!-- iod:stats:start -->\nold\n<!-- iod:stats:end -->\n\n## Next\n";
        var result = ReadmeStats.Replace(readme, "new\n");
        Assert.Equal("# Title\n\nintro\n<!-- iod:stats:start -->\nnew\n<!-- iod:stats:end -->\n\n## Next\n", result);
        Assert.Equal(result, ReadmeStats.Replace(result!, "new\n"));
    }

    [Fact]
    public void Leaves_files_without_markers_alone()
    {
        Assert.Null(ReadmeStats.Replace("# Title\n", "x"));
        Assert.Null(ReadmeStats.Replace("<!-- iod:stats:end --> <!-- iod:stats:start -->", "x"));
    }

    [Theory]
    [InlineData("italian-open-data/italian-open-data", "https://italian-open-data.github.io/italian-open-data/")]
    [InlineData("SomeOrg/SomeOrg.github.io", "https://someorg.github.io/")]
    [InlineData(null, null)]
    [InlineData("nonsense", null)]
    public void Derives_the_pages_address_from_the_repository(string? repository, string? expected)
    {
        Assert.Equal(expected, ReadmeStats.PagesUrl(repository));
    }

    [Fact]
    public void Writes_figures_in_english_with_the_site_link()
    {
        var block = ReadmeStats.Block(Sample(), null, "https://example.github.io/iod/", "en");
        Assert.Contains("| Datasets researched | **15** of 20 (75 %) |", block, StringComparison.Ordinal);
        Assert.Contains("| Links checked | 8, working **75 %** |", block, StringComparison.Ordinal);
        Assert.Contains("**33.3 %**", block, StringComparison.Ordinal);
        Assert.Contains("(https://example.github.io/iod/)", block, StringComparison.Ordinal);
        Assert.Contains("(https://example.github.io/iod/municipalities/)", block, StringComparison.Ordinal);
        Assert.DoesNotContain("Foggia", block, StringComparison.Ordinal); // only aggregates: thousands of rows nobody can read
    }

    [Fact]
    public void Writes_figures_in_italian_with_decimal_comma()
    {
        var block = ReadmeStats.Block(Sample(), null, null, "it");
        Assert.Contains("**33,3 %**", block, StringComparison.Ordinal);
        Assert.Contains("site/it/index.html", block, StringComparison.Ordinal);
        Assert.Contains("(site/it/municipalities/)", block, StringComparison.Ordinal);
        Assert.DoesNotContain("rankings", block, StringComparison.Ordinal); // set aside, with the scores
    }
}
