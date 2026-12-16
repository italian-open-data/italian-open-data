using ItalianOpenData.Checks;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;

namespace ItalianOpenData.Tests;

/// <summary>A small catalog and municipality, built in memory, for scorer and checker tests.</summary>
internal static class Fixtures
{
    public static Catalog Catalog() => new()
    {
        Version = "test",
        Categories =
        [
            new CatalogCategory { Id = "A", Name = "Mandatory", CountsForPublicationIndex = true },
            new CatalogCategory { Id = "B", Name = "Service", CountsForPublicationIndex = true },
            new CatalogCategory { Id = "C", Name = "Others", CountsForPublicationIndex = false },
        ],
        Datasets =
        [
            new ExpectedDataset { Id = "A01", Category = "A", Title = "Budget forecast", Frequency = Frequency.Annual, DueAfterMonths = 4, Priority = Priority.High, Holder = Holder.Municipality, PreferredFormats = ["CSV"] },
            new ExpectedDataset { Id = "A02", Category = "A", Title = "Annual financial statement", Frequency = Frequency.Annual, DueAfterMonths = 17, Priority = Priority.High, Holder = Holder.Municipality, PreferredFormats = ["CSV"] },
            new ExpectedDataset { Id = "A07", Category = "A", Title = "Absence rates", Frequency = Frequency.Quarterly, DueAfterMonths = 5, Priority = Priority.Low, Holder = Holder.Municipality, PreferredFormats = ["CSV"] },
            new ExpectedDataset { Id = "B01", Category = "B", Title = "Timetables", Frequency = Frequency.Current, Priority = Priority.High, Holder = Holder.Municipality, AppliesWhen = "urban_public_transport", PreferredFormats = ["GTFS"] },
            new ExpectedDataset { Id = "C01", Category = "C", Title = "Population", Frequency = Frequency.Annual, DueAfterMonths = 18, Priority = Priority.High, Holder = Holder.Other, PreferredFormats = ["CSV"] },
        ],
    };

    public static Municipality Municipality(bool? transport = true) => new()
    {
        IstatCode = "071020",
        Name = "Cerignola",
        Province = new AreaRef("071", "Foggia", "FG"),
        Region = new AreaRef("16", "Puglia", null),
        SizeClass = SizeClass.Medium,
        Services = new Dictionary<string, bool?> { ["urban_public_transport"] = transport },
    };

    public static MunicipalityEntry Entry(Municipality municipality, params DatasetRecord[] records) => new()
    {
        Info = municipality,
        Directory = "/repo/territories/16-puglia/071-foggia/071020-cerignola",
        RelativeDirectory = "territories/16-puglia/071-foggia/071020-cerignola",
        Datasets = records.ToDictionary(r => r.Expected),
    };

    public static Repository Repository(MunicipalityEntry entry) => new()
    {
        Root = "/repo",
        Catalog = Catalog(),
        Municipalities = [entry],
    };

    public static DatasetRecord Published(string id, string? license, bool documented, params (string Period, string Url, string Format)[] editions) => new()
    {
        Expected = id,
        Status = DatasetStatus.Published,
        License = license,
        Documented = documented,
        File = $"territories/16-puglia/071-foggia/071020-cerignola/datasets/{id}-x.yaml",
        Editions = editions
            .GroupBy(e => e.Period)
            .Select(g =>
            {
                Period.TryParse(g.Key, out var period);
                return new Edition { Period = period, Distributions = g.Select(e => new Distribution(e.Url, e.Format)).ToList() };
            })
            .ToList(),
    };

    public static DatasetRecord WithStatus(string id, DatasetStatus status, params OtherSource[] others) => new()
    {
        Expected = id,
        Status = status,
        File = $"territories/16-puglia/071-foggia/071020-cerignola/datasets/{id}-x.yaml",
        OtherSources = others,
    };

    public static StateFile State(params (string Url, string Outcome, string? Format)[] urls)
    {
        var state = new StateFile { UpdatedAt = new DateTimeOffset(2026, 12, 14, 3, 17, 0, TimeSpan.Zero) };
        foreach (var (url, outcome, format) in urls)
        {
            state.Urls[url] = new UrlState { Url = url, Outcome = outcome, DetectedFormat = format, Sha256 = "abc" };
        }

        return state;
    }
}
