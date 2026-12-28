using System.Globalization;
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
/// Turns discoveries into records, one per dataset of the transparency map. They are the program's own
/// (<c>verified_by: iod-discover</c>), and it may write them again; a record of a person, from <c>corrections/</c>, never.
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

    /// <param name="Written">How many records are new or different.</param>
    /// <param name="Kept">How many records of people were left alone.</param>
    /// <param name="Held">Machine records kept because the new reading found less than they list: a page that failed for
    /// a moment must not undo what an earlier reading found. A second reading that says the same decides, or a person.</param>
    /// <param name="NewerThanReviewed">Records reviewed by a person (never rewritten) for which a newer period was found.</param>
    /// <param name="Doubts">How many records became, or are no longer, in doubt (<see cref="DatasetRecord.HeldSince"/>).</param>
    public sealed record Result(Repository Repository, int Written, int Kept, List<string> Skipped, List<string> Held, List<string> NewerThanReviewed, int Doubts);

    public static Result Apply(Repository repository, IEnumerable<MunicipalityDiscovery> discoveries, TransparencySections sections)
    {
        var municipalities = repository.Municipalities.ToList();
        var position = municipalities.Select((m, i) => (m.Info.IstatCode, i)).ToDictionary(m => m.IstatCode, m => m.i, StringComparer.Ordinal);
        var (written, kept) = (0, 0);
        var doubts = 0;
        var (skipped, held, newerThanReviewed) = (new List<string>(), new List<string>(), new List<string>());
        foreach (var discovery in discoveries)
        {
            if (discovery.Problem is not null || discovery.Datasets.Count == 0)
            {
                skipped.Add($"{discovery.IstatCode} {discovery.Name}: {discovery.Problem ?? "nothing discovered"}");
                continue;
            }

            if (!position.TryGetValue(discovery.IstatCode, out var index))
            {
                skipped.Add($"{discovery.IstatCode} {discovery.Name}: the municipality is not in the index");
                continue;
            }

            var municipality = municipalities[index];
            var records = new Dictionary<string, DatasetRecord>(municipality.Datasets, StringComparer.Ordinal);
            var before = written + doubts;
            foreach (var found in discovery.Datasets)
            {
                var expected = repository.Catalog.Dataset(found.Dataset);
                var target = sections.Targets.FirstOrDefault(t => t.Dataset == found.Dataset);
                if (expected is null || target is null)
                {
                    continue;
                }

                var name = $"{municipality.Info.IstatCode} {municipality.Info.Name}, {expected.Id}";
                var current = records.GetValueOrDefault(found.Dataset);
                var latestFound = LatestPeriod(expected, target, found, DateOnly.FromDateTime(ReadAt(discovery, found).UtcDateTime));
                if (current is not null && !MayReplace(current))
                {
                    kept++;
                    if (latestFound is { } newer && LatestPeriod(current) is { } listed && newer.CompareTo(listed) > 0)
                    {
                        newerThanReviewed.Add($"{name}: {newer} found, the record lists up to {listed}");
                    }

                    continue;
                }

                if (current is not null && Shrinks(current, latestFound) is { } why && !IsConfirmed(current, discovery, found))
                {
                    held.Add($"{name}: {why}");
                    if (current.HeldSince is null && WasRead(found))
                    {
                        records[found.Dataset] = current.With(current.Editions, ReadAt(discovery, found));
                        doubts++;
                    }

                    continue;
                }

                var record = Record(expected, target, municipality.Info, discovery, found);
                if (current is not null && SameButForDates(current, record))
                {
                    if (current.HeldSince is not null)
                    {
                        records[found.Dataset] = current.With(current.Editions, null); // found again: no longer in doubt
                        doubts++;
                    }

                    continue; // the same proposal found again: keep the date it was first made
                }

                records[found.Dataset] = record;
                written++;
            }

            if (written + doubts > before)
            {
                municipalities[index] = municipality.With(records.Values);
            }
        }

        return new Result(
            new Repository { Root = repository.Root, Catalog = repository.Catalog, Municipalities = municipalities }, written, kept, skipped, held, newerThanReviewed, doubts);
    }

    /// <summary>
    /// The surveyed municipalities the index does not have yet, so that they are scored too: a municipality whose site is
    /// closed to automated clients scores 0 rather than being left out (method v0.2). They have no record yet: every
    /// dataset is still to verify. One whose province nobody knows is left out, and named in <paramref name="unknown"/>.
    /// </summary>
    public static async Task<List<MunicipalityEntry>> NewMunicipalitiesAsync(
        Repository repository,
        IEnumerable<SurveyEntry> entries,
        Func<string, Task<PopulationFigure?>> population,
        Func<string, Task<Areas?>> areas,
        List<string> unknown)
    {
        var known = repository.Municipalities.Select(m => m.Info.IstatCode).ToHashSet(StringComparer.Ordinal);
        var created = new List<MunicipalityEntry>();
        foreach (var entry in entries.Where(e => known.Add(e.IstatCode)))
        {
            // The names of the areas as the index already writes them; from the ISTAT list for a province just added.
            var sibling = repository.Municipalities.FirstOrDefault(m => m.Info.Province.IstatCode == entry.IstatCode[..3])?.Info;
            var place = sibling is not null ? new Areas(sibling.Province, sibling.Region) : await areas(entry.IstatCode[..3]);
            if (place is null)
            {
                unknown.Add($"{entry.IstatCode} {entry.Name}");
                continue;
            }

            var info = NewMunicipality(entry, place, await population(entry.IstatCode));
            created.Add(new MunicipalityEntry
            {
                Info = info,
                Datasets = new Dictionary<string, DatasetRecord>(StringComparer.Ordinal),
            });
        }

        return created;
    }

    /// <summary>The website comes from IndicePA (AgID), the population from ISTAT; unknown, the municipality counts as small.</summary>
    internal static Municipality NewMunicipality(SurveyEntry entry, Areas place, PopulationFigure? population) => new()
    {
        IstatCode = entry.IstatCode,
        Name = entry.Name,
        Province = place.Province,
        Region = place.Region,
        SizeClass = population switch { { Value: > 100_000 } => SizeClass.Large, { Value: >= 10_000 } => SizeClass.Medium, _ => SizeClass.Small },
        Population = population is null ? null : new Population(population.Value, population.Year, population.Source),
        Website = OfficialAddress.IsPassedOn(entry) ? null : Usable(entry.Website ?? HtmlLinks.NormalizeWebsite(entry.WebsiteListed)?.AbsoluteUri),
        TransparencySection = Usable(entry.TransparencyUrl),
        Services = new Dictionary<string, bool?>(StringComparer.Ordinal) { ["urban_public_transport"] = null }, // not checked yet
    };

    /// <summary>Only a usable address: IndicePA holds typos ("www://…").</summary>
    private static string? Usable(string? url) => url is not null && RepositoryLoader.IsHttpUrl(url) ? url : null;

    /// <summary>
    /// True when two records differ only in the date of the proposal (<c>verified_on</c> and "Proposed by iod discover
    /// on …"), so that finding the same thing again changes nothing.
    /// </summary>
    internal static bool SameButForDates(DatasetRecord a, DatasetRecord b) =>
        (a.Status, a.Holder, a.LandingPage, a.License, a.Documented, a.Curation?.VerifiedBy, Undated(a)) == (b.Status, b.Holder, b.LandingPage, b.License, b.Documented, b.Curation?.VerifiedBy, Undated(b))
        && a.OtherSources.SequenceEqual(b.OtherSources)
        && a.Editions.Count == b.Editions.Count
        && a.Editions.Zip(b.Editions).All(e => e.First.Period == e.Second.Period && e.First.Status == e.Second.Status && e.First.Distributions.SequenceEqual(e.Second.Distributions));

    private static string? Undated(DatasetRecord record) => record.Curation?.Notes is { } notes ? ProposalDateRegex().Replace(notes, "$1DATE") : null;

    [GeneratedRegex(@"\bal\s+(?<day>\d{1,2})[./\-_](?<month>\d{1,2})[./\-_](?<year>20\d{2})\b", RegexOptions.IgnoreCase)]
    private static partial Regex QuarterEndRegex();

    [GeneratedRegex(@"(Proposed by iod discover on )\d{4}-\d{2}-\d{2}")]
    private static partial Regex ProposalDateRegex();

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
        record.Editions.Where(e => e.Status == DatasetStatus.Published && e.Period.Year <= TitleParser.MaxYear).Select(e => (Period?)e.Period).Max();

    /// <summary>
    /// Why a new reading must not replace a published record, or null if it may: it finds no period at all (the section
    /// failed, emptied or moved), or its latest period is older than the record's. Either can be a page that failed for a
    /// moment, so the record stays until a second reading says the same. A period in the future ("2094", the number of an act taken
    /// for a year by an earlier rule) protects nothing.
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
            return $"the new reading found no period, the record lists up to {listed}: kept until another reading says the same";
        }

        return latestFound.Value.CompareTo(listed.Value) < 0
            ? $"the new reading goes up to {latestFound}, the record lists up to {listed}: kept until another reading says the same"
            : null;
    }

    private static DateTimeOffset ReadAt(MunicipalityDiscovery discovery, DatasetDiscovery found) => found.ReadAt ?? discovery.DiscoveredAt;

    /// <summary>Two readings this far apart do not fail for the same moment.</summary>
    public static readonly TimeSpan BetweenReadings = TimeSpan.FromHours(20);

    /// <summary>A second reading, on another day, also found less: it is so, and the record follows it.</summary>
    private static bool IsConfirmed(DatasetRecord current, MunicipalityDiscovery discovery, DatasetDiscovery found) =>
        current.HeldSince is { } since && ReadAt(discovery, found) >= since + BetweenReadings && WasRead(found);

    /// <summary>The section answered, whatever it lists. One that could not be read says nothing against the record, however many times.</summary>
    private static bool WasRead(DatasetDiscovery found) =>
        found.Outcome != EnumText.ToSnake(DiscoveryOutcome.SectionUnreadable) && (found.Note is null || !FailureRegex().IsMatch(found.Note));

    /// <summary>What the notes of the adapters say when a page of the section, or all of it, failed.</summary>
    [GeneratedRegex(@"could not be (?:downloaded|read)|did not answer|stopped answering|no answer|\bHTTP \d")]
    private static partial Regex FailureRegex();

    /// <summary>
    /// True when a record is held and the municipality was not read again since: the second reading is worth more than the wait for
    /// its turn.
    /// </summary>
    public static bool AwaitsSecondReading(MunicipalityEntry municipality, MunicipalityDiscovery last, DateTimeOffset now) =>
        municipality.Datasets.Values.Any(r => r.HeldSince is { } since && now >= since + BetweenReadings && last.DiscoveredAt < since + BetweenReadings);

    /// <summary>Only empty records and records the machine itself proposed may be rewritten.</summary>
    internal static bool MayReplace(DatasetRecord record) =>
        record.Curation?.VerifiedBy == MachineCurator
        || (record.Curation?.VerifiedBy is null && record.Status == DatasetStatus.ToVerify);

    internal static DatasetRecord Record(ExpectedDataset expected, SectionTarget target, Municipality municipality, MunicipalityDiscovery discovery, DatasetDiscovery found)
    {
        // The date of the discovery, not of this run: applying the same discoveries again changes nothing.
        var today = DateOnly.FromDateTime(ReadAt(discovery, found).UtcDateTime);
        var kind = expected.Frequency.ExpectedPeriodKind() ?? PeriodKind.Current;
        var editions = Editions(found, kind, target.PersonalData, today).ToList();
        var outcome = found.Outcome;
        var section = Usable(found.SectionUrls.FirstOrDefault());
        DatasetStatus status;
        var notes = new List<string>();
        if (outcome == "found" && editions.Count > 0 && !(target.PersonalData && section is null))
        {
            status = DatasetStatus.Published;
            notes.Add($"Found automatically in the section of 'Amministrazione trasparente' (platform {discovery.Platform}); the latest {editions.Count} periods are listed.");
            if (target.PersonalData)
            {
                notes.Add("These publications can name people: only the section page is linked here, never the files.");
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
        else if (outcome == "nothing_recent")
        {
            status = DatasetStatus.Missing;
            notes.Add($"The section exists in 'Amministrazione trasparente' (platform {discovery.Platform}), and lists nothing from the last {target.RecentMonths} months.");
        }
        else if (outcome == "section_empty")
        {
            status = DatasetStatus.Missing;
            notes.Add($"The section exists in 'Amministrazione trasparente' (platform {discovery.Platform}) but lists no publication.");
        }
        else
        {
            status = DatasetStatus.ToVerify;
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

        return new DatasetRecord
        {
            Expected = expected.Id,
            Status = status,
            Holder = status == DatasetStatus.ToVerify ? null : $"Comune di {municipality.Name}",
            LandingPage = section,
            Editions = status != DatasetStatus.Published ? [] : editions.Select(e => new Edition
            {
                Period = Period.TryParse(e.Period, out var period) ? period : throw new InvalidDataException($"'{e.Period}' is not a period"),
                Distributions = target.PersonalData ? [new Distribution(section!, "HTML")] : e.Files.Select(f => new Distribution(f.Url, f.Format)).ToList(),
            }).ToList(),
            Curation = new Curation(MachineCurator, today, string.Join(" ", notes).Replace("\n", " ", StringComparison.Ordinal)),
            File = $"{municipality.IstatCode}/{expected.Id}",
        };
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
                .Where(d => RepositoryLoader.IsHttpUrl(d.Url))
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
}
