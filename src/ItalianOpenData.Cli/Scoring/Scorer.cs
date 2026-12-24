using ItalianOpenData.Checks;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.Survey;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Scoring;

/// <summary>
/// Scoring method v0.2 (see docs/METHODOLOGY.md). Each assessed dataset gets 0–100 points from five
/// components; components that do not apply (e.g. timeliness of a non-periodic dataset) are left
/// out and the total is rescaled. Data must be readable by an automated client: a dataset none of whose
/// links can be read scores 0, and so does every dataset of a site closed to robots (<see cref="MachineAccess"/>).
/// </summary>
public static class Scorer
{
    public const string MethodVersion = "0.2";

    /// <summary>The status of a dataset that could not be researched because the site is closed to automated clients.</summary>
    public const string Unreadable = "unreadable";

    private const double AvailabilityMax = 30;
    private const double FormatMax = 25;
    private const double TimelinessMax = 25;
    private const double CompletenessMax = 10;
    private const double LicenseMax = 10;
    private const int CompletenessWindow = 3;

    public static ScoresFile Score(Repository repository, StateFile state, DateOnly today, DateTimeOffset generatedAt, IReadOnlyList<SurveyEntry>? survey = null)
    {
        var entries = (survey ?? []).ToDictionary(e => e.IstatCode, StringComparer.Ordinal);
        var municipalities = repository.Municipalities
            .Select(m => ScoreMunicipality(repository.Catalog, m, state, today, MachineAccess.Of(entries.GetValueOrDefault(m.Info.IstatCode))))
            .ToList();

        return new ScoresFile
        {
            MethodVersion = MethodVersion,
            CatalogVersion = repository.Catalog.Version,
            GeneratedAt = generatedAt,
            ReferenceDate = today,
            LinksCheckedAt = state.UpdatedAt,
            Municipalities = municipalities,
        };
    }

    public static MunicipalityScore ScoreMunicipality(Catalog catalog, MunicipalityEntry municipality, StateFile state, DateOnly today, MachineAccess? access = null)
    {
        access ??= MachineAccess.Open;
        var datasets = catalog.Datasets
            .Select(expected => ScoreDataset(catalog, expected, municipality, state, today, access))
            .ToList();

        var result = new MunicipalityScore
        {
            IstatCode = municipality.Info.IstatCode,
            Name = municipality.Info.Name,
            Province = municipality.Info.Province.Name,
            Region = municipality.Info.Region.Name,
            SizeClass = EnumText.ToSnake(municipality.Info.SizeClass),
            Datasets = datasets,
            DatasetsTotal = datasets.Count,
            Published = datasets.Count(d => d.Status == "published"),
            Missing = datasets.Count(d => d.Status == "missing"),
            NotApplicable = datasets.Count(d => d.Status == "not_applicable"),
            ToVerify = datasets.Count(d => d.Status == "to_verify"),
            Unreadable = datasets.Count(d => d.Status == Unreadable),
            Access = access.Scope == AccessScope.Open ? null : new AccessScore(EnumText.ToSnake(access.Scope), access.Reason, access.Problem, access.SurveyedAt),
            LinksTotal = datasets.Sum(d => d.LinksTotal),
            LinksWorking = datasets.Sum(d => d.LinksWorking),
        };

        result.CensusProgress = datasets.Count == 0 ? 0 : Round(100.0 * (datasets.Count - result.ToVerify) / datasets.Count);

        var assessed = datasets.Where(d => d.Score is not null).ToList();
        var forPublication = assessed.Where(d => d.CountsForPublicationIndex).ToList();
        result.PublicationIndex = WeightedAverage(forPublication);
        result.CoverageIndex = assessed.Count == 0 ? null : Round(100.0 * assessed.Count(d => d.AvailableAnywhere) / assessed.Count);
        foreach (var category in catalog.Categories)
        {
            result.Categories[category.Id] = WeightedAverage(assessed.Where(d => d.Category == category.Id));
        }

        return result;
    }

    /// <summary>What would let a program into a site that is closed (in Italian: <see cref="Site.L.Action"/>).</summary>
    internal static string OpenAction(string? reason) => reason switch
    {
        "robots_txt" => "Allow automated clients in robots.txt: data that a program cannot read cannot be reused.",
        "anti_bot" => "Serve the pages to automated clients too, without an anti-bot challenge.",
        "refused" => "Let automated clients in: the server refuses them (HTTP 401 or 403).",
        "not_found" => "Fix the address of the site or of its transparency section: it leads nowhere.",
        _ => "Make the site reachable by automated clients: the server refuses or drops their connections.",
    };

    public static DatasetScore ScoreDataset(Catalog catalog, ExpectedDataset expected, MunicipalityEntry municipality, StateFile state, DateOnly today, MachineAccess? access = null)
    {
        access ??= MachineAccess.Open;
        municipality.Datasets.TryGetValue(expected.Id, out var record);
        var status = EffectiveStatus(expected, municipality.Info, record);
        var category = catalog.Category(expected.Category);

        // Nobody could research it, because the site is closed to automated clients: for the method that is the same
        // as not publishing it. What a person found and recorded is still scored on its own links.
        var unreadable = status == DatasetStatus.ToVerify && access.Closes(expected.Category);
        var score = new DatasetScore
        {
            Id = expected.Id,
            Category = expected.Category,
            Title = expected.Title,
            TitleIt = expected.TitleIt,
            Priority = EnumText.ToSnake(expected.Priority),
            Frequency = EnumText.ToSnake(expected.Frequency),
            Holder = EnumText.ToSnake(expected.Holder),
            Status = unreadable ? Unreadable : EnumText.ToSnake(status),
            CountsForPublicationIndex = (category?.CountsForPublicationIndex ?? false) && expected.Holder == Holder.Municipality,
            RecordFile = record?.File,
        };

        var kind = expected.Frequency.ExpectedPeriodKind();
        var periodic = expected.Frequency.IsPeriodic() && kind is not null;
        Period? expectedLatest = null;
        if (periodic)
        {
            expectedLatest = Period.ExpectedLatest(kind!.Value, expected.EffectiveDueAfterMonths, today);
            score.ExpectedLatestPeriod = expectedLatest.Value.ToString();
            score.ExpectedLatestDueDate = expectedLatest.Value.DueDate(expected.EffectiveDueAfterMonths);
        }

        if (unreadable)
        {
            score.Score = 0;
            score.Actions.Add(OpenAction(access.Reason));
            return score;
        }

        if (record is null || status is DatasetStatus.NotApplicable or DatasetStatus.ToVerify)
        {
            return score;
        }

        // Links: which distributions work right now?
        bool Works(string url) => state.Urls.TryGetValue(url, out var s) && s.Outcome is "ok" or "not_modified";

        var listed = record.Editions
            .Where(e => e.Status == DatasetStatus.Published && e.Distributions.Count > 0)
            .OrderBy(e => e.Period)
            .ToList();
        var available = listed.Where(e => e.Distributions.Any(d => Works(d.Url))).ToList();
        var otherWorking = record.OtherSources.Any(s => Works(s.Url));

        foreach (var url in listed.SelectMany(e => e.Distributions).Select(d => d.Url).Concat(record.OtherSources.Select(s => s.Url)).Distinct(StringComparer.Ordinal))
        {
            score.LinksTotal++;
            if (Works(url))
            {
                score.LinksWorking++;
            }
            else if (state.Urls.TryGetValue(url, out var s))
            {
                score.LinkProblems.Add(new LinkProblem(url, s.Outcome, s.Problem, s.FailingSince));
            }
            else
            {
                score.LinkProblems.Add(new LinkProblem(url, "not_checked", null, null));
            }
        }

        score.AvailableAnywhere = available.Count > 0 || otherWorking;
        if (score.LinkProblems.Any(p => p.Outcome == "blocked_by_robots"))
        {
            score.Actions.Add("Allow automated clients in robots.txt for these files: a program cannot read them today.");
        }

        if (status == DatasetStatus.Missing)
        {
            score.Score = 0;
            score.Actions.Add(PublishAction(expected));
            return score;
        }

        var latestListed = listed.Count > 0 ? listed[^1] : null;
        var latestAvailable = available.Count > 0 ? available[^1] : null;
        score.LatestListedPeriod = latestListed?.Period.ToString();
        score.LatestAvailablePeriod = latestAvailable?.Period.ToString();

        // 1. Availability
        var availability = latestAvailable is null ? 0 : latestAvailable == latestListed ? AvailabilityMax : AvailabilityMax / 2;
        score.Availability = new ScoreComponent(availability, AvailabilityMax);
        if (latestAvailable is null)
        {
            score.Actions.Add("None of the links works: fix or replace them.");
        }
        else if (latestAvailable != latestListed)
        {
            score.Actions.Add($"The {latestListed!.Period} edition is listed but its links do not work.");
        }

        // 2. Format: the best working distribution of the latest available edition.
        var bestClass = FormatClass.None;
        string? bestFormat = null;
        if (latestAvailable is not null)
        {
            foreach (var distribution in latestAvailable.Distributions.Where(d => Works(d.Url)))
            {
                var detected = state.Urls[distribution.Url].DetectedFormat;
                var formatClass = Formats.Classify(detected);
                if (formatClass > bestClass || bestFormat is null)
                {
                    bestClass = formatClass;
                    bestFormat = detected;
                }
            }
        }

        score.BestFormat = bestFormat;
        score.FormatClass = EnumText.ToSnake(bestClass);
        score.Format = new ScoreComponent(Formats.Points(bestClass), FormatMax);
        var machineReadablePreferred = expected.PreferredFormats.Where(f => Formats.Classify(f) == FormatClass.MachineReadable).ToList();
        if (latestAvailable is not null && bestClass < FormatClass.MachineReadable && machineReadablePreferred.Count > 0)
        {
            score.Actions.Add($"Also publish it in a machine-readable format ({string.Join(" or ", machineReadablePreferred)}).");
        }

        // 3. Timeliness and 4. historical completeness: only for periodic datasets.
        if (periodic && expectedLatest is { } due)
        {
            double timeliness = 0;
            if (latestAvailable is not null)
            {
                var lag = due.Ordinal - latestAvailable.Period.Ordinal;
                timeliness = lag <= 0 ? TimelinessMax : lag == 1 ? 12 : 0;
            }

            score.Timeliness = new ScoreComponent(timeliness, TimelinessMax);
            if (timeliness < TimelinessMax)
            {
                score.Actions.Add($"Publish the {due} edition (due since {due.DueDate(expected.EffectiveDueAfterMonths):yyyy-MM}).");
            }

            var availablePeriods = available.Select(e => e.Period).ToHashSet();
            var present = Enumerable.Range(0, CompletenessWindow).Count(k => availablePeriods.Contains(due.AddPeriods(-k)));
            score.Completeness = new ScoreComponent(Round(CompletenessMax * present / CompletenessWindow), CompletenessMax);
        }

        // 5. License and metadata
        var licensePoints = record.License is null ? 2 : Formats.OpenLicenses.Contains(record.License) ? 5 : 0;
        if (record.License is null)
        {
            score.Actions.Add("Declare an explicit open license (e.g. CC BY 4.0).");
        }

        if (!record.Documented)
        {
            score.Actions.Add("Describe the content and the date of the last update on the landing page.");
        }

        score.License = new ScoreComponent(licensePoints + (record.Documented ? 5 : 0), LicenseMax);

        ScoreComponent?[] components = [score.Availability, score.Format, score.Timeliness, score.Completeness, score.License];
        var points = components.Sum(c => c?.Points ?? 0);
        var max = components.Sum(c => c?.Max ?? 0);

        // Nothing a program can read: a license or a description does not make up for it.
        score.Score = latestAvailable is null && !otherWorking ? 0 : max == 0 ? 0 : Round(100.0 * points / max);

        // Published, but robots.txt forbids every file: that is the one thing to fix, the rest would follow.
        if (score.Score == 0 && score.LinkProblems.Count > 0 && score.LinkProblems.All(p => p.Outcome == "blocked_by_robots"))
        {
            score.Actions.Clear();
            score.Actions.Add("Allow automated clients in robots.txt for these files: a program cannot read them today.");
        }

        return score;
    }

    public static DatasetStatus EffectiveStatus(ExpectedDataset expected, Municipality municipality, DatasetRecord? record)
    {
        if (expected.AppliesWhen != "always" &&
            municipality.Services.TryGetValue(expected.AppliesWhen, out var applies) &&
            applies == false)
        {
            return DatasetStatus.NotApplicable;
        }

        return record?.Status ?? DatasetStatus.ToVerify;
    }

    private static string PublishAction(ExpectedDataset expected) =>
        expected.PreferredFormats.Count == 0
            ? $"Publish \"{expected.Title}\"."
            : $"Publish \"{expected.Title}\" as {string.Join(" or ", expected.PreferredFormats)}.";

    private static double? WeightedAverage(IEnumerable<DatasetScore> datasets)
    {
        double total = 0;
        double weights = 0;
        foreach (var dataset in datasets)
        {
            var weight = EnumText.TryParse<Priority>(dataset.Priority, out var priority) ? priority.Weight() : 1;
            total += (dataset.Score ?? 0) * weight;
            weights += weight;
        }

        return weights == 0 ? null : Round(total / weights);
    }

    internal static double Round(double value) => Math.Round(value, 1, MidpointRounding.AwayFromZero);
}
