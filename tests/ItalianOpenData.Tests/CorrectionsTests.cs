using ItalianOpenData.Discovery;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

public sealed class CorrectionsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private const string Signed = """
            curation:
              verified_by: "@someone"
              verified_on: 2026-12-23
        """;

    private (MunicipalityEntry Entry, Diagnostics Diagnostics) Apply(string yaml, string file = "071020.yaml")
    {
        Directory.CreateDirectory(Path.Combine(_root, Corrections.Folder));
        File.WriteAllText(Path.Combine(_root, Corrections.Folder, file), yaml);
        var found = Fixtures.Published("A02", null, false, ("2024", "https://e.org/found.pdf", "PDF"));
        var other = Fixtures.Published("A07", null, false, ("2026-Q1", "https://e.org/other.pdf", "PDF"));
        var diagnostics = new Diagnostics();
        var corrected = Corrections.Apply(_root, Fixtures.Catalog(), [Fixtures.Entry(Fixtures.Municipality(), found, other)], diagnostics);
        return (Assert.Single(corrected), diagnostics);
    }

    [Fact]
    public void A_correction_replaces_the_whole_record_and_only_that()
    {
        var (entry, diagnostics) = Apply($"""
            istat_code: "071020"
            datasets:
              A02:
                status: missing
            {Signed}
            """);

        Assert.Empty(diagnostics.Items);
        var record = entry.Datasets["A02"];
        Assert.Equal((DatasetStatus.Missing, "@someone", 0), (record.Status, record.Curation!.VerifiedBy, record.Editions.Count));
        Assert.Equal("corrections/071020.yaml A02", record.File);
        Assert.False(DiscoveryApplier.MayReplace(record)); // the next reading leaves it alone
        Assert.Equal(DatasetStatus.Published, entry.Datasets["A07"].Status);
    }

    [Theory]
    [InlineData("website: https://www.giusto.it/", "https://www.giusto.it/")]
    [InlineData("website: null", null)]
    [InlineData("transparency_section: https://www.giusto.it/at", null)]
    public void The_survey_opens_the_website_people_have_corrected(string field, string? expected)
    {
        Apply($"istat_code: \"071020\"\nmunicipality:\n  {field}\n");

        Assert.Equal(expected, Corrections.Websites(_root).GetValueOrDefault("071020"));
        Assert.Empty(Corrections.Websites(Path.Combine(_root, "nowhere")));
    }

    [Fact]
    public void Only_the_fields_named_change_and_null_empties_one()
    {
        var before = Fixtures.Municipality();

        var (entry, diagnostics) = Apply("""
            istat_code: "071020"
            municipality:
              website: null
              open_data_portal: https://dati.example.it
              services:
                urban_public_transport: false
            """);

        Assert.Empty(diagnostics.Items);
        Assert.Null(entry.Info.Website);
        Assert.Equal("https://dati.example.it", entry.Info.OpenDataPortal);
        Assert.False(entry.Info.Services["urban_public_transport"]);
        Assert.Equal((before.Name, before.SizeClass, before.TransparencySection), (entry.Info.Name, entry.Info.SizeClass, entry.Info.TransparencySection));
    }

    [Theory]
    [InlineData("071021.yaml", "istat_code: \"071020\"", "go in corrections/071020.yaml")]
    [InlineData("999999.yaml", "istat_code: \"999999\"", "no municipality with ISTAT code 999999")]
    [InlineData("071020.yaml", "istat_code: \"071020\"\ndataset: {}", "unknown field 'dataset'")]
    [InlineData("071020.yaml", "istat_code: \"071020\"\ndatasets:\n  Z99: { status: missing, curation: { verified_by: x, verified_on: 2026-12-23 } }", "'Z99' is not in the catalog")]
    [InlineData("071020.yaml", "istat_code: \"071020\"\ndatasets:\n  A02: { status: missing }", "a correction needs who checked it and when")]
    [InlineData("071020.yaml", "istat_code: \"071020\"\ndatasets:\n  A02: { status: missing, curation: { verified_by: iod-discover, verified_on: 2026-12-23 } }", "a correction needs who checked it and when")]
    public void Mistakes_are_reported_and_change_nothing(string file, string yaml, string message)
    {
        var (entry, diagnostics) = Apply(yaml, file);

        Assert.Contains(diagnostics.Items, d => d.Severity == Severity.Error && d.Message.Contains(message, StringComparison.Ordinal));
        Assert.Equal(DatasetStatus.Published, entry.Datasets["A02"].Status);
    }

    [Fact]
    public void They_can_be_checked_without_the_database()
    {
        Directory.CreateDirectory(Path.Combine(_root, Corrections.Folder));
        File.WriteAllText(Path.Combine(_root, Corrections.Folder, "071020.yaml"), $"istat_code: \"071020\"\ndatasets:\n  A02:\n    status: missing\n{Signed}");
        var diagnostics = new Diagnostics();

        Assert.Equal((1, 1), Corrections.Check(_root, Fixtures.Catalog(), diagnostics));
        Assert.Empty(diagnostics.Items);

        File.WriteAllText(Path.Combine(_root, Corrections.Folder, "071021.yaml"), "istat_code: \"071021\"\ndatasets:\n  A02: { status: missing }");
        Corrections.Check(_root, Fixtures.Catalog(), diagnostics);
        Assert.Contains("a correction needs who checked it and when", Assert.Single(diagnostics.Items).Message, StringComparison.Ordinal);
    }
}
