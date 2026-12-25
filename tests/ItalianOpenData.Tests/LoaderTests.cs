using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

public class LoaderTests
{
    private const string File = "corrections/071020.yaml";

    private static (DatasetRecord? Record, Diagnostics Diagnostics) Parse(string yaml, string id = "A02")
    {
        var diagnostics = new Diagnostics();
        var map = YamlMap.Parse(new StringReader(yaml), File, diagnostics);
        var record = map is null ? null : RepositoryLoader.ParseDataset(map, File, Fixtures.Municipality(), Fixtures.Catalog(), id);
        return (record, diagnostics);
    }

    [Fact]
    public void Parses_a_complete_record()
    {
        var (record, diagnostics) = Parse("""
            status: published
            holder: Comune di Cerignola
            landing_page: https://example.org/bilanci
            license: CC-BY-4.0
            documented: true
            editions:
              - period: "2024"
                distributions:
                  - url: https://example.org/rendiconto-2024.csv
                    declared_format: CSV
              - period: "2025"
                status: missing
            curation:
              verified_by: "@someone"
              verified_on: 2026-12-20
            """);

        Assert.Empty(diagnostics.Items);
        Assert.NotNull(record);
        Assert.Equal(DatasetStatus.Published, record.Status);
        Assert.Equal(2, record.Editions.Count);
        Assert.Equal(DatasetStatus.Missing, record.Editions[1].Status);
        Assert.Equal(new DateOnly(2026, 12, 20), record.Curation?.VerifiedOn);
    }

    [Fact]
    public void Reports_unknown_fields_with_their_position()
    {
        var (_, diagnostics) = Parse("status: missing\nlicence: CC-BY-4.0\n");
        var error = Assert.Single(diagnostics.Items);
        Assert.Equal(Severity.Error, error.Severity);
        Assert.Equal(2, error.Line);
        Assert.Contains("unknown field 'licence'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rejects_invalid_enum_values()
    {
        var (_, diagnostics) = Parse("status: done\n");
        Assert.Contains(diagnostics.Items, d => d.Message.Contains("allowed: published, missing, not_applicable, to_verify", StringComparison.Ordinal));
    }

    [Fact]
    public void Period_kind_must_match_the_frequency()
    {
        var (_, diagnostics) = Parse("""
            status: published
            editions:
              - period: "2024-Q1"
                distributions:
                  - url: https://example.org/x.csv
            """);
        Assert.Contains(diagnostics.Items, d => d.Severity == Severity.Error && d.Message.Contains("periods must be of kind 'year'", StringComparison.Ordinal));
    }

    [Fact]
    public void Published_needs_a_link()
    {
        var (_, diagnostics) = Parse("status: published\neditions: []\n");
        Assert.Contains(diagnostics.Items, d => d.Severity == Severity.Error && d.Message.Contains("at least one edition", StringComparison.Ordinal));
    }

    [Fact]
    public void The_dataset_must_be_in_the_catalog()
    {
        var (_, diagnostics) = Parse("status: to_verify\n", "Z99");
        Assert.Contains(diagnostics.Items, d => d.Message.Contains("'Z99' is not in the catalog", StringComparison.Ordinal));
    }

    [Fact]
    public void Urls_must_be_http()
    {
        var (_, diagnostics) = Parse("""
            status: published
            editions:
              - period: "2024"
                distributions:
                  - url: ftp://example.org/x.csv
            """);
        Assert.Contains(diagnostics.Items, d => d.Message.Contains("is not a valid http(s) URL", StringComparison.Ordinal));
    }

    [Fact]
    public void Yaml_syntax_errors_are_reported_not_thrown()
    {
        var (record, diagnostics) = Parse("status: [unclosed\n");
        Assert.Null(record);
        Assert.True(diagnostics.HasErrors);
    }

    [Fact]
    public void The_real_catalog_and_corrections_have_no_errors()
    {
        var root = RepoPaths.FindRoot(AppContext.BaseDirectory);
        Assert.NotNull(root);
        var diagnostics = new Diagnostics();
        var catalog = RepositoryLoader.LoadCatalog(root, diagnostics);
        Assert.NotNull(catalog);
        Corrections.Check(root, catalog, diagnostics);
        Assert.DoesNotContain(diagnostics.Items, d => d.Severity == Severity.Error);
        Assert.Equal(58, catalog.Datasets.Count);
    }
}
