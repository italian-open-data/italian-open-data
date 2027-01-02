using System.Globalization;
using ItalianOpenData.Checks;
using ItalianOpenData.Discovery;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.National;
using ItalianOpenData.Scoring;
using ItalianOpenData.Services;
using ItalianOpenData.Survey;
using ItalianOpenData.Transit;
using ItalianOpenData.Util;
using ItalianOpenData.Yaml;
using Microsoft.Data.Sqlite;

namespace ItalianOpenData.Database;

/// <summary>Everything the database is built from: what the program knows (<see cref="IndexData"/>).</summary>
public sealed class DatabaseSources
{
    public required Repository Repository { get; init; }

    public required SurveyFile Survey { get; init; }

    public required DiscoveryFile Discoveries { get; init; }

    public required StateFile Links { get; init; }

    public TransitFile Transit { get; init; } = new();

    public NationalFile National { get; init; } = new();

    public ServiceFile Services { get; init; } = new();

    public PortalFile Portals { get; init; } = new();

    public required ScoresFile Scores { get; init; }

    public required ScoreHistory History { get; init; }

    public IReadOnlyList<ChangeRow> Changes { get; init; } = [];

    public IReadOnlyList<RunRow> Runs { get; init; } = [];

    public IReadOnlyList<StepRow> Steps { get; init; } = [];

    /// <summary>The hash of the catalog and of the corrections (<see cref="IndexData.InputsKey"/>).</summary>
    public string? Inputs { get; init; }

    /// <summary>Only some municipalities (<see cref="IndexData.ExcerptKey"/>).</summary>
    public bool Excerpt { get; init; }

    /// <summary>The commit of the program and of the corrections, when it is known.</summary>
    public string? SourceCommit { get; init; }
}

/// <param name="Rows">How many rows each table has.</param>
/// <param name="LeftOut">What the program knew and the database does not hold, in plain words.</param>
public sealed record DatabaseResult(IReadOnlyDictionary<string, long> Rows, IReadOnlyList<string> LeftOut);

/// <summary>
/// Writes the SQLite database of the index (docs/STORAGE.md). It is built whole, every time, and read back to check it.
/// </summary>
public static class DatabaseBuilder
{
    public const string FileName = "italian-open-data.sqlite";

    /// <summary>The number in <c>PRAGMA user_version</c> of schema.sql: it changes when a reader could break.</summary>
    public const int SchemaVersion = 1;

    /// <summary>
    /// Writes the database at <paramref name="path"/>, replacing the one there. It is built in a file beside it and
    /// takes its place only once it is whole and checked: a failure leaves the previous one as it was.
    /// </summary>
    public static DatabaseResult Build(DatabaseSources sources, string path, DateTimeOffset now)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var draft = path + ".new";
        File.Delete(draft);
        try
        {
            DatabaseResult result;
            using (var connection = Open(draft, SqliteOpenMode.ReadWriteCreate))
            {
                // A draft is thrown away if anything goes wrong: no journal, no waiting for the disk. Foreign keys are
                // checked once, at the end.
                Execute(connection, "PRAGMA journal_mode = OFF; PRAGMA synchronous = OFF; PRAGMA foreign_keys = OFF;");
                Execute(connection, Schema());
                result = Fill(connection, sources, now);
                Execute(connection, "VACUUM;");
            }

            // The two only read, each on connections of its own: together they take the time of the longer one.
            var check = Task.Run(() =>
            {
                using var connection = Open(draft);
                Check(connection, result);
            });
            var verification = Task.Run(() => DatabaseVerifier.Differences(draft, sources));
            Task.WhenAll(check, verification).ContinueWith(_ => { }, TaskScheduler.Default).Wait(); // failures come out below

            // A damaged database is the first thing to say: the comparison would only show its consequences.
            check.GetAwaiter().GetResult();
            var differences = verification.GetAwaiter().GetResult();
            if (differences.Count > 0)
            {
                throw new InvalidDataException(
                    $"the database is not what the program knows, {differences.Count} differences (a new field needs a column in schema.sql, and its place in DatabaseBuilder and DatabaseReader):\n  "
                    + string.Join("\n  ", differences.Take(20)));
            }

            File.Move(draft, path, overwrite: true);
            return result;
        }
        finally
        {
            File.Delete(draft);
        }
    }

    /// <summary>Opens a database; without pooling, so that the file is free as soon as the connection is closed.</summary>
    public static SqliteConnection Open(string path, SqliteOpenMode mode = SqliteOpenMode.ReadOnly)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    public static string Schema()
    {
        using var stream = typeof(DatabaseBuilder).Assembly.GetManifestResourceStream("schema.sql")
            ?? throw new InvalidDataException("schema.sql is not in the program");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Stops with <see cref="InvalidDataException"/> if the database is damaged, or is not what was written.</summary>
    public static void Check(SqliteConnection connection, DatabaseResult expected)
    {
        var problems = new List<string>();
        problems.AddRange(Query(connection, "PRAGMA integrity_check").Where(r => r != "ok").Take(5));
        problems.AddRange(Query(connection, "SELECT \"table\" || ' points to a missing ' || parent || ' (' || count(*) || ' rows)' FROM pragma_foreign_key_check GROUP BY \"table\", parent"));
        foreach (var (table, rows) in expected.Rows)
        {
            var found = Query(connection, $"SELECT count(*) FROM {table}").Single();
            if (found != rows.ToString(CultureInfo.InvariantCulture))
            {
                problems.Add($"{table} has {found} rows instead of {rows}");
            }
        }

        if (problems.Count > 0)
        {
            throw new InvalidDataException("the database is not valid: " + string.Join("; ", problems));
        }
    }

    private static DatabaseResult Fill(SqliteConnection connection, DatabaseSources sources, DateTimeOffset now)
    {
        using var transaction = connection.BeginTransaction();
        var tables = new List<Rows>();
        var leftOut = new List<string>();
        Rows Table(string name, params string[] columns)
        {
            var rows = new Rows(connection, transaction, name, columns);
            tables.Add(rows);
            return rows;
        }

        try
        {
            var urls = new UrlTable(Table("url", "id", "hash", "url"));
            var survey = sources.Survey.Municipalities.ToDictionary(e => e.IstatCode, StringComparer.Ordinal);
            var names = sources.Repository.Municipalities.ToDictionary(m => m.Info.IstatCode, m => m.Info.Name, StringComparer.Ordinal);
            var known = names.Keys.ToHashSet(StringComparer.Ordinal);
            var datasets = sources.Repository.Catalog.Datasets.Select(d => d.Id).ToHashSet(StringComparer.Ordinal);

            WriteMeta(Table("meta", "key", "value"), sources, now);
            WriteCatalog(Table, sources.Repository.Catalog);
            WritePlaces(Table, sources.Repository, survey);
            WriteSurvey(Table, sources.Survey, names, leftOut);
            WriteDiscoveries(Table, sources.Discoveries, names, datasets, urls, leftOut);
            WriteRecords(Table, sources.Repository, urls);
            WriteLinks(Table, sources.Links, urls, leftOut);
            WriteTransit(Table, sources.Transit, known, leftOut);
            WriteNational(Table, sources.National, known, leftOut);
            WriteServices(Table, sources.Services, known, leftOut);
            WritePortals(Table, sources.Portals, known, leftOut);
            WriteScores(Table, sources.Scores, known, leftOut);
            WriteRuns(Table("run", "id", "started_at", "finished_at", "source_commit"), sources.Runs);
            WriteSteps(Table("run_step", "run_id", "step", "started_at", "finished_at", "due", "done", "failed", "left_alone"), sources.Steps);
            WriteScoreHistory(Table, sources.History, known);
            WriteChanges(Table, sources.Changes, known, datasets, urls);

            transaction.Commit();
            return new DatabaseResult(tables.ToDictionary(t => t.Table, t => t.Count, StringComparer.Ordinal), leftOut);
        }
        finally
        {
            tables.ForEach(t => t.Dispose());
        }
    }

    private delegate Rows TableFactory(string name, params string[] columns);

    private static void WriteMeta(Rows meta, DatabaseSources sources, DateTimeOffset now)
    {
        void Add(string key, string? value)
        {
            if (value is not null)
            {
                meta.Add(key, value);
            }
        }

        Add("schema_version", SchemaVersion.ToString(CultureInfo.InvariantCulture));
        Add("built_at", now.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
        Add("source_commit", sources.SourceCommit);
        Add("catalog_version", sources.Repository.Catalog.Version);
        Add("method_version", sources.Scores.MethodVersion);
        Add("reference_date", sources.Scores.ReferenceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Add("scores_updated_at", Time(sources.Scores.GeneratedAt));
        Add("platforms_version", sources.Survey.PlatformsVersion);
        Add("sections_version", sources.Discoveries.SectionsVersion);
        Add("survey_updated_at", Time(sources.Survey.UpdatedAt));
        Add("discoveries_updated_at", Time(sources.Discoveries.UpdatedAt));
        Add("links_updated_at", Time(sources.Links.UpdatedAt));
        Add("license", "CC BY 4.0");
        Add(IndexData.InputsKey, sources.Inputs);
        Add(IndexData.ExcerptKey, sources.Excerpt ? "yes" : null);

        static string? Time(DateTimeOffset? time) => time?.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
    }

    private static void WriteCatalog(TableFactory table, Catalog catalog)
    {
        var dataset = table("dataset", "id", "category", "title", "title_it", "priority", "frequency", "holder", "legal_basis", "counts_for_publication_index");
        foreach (var d in catalog.Datasets)
        {
            dataset.Add(d.Id, d.Category, d.Title, d.TitleIt, EnumText.ToSnake(d.Priority), EnumText.ToSnake(d.Frequency), EnumText.ToSnake(d.Holder), d.LegalBasis, catalog.Category(d.Category)?.CountsForPublicationIndex ?? false);
        }
    }

    private static void WritePlaces(TableFactory table, Repository repository, Dictionary<string, SurveyEntry> survey)
    {
        var region = table("region", "istat_code", "name");
        var province = table("province", "istat_code", "region_code", "name", "code");
        var municipality = table(
            "municipality", "istat_code", "province_code", "name", "ipa_code", "size_class", "population", "population_year", "population_source",
            "website", "transparency_section", "open_data_portal", "federated_catalogs", "services");
        var regions = new HashSet<string>(StringComparer.Ordinal);
        var provinces = new HashSet<string>(StringComparer.Ordinal);
        foreach (var m in repository.Municipalities.Select(m => m.Info))
        {
            if (regions.Add(m.Region.IstatCode))
            {
                region.Add(m.Region.IstatCode, m.Region.Name);
            }

            if (provinces.Add(m.Province.IstatCode))
            {
                province.Add(m.Province.IstatCode, m.Region.IstatCode, m.Province.Name, m.Province.Code);
            }

            municipality.Add(
                m.IstatCode, m.Province.IstatCode, m.Name, survey.GetValueOrDefault(m.IstatCode)?.IpaCode, EnumText.ToSnake(m.SizeClass),
                m.Population?.Value, m.Population?.Year, m.Population?.Source, m.Website, m.TransparencySection, m.OpenDataPortal,
                JsonColumn.List(m.FederatedCatalogs), JsonColumn.Flags(m.Services));
        }
    }

    private static void WriteSurvey(TableFactory table, SurveyFile file, Dictionary<string, string> names, List<string> leftOut)
    {
        var survey = table(
            "survey", "istat_code", "listed_name", "surveyed_at", "result", "reason", "problem", "failures", "website_listed", "website", "website_http_status",
            "website_platform", "website_generator", "website_server", "website_dns", "transparency_url", "transparency_http_status",
            "transparency_platform", "transparency_generator", "transparency_dns", "adapter", "platforms_version");
        var missing = 0;
        foreach (var e in file.Municipalities)
        {
            if (!names.ContainsKey(e.IstatCode))
            {
                missing++;
                continue;
            }

            survey.Add(
                e.IstatCode, e.Name == names[e.IstatCode] ? null : e.Name, e.SurveyedAt, e.Result, e.Reason, e.Problem, e.Failures, e.WebsiteListed, e.Website, e.WebsiteHttpStatus,
                e.WebsitePlatform, e.WebsiteGenerator, e.WebsiteServer, JsonColumn.ListOrEmpty(e.WebsiteDns), e.TransparencyUrl, e.TransparencyHttpStatus,
                e.TransparencyPlatform, e.TransparencyGenerator, JsonColumn.ListOrEmpty(e.TransparencyDns), e.Adapter, e.PlatformsVersion);
        }

        Note(leftOut, missing, "surveys of municipalities that are not in the index");
    }

    private static void WriteDiscoveries(TableFactory table, DiscoveryFile file, Dictionary<string, string> names, HashSet<string> datasets, UrlTable urls, List<string> leftOut)
    {
        var discovery = table("discovery", "istat_code", "listed_name", "discovered_at", "platform", "transparency_url", "reason", "problem", "failures", "reader_version");
        var finding = table("finding", "istat_code", "dataset_id", "outcome", "section_urls", "note", "without_period_withheld", "withheld_formats", "read_at");
        var edition = table("edition", "istat_code", "dataset_id", "period", "position", "whole_year", "withheld", "item_count", "files_not_loaded");
        var publication = table("publication", "id", "istat_code", "dataset_id", "period", "title", "published_on");
        var document = table("document", "publication_id", "position", "url_id", "name", "format");
        var missing = 0;
        foreach (var m in file.Municipalities)
        {
            if (!names.ContainsKey(m.IstatCode))
            {
                missing++;
                continue;
            }

            discovery.Add(m.IstatCode, m.Name == names[m.IstatCode] ? null : m.Name, m.DiscoveredAt, m.Platform, m.TransparencyUrl, m.Reason, m.Problem, m.Failures, m.ReaderVersion);
            foreach (var d in m.Datasets.Where(d => datasets.Contains(d.Dataset)))
            {
                finding.Add(m.IstatCode, d.Dataset, d.Outcome, JsonColumn.List(d.SectionUrls) ?? "[]", d.Note, d.WithoutPeriodWithheld, JsonColumn.List(d.WithheldFormats), d.ReadAt);
                foreach (var title in d.WithoutPeriod)
                {
                    publication.Add(publication.Count + 1, m.IstatCode, d.Dataset, null, title, null);
                }

                for (var p = 0; p < d.Editions.Count; p++)
                {
                    var e = d.Editions[p];
                    edition.Add(m.IstatCode, d.Dataset, e.Period, p, e.WholeYear, e.Withheld, e.ItemCount, e.FilesNotLoaded);
                    foreach (var item in e.Items)
                    {
                        var id = publication.Count + 1;
                        publication.Add(id, m.IstatCode, d.Dataset, e.Period, item.Title, item.PublishedOn);
                        for (var i = 0; i < item.Documents.Count; i++)
                        {
                            var d1 = item.Documents[i];
                            document.Add(id, i, urls.Id(d1.Url), d1.Name == item.Title ? null : d1.Name, d1.Format);
                        }
                    }
                }
            }
        }

        Note(leftOut, missing, "discoveries of municipalities that are not in the index");
    }

    private static void WriteRecords(TableFactory table, Repository repository, UrlTable urls)
    {
        var record = table("record", "istat_code", "dataset_id", "origin", "status", "holder", "landing_page", "license", "documented", "verified_by", "verified_on", "notes", "held_since");
        var file = table("record_file", "istat_code", "dataset_id", "position", "period", "status", "url_id", "declared_format", "publisher");
        foreach (var m in repository.Municipalities)
        {
            foreach (var r in m.Datasets.Values.Where(r => !IsTemplate(r)).OrderBy(r => r.Expected, StringComparer.Ordinal))
            {
                // The program always signs. A record without a signature is a person's who forgot it: the program never
                // replaces it (DiscoveryApplier.MayReplace), and must not take it for its own.
                var program = Origin(r) == "program";
                record.Add(
                    m.Info.IstatCode, r.Expected, Origin(r), EnumText.ToSnake(r.Status), r.Holder, r.LandingPage, r.License, r.Documented,
                    program ? null : r.Curation?.VerifiedBy, r.Curation?.VerifiedOn, r.Curation?.Notes, r.HeldSince);
                var position = 0;
                foreach (var e in r.Editions)
                {
                    foreach (var d in e.Distributions)
                    {
                        file.Add(m.Info.IstatCode, r.Expected, position++, e.Period.ToString(), EnumText.ToSnake(e.Status), urls.Id(d.Url), d.DeclaredFormat, null);
                    }

                    if (e.Distributions.Count == 0)
                    {
                        file.Add(m.Info.IstatCode, r.Expected, position++, e.Period.ToString(), EnumText.ToSnake(e.Status), null, null, null);
                    }
                }

                foreach (var o in r.OtherSources)
                {
                    file.Add(m.Info.IstatCode, r.Expected, position++, null, EnumText.ToSnake(DatasetStatus.Published), urls.Id(o.Url), o.DeclaredFormat, o.Publisher);
                }
            }
        }
    }

    /// <summary>The addresses of the files that records and discoveries list: a link to any other stays out of the database, and of the site.</summary>
    public static HashSet<string> ListedUrls(Repository repository, DiscoveryFile? discoveries)
    {
        var known = repository.Municipalities.Select(m => m.Info.IstatCode).ToHashSet(StringComparer.Ordinal);
        var records = repository.Municipalities.SelectMany(m => m.Datasets.Values)
            .SelectMany(r => r.Editions.SelectMany(e => e.Distributions).Select(d => d.Url).Concat(r.OtherSources.Select(s => s.Url)));
        var found = (discoveries?.Municipalities ?? []).Where(m => known.Contains(m.IstatCode))
            .SelectMany(m => m.Datasets).SelectMany(d => d.Editions).SelectMany(e => e.Items).SelectMany(i => i.Documents).Select(d => d.Url);
        return records.Concat(found).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Who answers for a record: the program, which may replace it, or a person.</summary>
    public static string Origin(DatasetRecord r) => r.Curation?.VerifiedBy == DiscoveryApplier.MachineCurator ? "program" : "person";

    /// <summary>A record nobody has filled in yet: in the database it has no row.</summary>
    public static bool IsTemplate(DatasetRecord r) =>
        r is { Status: DatasetStatus.ToVerify, Holder: null, LandingPage: null, License: null, Documented: false, Editions.Count: 0, OtherSources.Count: 0 }
        && r.Curation is null or { VerifiedBy: null, VerifiedOn: null, Notes: null };

    private static void WriteLinks(TableFactory table, StateFile state, UrlTable urls, List<string> leftOut)
    {
        var link = table(
            "link", "url_id", "first_seen_at", "last_checked_at", "outcome", "reason", "problem", "detail", "failures", "failing_since", "http_status",
            "final_url", "content_type", "detected_format", "bytes", "sha256", "etag", "last_modified", "last_changed_at");
        var missing = 0;
        foreach (var s in state.Urls.Values)
        {
            // A link that no record or discovery lists any more stays out: it may be a paper about a person, dropped since.
            if (urls.Find(s.Url) is not { } id)
            {
                missing++;
                continue;
            }

            link.Add(
                id, s.FirstSeenAt, s.LastCheckedAt, s.Outcome, s.Reason, s.Problem, s.Detail, s.Failures, s.FailingSince, s.HttpStatus,
                s.FinalUrl, s.ContentType, s.DetectedFormat, s.Bytes, s.Sha256 is null ? null : Convert.FromHexString(s.Sha256), s.ETag, s.LastModified, s.LastChangedAt);
        }

        Note(leftOut, missing, "links that no record or discovery lists any more");
    }

    private static void WriteNational(TableFactory table, NationalFile national, HashSet<string> known, List<string> leftOut)
    {
        var source = table(
            "national_source", "id", "dataset_id", "title", "title_it", "address", "publisher", "license", "landing_page", "attempted_at", "reason", "problem",
            "failures", "reader_version", "read_at", "data_date", "bytes", "item_count", "items_elsewhere", "municipality_page", "region");
        var count = table("national_count", "istat_code", "source_id", "kind", "item_count", "edition", "code", "read_at");
        var missing = 0;
        foreach (var s in national.Sources)
        {
            source.Add(
                s.Id, s.Dataset, s.Title, s.TitleIt, s.Address, s.Publisher, s.License, s.LandingPage, s.AttemptedAt, s.Reason, s.Problem,
                s.Failures, s.ReaderVersion, s.ReadAt, s.DataDate, s.Bytes, s.ItemCount, s.ItemsElsewhere, s.MunicipalityPage, s.Region);
            foreach (var c in s.Municipalities)
            {
                if (known.Contains(c.IstatCode))
                {
                    count.Add(c.IstatCode, s.Id, c.Kind, c.Count, c.Edition, c.Code, c.ReadAt);
                }
                else
                {
                    missing++;
                }
            }
        }

        Note(leftOut, missing, "counts of national lists in municipalities that are not in the index");
    }

    private static void WritePortals(TableFactory table, PortalFile portals, HashSet<string> known, List<string> leftOut)
    {
        var portal = table("portal", "id", "attempted_at", "reason", "problem", "failures");
        var page = table("portal_page", "istat_code", "portal_id", "read_at", "reader_version");
        var figure = table("portal_figure", "istat_code", "portal_id", "dataset_id", "item_count", "period");
        foreach (var p in portals.Portals)
        {
            portal.Add(p.Id, p.AttemptedAt, p.Reason, p.Problem, p.Failures);
            foreach (var m in p.Municipalities.Where(m => known.Contains(m.IstatCode)))
            {
                page.Add(m.IstatCode, p.Id, m.ReadAt, m.ReaderVersion);
                foreach (var f in m.Figures)
                {
                    figure.Add(m.IstatCode, p.Id, f.Dataset, f.Count, f.Period);
                }
            }
        }

        Note(leftOut, portals.Portals.Sum(p => p.Municipalities.Count(m => !known.Contains(m.IstatCode))), "files of national portals about municipalities that are not in the index");
    }

    private static void WriteServices(TableFactory table, ServiceFile services, HashSet<string> known, List<string> leftOut)
    {
        var page = table("service_page", "istat_code", "dataset_id", "url", "outcome", "item_count", "is_total", "read_at", "attempted_at", "reason", "problem", "failures", "reader_version", "year");
        var place = table("service_place", "istat_code", "dataset_id", "kind", "url", "item_count", "year");
        foreach (var p in services.Pages.Where(p => known.Contains(p.IstatCode)))
        {
            page.Add(p.IstatCode, p.Dataset, p.Url, p.Outcome, p.Items, p.IsTotal, p.ReadAt, p.AttemptedAt, p.Reason, p.Problem, p.Failures, p.ReaderVersion, p.Year);
            foreach (var s in p.Places)
            {
                place.Add(p.IstatCode, p.Dataset, s.Kind, s.Url, s.Items, s.Year);
            }
        }

        Note(leftOut, services.Pages.Count(p => !known.Contains(p.IstatCode)), "pages of services of municipalities that are not in the index");
    }

    private static void WriteTransit(TableFactory table, TransitFile transit, HashSet<string> known, List<string> leftOut)
    {
        var feed = table(
            "transit_feed", "id", "address", "publisher", "publisher_type", "license", "landing_page", "attempted_at", "reason", "problem", "failures",
            "reader_version", "read_at", "bytes", "last_modified", "valid_from", "valid_until", "stop_count", "route_count", "stops_elsewhere");
        var service = table("transit_service", "istat_code", "feed_id", "stop_count", "route_count", "local_route_count");
        var realtime = table(
            "transit_realtime", "feed_id", "kind", "address", "license", "landing_page", "attempted_at", "reason", "problem", "failures", "answered_at", "format", "data_at", "item_count", "open_to_pages");
        var missing = 0;
        foreach (var f in transit.Feeds)
        {
            feed.Add(
                f.Id, f.Address, f.Publisher, f.PublisherType, f.License, f.LandingPage, f.AttemptedAt, f.Reason, f.Problem, f.Failures,
                f.ReaderVersion, f.ReadAt, f.Bytes, f.LastModified, f.ValidFrom, f.ValidUntil, f.StopCount, f.RouteCount, f.StopsElsewhere);
            foreach (var s in f.Municipalities)
            {
                if (known.Contains(s.IstatCode))
                {
                    service.Add(s.IstatCode, f.Id, s.StopCount, s.RouteCount, s.LocalRouteCount);
                }
                else
                {
                    missing++;
                }
            }
        }

        foreach (var r in transit.Realtime)
        {
            realtime.Add(r.FeedId, r.Kind, r.Address, r.License, r.LandingPage, r.AttemptedAt, r.Reason, r.Problem, r.Failures, r.AnsweredAt, r.Format, r.DataAt, r.ItemCount, r.OpenToPages);
        }

        Note(leftOut, missing, "bus services in municipalities that are not in the index");
    }

    private static void WriteRuns(Rows run, IReadOnlyList<RunRow> runs)
    {
        foreach (var r in runs.OrderBy(r => r.Id))
        {
            run.Add(r.Id, r.StartedAt, r.FinishedAt, r.SourceCommit);
        }
    }

    private static void WriteSteps(Rows step, IReadOnlyList<StepRow> steps)
    {
        foreach (var s in steps.OrderBy(s => s.RunId).ThenBy(s => s.StartedAt).ThenBy(s => s.Step, StringComparer.Ordinal))
        {
            step.Add(s.RunId, s.Step, s.StartedAt, s.FinishedAt, s.Due, s.Done, s.Failed, s.LeftAlone);
        }
    }

    private static void WriteScores(TableFactory table, ScoresFile scores, HashSet<string> known, List<string> leftOut)
    {
        var total = table(
            "municipality_score", "istat_code", "publication_index", "coverage_index", "census_progress", "category_a", "category_b", "category_c", "links_total", "links_working");
        var score = table(
            "score", "istat_code", "dataset_id", "status", "score", "availability", "format", "timeliness", "completeness", "license",
            "expected_latest_period", "expected_latest_due_date", "latest_listed_period", "latest_available_period", "best_format", "format_class",
            "links_total", "links_working", "available_anywhere", "actions");
        var missing = 0;
        foreach (var m in scores.Municipalities)
        {
            if (!known.Contains(m.IstatCode))
            {
                missing++;
                continue;
            }

            total.Add(
                m.IstatCode, m.PublicationIndex, m.CoverageIndex, m.CensusProgress, m.Categories.GetValueOrDefault("A"), m.Categories.GetValueOrDefault("B"),
                m.Categories.GetValueOrDefault("C"), m.LinksTotal, m.LinksWorking);
            foreach (var d in m.Datasets)
            {
                score.Add(
                    m.IstatCode, d.Id, d.Status, d.Score, d.Availability?.Points, d.Format?.Points, d.Timeliness?.Points, d.Completeness?.Points, d.License?.Points,
                    d.ExpectedLatestPeriod, d.ExpectedLatestDueDate, d.LatestListedPeriod, d.LatestAvailablePeriod, d.BestFormat, d.FormatClass,
                    d.LinksTotal, d.LinksWorking, d.AvailableAnywhere, JsonColumn.List(d.Actions));
            }
        }

        Note(leftOut, missing, "scores of municipalities that are not in the index");
    }

    private static void WriteScoreHistory(TableFactory table, ScoreHistory scores, HashSet<string> known)
    {
        var history = table("score_history", "istat_code", "metric", "date", "method_version", "value");
        foreach (var ((istat, method, metric), points) in scores.Values.Where(v => known.Contains(v.Key.IstatCode)))
        {
            foreach (var (date, value) in points)
            {
                history.Add(istat, metric, date, method, value);
            }
        }
    }

    /// <summary>The changes of an address that nothing lists any more go with it (see <see cref="WriteLinks"/>).</summary>
    private static void WriteChanges(TableFactory table, IReadOnlyList<ChangeRow> changes, HashSet<string> known, HashSet<string> datasets, UrlTable urls)
    {
        var change = table("change", "run_id", "at", "entity", "istat_code", "dataset_id", "url_id", "field", "old_value", "new_value");
        foreach (var c in changes)
        {
            var url = c.Url is null ? null : urls.Find(c.Url);
            if (c.Url is not null && url is null)
            {
                continue;
            }

            change.Add(
                c.RunId, c.At, c.Entity, c.IstatCode is not null && known.Contains(c.IstatCode) ? c.IstatCode : null,
                c.DatasetId is not null && datasets.Contains(c.DatasetId) ? c.DatasetId : null, url, c.Field, c.OldValue, c.NewValue);
        }
    }

    private static void Note(List<string> leftOut, int count, string what)
    {
        if (count > 0)
        {
            leftOut.Add($"{count} {what}");
        }
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static List<string> Query(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var values = new List<string>();
        while (reader.Read())
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }
}
