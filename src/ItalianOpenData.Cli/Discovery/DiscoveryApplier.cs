using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.Survey;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Discovery;

/// <summary>Resident population of a municipality, from ISTAT.</summary>
public sealed record PopulationFigure(int Value, int Year, string Source);

/// <summary>
/// Turns discoveries into records: creates the municipality folder if needed and writes one record per dataset
/// of the transparency map. Records written here say <c>verified_by: iod-discover</c>: a person reviews them
/// (in a pull request) and then puts their own name there. A record a person has already verified is never
/// overwritten.
/// </summary>
public static partial class DiscoveryApplier
{
    /// <summary>The curator name of records proposed by the machine and not yet reviewed.</summary>
    public const string MachineCurator = "iod-discover";

    /// <summary>Files listed per edition at most: the latest periods are what matters, and each link is checked weekly.</summary>
    public const int MaxDistributionsPerEdition = 3;

    private static readonly HashSet<string> RecordFormats = new(StringComparer.Ordinal)
    {
        "CSV", "JSON", "GEOJSON", "XML", "RDF", "ICS", "GTFS", "GTFS-RT", "SHP", "KML", "API",
        "XLSX", "XLS", "ODS", "PDF", "HTML", "DOCX", "DOC", "ODT", "ZIP",
    };

    /// <param name="Held">Machine records kept because the new reading found less than they list: a page that failed for
    /// a moment must not undo what an earlier reading found. A person decides.</param>
    /// <param name="NewerThanReviewed">Records reviewed by a person (never rewritten) for which a newer period was found.</param>
    public sealed record Result(
        List<string> CreatedMunicipalities,
        List<string> WrittenRecords,
        List<string> KeptRecords,
        List<string> Skipped,
        List<string> Held,
        List<string> NewerThanReviewed);

    public static async Task<Result> ApplyAsync(
        Repository repository,
        DiscoveryFile discoveries,
        SurveyFile survey,
        TransparencySections sections,
        Func<string, Task<PopulationFigure?>> population,
        Func<string, Task<Areas?>> areas,
        DateOnly today)
    {
        var result = new Result([], [], [], [], [], []);
        foreach (var discovery in discoveries.Municipalities)
        {
            if (discovery.Problem is not null || discovery.Datasets.Count == 0)
            {
                result.Skipped.Add($"{discovery.IstatCode} {discovery.Name}: {discovery.Problem ?? "nothing discovered"}");
                continue;
            }

            var existing = repository.Municipalities.FirstOrDefault(m => m.Info.IstatCode == discovery.IstatCode);
            string directory;
            if (existing is null)
            {
                if (await PlaceAsync(repository, discovery.IstatCode, discovery.Name, areas) is not var (folder, place))
                {
                    result.Skipped.Add($"{discovery.IstatCode} {discovery.Name}: its province is not in the ISTAT list, so its folder and province details are unknown");
                    continue;
                }

                directory = folder;
                Directory.CreateDirectory(Path.Combine(directory, RepoPaths.DatasetsDir));
                var entry = survey.Municipalities.FirstOrDefault(e => e.IstatCode == discovery.IstatCode);
                var yaml = MunicipalityYaml(discovery, entry, place, await population(discovery.IstatCode), today);
                File.WriteAllText(Path.Combine(directory, RepoPaths.MunicipalityFile), yaml, new UTF8Encoding(false));
                result.CreatedMunicipalities.Add(RepoPaths.Relative(repository.Root, directory));
            }
            else
            {
                directory = existing.Directory;
                discovery.Name = existing.Info.Name; // the record's name is the reviewed one, not the survey's
            }

            foreach (var found in discovery.Datasets)
            {
                var expected = repository.Catalog.Dataset(found.Dataset);
                var target = sections.Targets.FirstOrDefault(t => t.Dataset == found.Dataset);
                if (expected is null || target is null)
                {
                    continue;
                }

                var current = existing?.Datasets.GetValueOrDefault(found.Dataset);
                var latestFound = LatestPeriod(expected, target, found, DateOnly.FromDateTime(discovery.DiscoveredAt.UtcDateTime));
                if (current is not null && !MayReplace(current))
                {
                    result.KeptRecords.Add(current.File);
                    if (latestFound is { } newer && LatestPeriod(current) is { } listed && newer.CompareTo(listed) > 0)
                    {
                        result.NewerThanReviewed.Add($"{current.File}: {newer} found, the record lists up to {listed}");
                    }

                    continue;
                }

                if (current is not null && Shrinks(current, latestFound) is { } why)
                {
                    result.Held.Add($"{current.File}: {why}");
                    continue;
                }

                var path = current is not null
                    ? Path.Combine(repository.Root, current.File)
                    : Path.Combine(directory, RepoPaths.DatasetsDir, $"{expected.Id}-{Scaffold.Slug(expected.Title)}.yaml");
                var yaml = RecordYaml(expected, target, discovery, found, today);
                if (File.Exists(path) && SameButForDates(File.ReadAllText(path), yaml))
                {
                    continue; // the same proposal found again: keep the date it was first made
                }

                File.WriteAllText(path, yaml, new UTF8Encoding(false));
                result.WrittenRecords.Add(RepoPaths.Relative(repository.Root, path));
            }
        }

        return result;
    }

    /// <summary>
    /// Creates the folder of every surveyed municipality that has none yet, so that it is scored too: a municipality
    /// whose site is closed to automated clients scores 0 rather than being left out (method v0.2). Its records are
    /// created afterwards by <see cref="Scaffold"/>, as 'to_verify'.
    /// </summary>
    public static async Task<List<string>> CreateSurveyedAsync(
        Repository repository,
        IEnumerable<SurveyEntry> entries,
        Func<string, Task<PopulationFigure?>> population,
        Func<string, Task<Areas?>> areas,
        DateOnly today)
    {
        var created = new List<string>();
        foreach (var entry in entries)
        {
            if (repository.Municipalities.Any(m => m.Info.IstatCode == entry.IstatCode))
            {
                continue;
            }

            if (await PlaceAsync(repository, entry.IstatCode, entry.Name, areas) is not var (directory, place))
            {
                continue;
            }

            if (Directory.Exists(directory))
            {
                continue;
            }

            Directory.CreateDirectory(Path.Combine(directory, RepoPaths.DatasetsDir));
            var stub = new MunicipalityDiscovery { IstatCode = entry.IstatCode, Name = entry.Name, Platform = entry.TransparencyPlatform ?? "unknown", TransparencyUrl = entry.TransparencyUrl };
            var yaml = MunicipalityYaml(stub, entry, place, await population(entry.IstatCode), today)
                .Replace("# Created by `iod apply`", "# Created by `iod apply` from the survey", StringComparison.Ordinal);
            File.WriteAllText(Path.Combine(directory, RepoPaths.MunicipalityFile), yaml, new UTF8Encoding(false));
            created.Add(RepoPaths.Relative(repository.Root, directory));
        }

        return created;
    }

    /// <summary>
    /// True when two records differ only in the date of the proposal (<c>verified_on</c> and "Proposed by iod discover
    /// on …"), so that finding the same thing again changes no file. Any other date, such as a publication's, counts.
    /// </summary>
    internal static bool SameButForDates(string a, string b) =>
        ProposalDateRegex().Replace(a.ReplaceLineEndings("\n"), "$1DATE") == ProposalDateRegex().Replace(b.ReplaceLineEndings("\n"), "$1DATE");

    [GeneratedRegex(@"\bal\s+(?<day>\d{1,2})[./\-_](?<month>\d{1,2})[./\-_](?<year>20\d{2})\b", RegexOptions.IgnoreCase)]
    private static partial Regex QuarterEndRegex();

    [GeneratedRegex(@"(verified_on: |Proposed by iod discover on )\d{4}-\d{2}-\d{2}")]
    private static partial Regex ProposalDateRegex();

    /// <summary>Only empty records and records the machine itself proposed may be rewritten.</summary>
    /// <summary>The latest period the discovery found for the dataset, as the record would list it.</summary>
    internal static Period? LatestPeriod(ExpectedDataset expected, SectionTarget target, DatasetDiscovery found, DateOnly asOf)
    {
        if (found.Outcome != "found")
        {
            return null;
        }

        var kind = expected.Frequency.ExpectedPeriodKind() ?? PeriodKind.Current;
        Period? latest = null;
        foreach (var (text, _) in Editions(found, kind, target.PersonalData, asOf))
        {
            if (Period.TryParse(text, out var period) && (latest is null || period.CompareTo(latest.Value) > 0))
            {
                latest = period;
            }
        }

        return latest;
    }

    /// <summary>The latest published period a record lists.</summary>
    internal static Period? LatestPeriod(DatasetRecord record) =>
        record.Editions.Where(e => e.Status == DatasetStatus.Published).Select(e => (Period?)e.Period).Max();

    /// <summary>
    /// Why a new reading must not replace a published record, or null if it may: it finds no period at all (the section
    /// failed, emptied or moved), or its latest period is older than the record's. Either can be a page that failed for a
    /// moment, so the record stays until a person looks.
    /// </summary>
    internal static string? Shrinks(DatasetRecord current, Period? latestFound)
    {
        var listed = LatestPeriod(current);
        if (current.Status != DatasetStatus.Published || listed is null)
        {
            return null;
        }

        if (latestFound is null)
        {
            return $"the new reading found no period, the record lists up to {listed}: kept until a person looks";
        }

        return latestFound.Value.CompareTo(listed.Value) < 0
            ? $"the new reading goes up to {latestFound}, the record lists up to {listed}: kept until a person looks"
            : null;
    }

    internal static bool MayReplace(DatasetRecord record) =>
        record.Curation?.VerifiedBy == MachineCurator
        || (record.Curation?.VerifiedBy is null && record.Status == DatasetStatus.ToVerify);

    /// <summary>
    /// Where a new municipality's folder goes, and its province and region: copied from a municipality of the same
    /// province when the index has one, otherwise from the ISTAT list (a province just added).
    /// </summary>
    internal static async Task<(string Directory, Areas Areas)?> PlaceAsync(Repository repository, string istatCode, string name, Func<string, Task<Areas?>> areas)
    {
        var folder = $"{istatCode}-{Scaffold.Slug(name)}";
        var sibling = repository.Municipalities.FirstOrDefault(m => m.Info.Province.IstatCode == istatCode[..3]);
        if (sibling is not null)
        {
            return (Path.Combine(Path.GetDirectoryName(sibling.Directory)!, folder), new Areas(sibling.Info.Province, sibling.Info.Region));
        }

        if (await areas(istatCode[..3]) is not { } found)
        {
            return null;
        }

        // The region's folder may exist already, for another of its provinces.
        var territories = Path.Combine(repository.Root, RepoPaths.TerritoriesDir);
        var region = repository.Municipalities
            .Where(m => m.Info.Region.IstatCode == found.Region.IstatCode)
            .Select(m => Path.GetDirectoryName(Path.GetDirectoryName(m.Directory))!)
            .FirstOrDefault()
            ?? Path.Combine(territories, $"{found.Region.IstatCode}-{Scaffold.AreaSlug(found.Region.Name)}");
        return (Path.Combine(region, $"{found.Province.IstatCode}-{Scaffold.AreaSlug(found.Province.Name)}", folder), found);
    }

    internal static string MunicipalityYaml(MunicipalityDiscovery discovery, SurveyEntry? entry, Areas areas, PopulationFigure? population, DateOnly today)
    {
        var size = population is null ? "small" : population.Value > 100_000 ? "large" : population.Value >= 10_000 ? "medium" : "small";
        var b = new StringBuilder();
        b.Append("# yaml-language-server: $schema=../../../../schema/municipality.schema.json\n");
        b.Append(CultureInfo.InvariantCulture, $"# Created by `iod apply` on {today:yyyy-MM-dd}; website from IndicePA (AgID), population from ISTAT.\n");
        b.Append(CultureInfo.InvariantCulture, $"istat_code: \"{discovery.IstatCode}\"\n");
        b.Append(CultureInfo.InvariantCulture, $"name: {Quote(discovery.Name)}\n");
        b.Append("province:\n");
        b.Append(CultureInfo.InvariantCulture, $"  istat_code: \"{areas.Province.IstatCode}\"\n");
        b.Append(CultureInfo.InvariantCulture, $"  name: {Quote(areas.Province.Name)}\n");
        b.Append(CultureInfo.InvariantCulture, $"  code: {(areas.Province.Code is null ? "null" : Quote(areas.Province.Code))}\n");
        b.Append("region:\n");
        b.Append(CultureInfo.InvariantCulture, $"  istat_code: \"{areas.Region.IstatCode}\"\n");
        b.Append(CultureInfo.InvariantCulture, $"  name: {Quote(areas.Region.Name)}\n");
        b.Append(CultureInfo.InvariantCulture, $"size_class: {size}");
        b.Append(population is null ? "           # population unknown: check it\n" : "\n");
        b.Append(population is null
            ? "population: null\n"
            : string.Create(CultureInfo.InvariantCulture, $"population: {{ value: {population.Value}, year: {population.Year}, source: {Quote(population.Source)} }}\n"));
        // Only a usable address: IndicePA holds typos ("www://…") that would make the whole record invalid.
        b.Append(CultureInfo.InvariantCulture, $"website: {Url(entry?.Website ?? HtmlLinks.NormalizeWebsite(entry?.WebsiteListed)?.AbsoluteUri)}\n");
        b.Append(CultureInfo.InvariantCulture, $"transparency_section: {Url(discovery.TransparencyUrl)}\n");
        b.Append("open_data_portal: null\n");
        b.Append("federated_catalogs: []\n");
        b.Append("services:\n");
        b.Append("  urban_public_transport: null   # not checked yet\n");
        return b.ToString();
    }

    internal static string RecordYaml(ExpectedDataset expected, SectionTarget target, MunicipalityDiscovery municipality, DatasetDiscovery found, DateOnly today)
    {
        // The date of the discovery, not of this run: applying the same discoveries again changes nothing.
        today = DateOnly.FromDateTime(municipality.DiscoveredAt.UtcDateTime);
        var kind = expected.Frequency.ExpectedPeriodKind() ?? PeriodKind.Current;
        var editions = Editions(found, kind, target.PersonalData, today).ToList();
        var outcome = found.Outcome;
        var section = found.SectionUrls.FirstOrDefault();
        string status;
        var notes = new List<string>();
        if (outcome == "found" && editions.Count > 0)
        {
            status = "published";
            notes.Add($"Found automatically in the section of 'Amministrazione trasparente' (platform {municipality.Platform}); the latest {editions.Count} periods are listed.");
            if (target.PersonalData)
            {
                notes.Add("These publications name the people who received the money: only the section page is linked here, never the files.");
            }

            if (found.Editions.Any(e => e.WholeYear) && kind != PeriodKind.Year)
            {
                notes.Add("Some publications cover a whole year where quarters are expected: split by the quarter their file names give, otherwise recorded as the last quarter they can cover.");
            }

            if (found.WithoutPeriod.Count > 0)
            {
                notes.Add($"{found.WithoutPeriod.Count} more publications whose title gives no period, e.g. '{found.WithoutPeriod[0]}'.");
            }
        }
        else if (outcome == "section_empty")
        {
            status = "missing";
            notes.Add($"The section exists in 'Amministrazione trasparente' (platform {municipality.Platform}) but lists no publication.");
        }
        else
        {
            status = "to_verify";
            notes.Add(outcome switch
            {
                "found" when found.Editions.Count > 0 => $"Publications found (latest: {found.Editions[0].Period}), but no file or page of theirs has an address a program can read.",
                "found" => found.WithoutPeriod.Count > 0
                    ? $"Publications found, but their titles give no period (e.g. '{found.WithoutPeriod[0]}'): set the periods by hand."
                    : "Publications found, but their titles give no period: set the periods by hand.",
                "no_matching_items" => "The section lists publications, but none looks like this dataset: check by hand.",
                "section_unreadable" => "The section exists, but its page is not a listing the adapter can read: check by hand.",
                _ => "No section with this name was found in 'Amministrazione trasparente': check by hand.",
            });
        }

        if (found.Note is not null)
        {
            notes.Add($"Adapter note: {found.Note}.");
        }

        notes.Add($"Proposed by iod discover on {today:yyyy-MM-dd}: not reviewed by a person yet.");

        var b = new StringBuilder();
        b.Append("# yaml-language-server: $schema=../../../../../schema/dataset.schema.json\n");
        b.Append(CultureInfo.InvariantCulture, $"# {expected.Id} · {expected.Title}");
        b.Append(expected.TitleIt is null ? "\n" : $" ({expected.TitleIt})\n");
        b.Append(CultureInfo.InvariantCulture, $"# Frequency: {EnumText.ToSnake(expected.Frequency)} · priority: {EnumText.ToSnake(expected.Priority)}");
        b.Append(expected.LegalBasis is null ? "\n" : $" · legal basis: {expected.LegalBasis}\n");
        b.Append("# Field reference: CONTRIBUTING.md\n");
        b.Append(CultureInfo.InvariantCulture, $"expected: {expected.Id}\n");
        b.Append(CultureInfo.InvariantCulture, $"status: {status}\n");
        b.Append(CultureInfo.InvariantCulture, $"holder: {(status == "to_verify" ? "null" : Quote($"Comune di {municipality.Name}"))}\n");
        b.Append(CultureInfo.InvariantCulture, $"landing_page: {Url(section)}\n");
        b.Append("license: null\n");
        b.Append("documented: false\n");
        if (status == "published")
        {
            b.Append("editions:\n");
            foreach (var (period, urls) in editions)
            {
                b.Append(CultureInfo.InvariantCulture, $"  - period: \"{period}\"\n");
                b.Append("    distributions:\n");
                var listed = target.PersonalData ? [(section!, (string?)"HTML")] : urls;
                foreach (var (url, format) in listed)
                {
                    b.Append(CultureInfo.InvariantCulture, $"      - url: {Url(url)}\n");
                    b.Append(CultureInfo.InvariantCulture, $"        declared_format: {format ?? "null"}\n");
                }
            }
        }
        else
        {
            b.Append("editions: []\n");
        }

        b.Append("other_sources: []\n");
        b.Append("curation:\n");
        b.Append(CultureInfo.InvariantCulture, $"  verified_by: {MachineCurator}\n");
        b.Append(CultureInfo.InvariantCulture, $"  verified_on: {today:yyyy-MM-dd}\n");
        b.Append(CultureInfo.InvariantCulture, $"  notes: {Quote(string.Join(" ", notes))}\n");
        return b.ToString();
    }

    /// <summary>
    /// Periods and files to record, latest first, at most three periods. A whole-year publication in a quarterly
    /// dataset is split by the quarter its file names give ("..._II_Trim_2025.pdf"); when they give none, it
    /// becomes the last quarter it can cover: Q4 for past years, the last quarter ended before publication for
    /// this year. Editions without files are left out (except where files are withheld on purpose).
    /// </summary>
    internal static IEnumerable<(string Period, List<(string Url, string? Format)> Files)> Editions(DatasetDiscovery found, PeriodKind kind, bool personalData, DateOnly? asOf = null)
    {
        // A file that does not name its quarter is put in the last quarter it can cover, but never in one that had not
        // ended when the section was read. Files that name their month are left alone: monthly data of the quarter in
        // progress are real.
        Period? lastEnded = asOf is { } on
            ? (on.Month <= 3 ? new Period(PeriodKind.Quarter, on.Year - 1, 4) : new Period(PeriodKind.Quarter, on.Year, (on.Month - 1) / 3))
            : null;

        var byPeriod = new Dictionary<Period, List<DiscoveredDocument>>();
        void Add(Period period, IEnumerable<DiscoveredDocument> documents)
        {
            if (!byPeriod.TryGetValue(period, out var list))
            {
                byPeriod[period] = list = [];
            }

            list.AddRange(documents);
        }

        foreach (var edition in found.Editions)
        {
            if (!Period.TryParse(edition.Period, out var period))
            {
                continue;
            }

            var documents = edition.Items.SelectMany(i => i.Documents).ToList();
            if (kind == PeriodKind.Quarter)
            {
                // One publication often carries several quarters ("I_Trim_2025.pdf", "II_Trim_2025.pdf") or months
                // ("ASSENZE_GIUGNO_2023.pdf"): a file that names its own quarter or month of the same year goes to that quarter.
                var rest = new List<DiscoveredDocument>();
                foreach (var document in documents)
                {
                    var own = OwnQuarter($"{document.Name} {Uri.UnescapeDataString(document.Url)}");
                    if (own is { } q && q.Year == period.Year)
                    {
                        Add(q, [document]);
                    }
                    else
                    {
                        rest.Add(document);
                    }
                }

                if (rest.Count == 0 && documents.Count > 0)
                {
                    continue;
                }

                documents = rest;
            }

            if (!edition.WholeYear)
            {
                Add(period, documents);
                continue;
            }

            if (kind != PeriodKind.Quarter)
            {
                continue; // semesters or months expected: a whole year cannot stand for one of them
            }

            var published = edition.Items.Select(i => i.PublishedOn).Where(d => d is not null).Max();
            var quarter = published is { } date && date.Year == period.Year ? Math.Max(1, (date.Month - 1) / 3) : 4;
            var assigned = new Period(PeriodKind.Quarter, period.Year, quarter);
            if (lastEnded is { } last && assigned.CompareTo(last) > 0)
            {
                if (last.Year != period.Year)
                {
                    continue; // a year that has no ended quarter yet
                }

                assigned = last;
            }

            Add(assigned, documents);
        }

        foreach (var (period, documents) in byPeriod.OrderByDescending(p => p.Key).Take(3))
        {
            var files = documents
                .DistinctBy(d => d.Url)
                .Take(MaxDistributionsPerEdition)
                .Select(d => (d.Url, d.Format is not null && RecordFormats.Contains(d.Format) ? d.Format : null))
                .ToList();
            if (files.Count == 0 && !personalData)
            {
                continue;
            }

            yield return (period.ToString(), files);
        }
    }

    /// <summary>The quarter a file name states, directly or through a month ("giugno 2023" is 2023-Q2).</summary>
    internal static Period? OwnQuarter(string text)
    {
        if (TitleParser.Exact(text, PeriodKind.Quarter) is { } quarter)
        {
            return quarter;
        }

        // "risultati al 30.06.2026": the quarter that ends on that date.
        if (QuarterEndRegex().Match(text) is { Success: true } end)
        {
            var endMonth = int.Parse(end.Groups["month"].Value, CultureInfo.InvariantCulture);
            var endDay = int.Parse(end.Groups["day"].Value, CultureInfo.InvariantCulture);
            if ((endMonth, endDay) is (3, 31) or (6, 30) or (9, 30) or (12, 31))
            {
                return new Period(PeriodKind.Quarter, int.Parse(end.Groups["year"].Value, CultureInfo.InvariantCulture), endMonth / 3);
            }
        }

        return TitleParser.Exact(text, PeriodKind.Month) is { } month
            ? new Period(PeriodKind.Quarter, month.Year, ((month.Index - 1) / 3) + 1)
            : null;
    }

    /// <summary>Fetches the resident population from Cruscotto Italia (AgID), which republishes ISTAT figures per municipality.</summary>
    public static async Task<PopulationFigure?> FetchPopulationAsync(HttpClient client, string istatCode)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            using var response = await client.GetAsync(new Uri($"https://cruscotto-italia.dati.gov.it/data/demografia/{istatCode}.json"), timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token);
            return ParsePopulation(json);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException || Web.HttpText.IsUnreadable(ex))
        {
            return null;
        }
    }

    internal static PopulationFigure? ParsePopulation(JsonDocument json)
    {
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("popolazione_totale", out var total) || !total.TryGetInt32(out var value)
            || !root.TryGetProperty("_anno_riferimento", out var yearElement) || !yearElement.TryGetInt32(out var year))
        {
            return null;
        }

        var estimate = root.TryGetProperty("_stima", out var stima) && stima.ValueKind == JsonValueKind.True;
        return new PopulationFigure(value, year, estimate ? "ISTAT (estimate, via Cruscotto Italia)" : "ISTAT (via Cruscotto Italia)");
    }

    private static string Url(string? url) => url is null ? "null" : url.Contains(' ', StringComparison.Ordinal) || url.Contains('#', StringComparison.Ordinal) ? Quote(url) : url;

    private static string Quote(string text) =>
        "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal) + "\"";
}
