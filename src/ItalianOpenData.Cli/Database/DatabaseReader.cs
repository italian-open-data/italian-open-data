using System.Globalization;
using System.Text.Json;
using ItalianOpenData.Checks;
using ItalianOpenData.Discovery;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.National;
using ItalianOpenData.Scoring;
using ItalianOpenData.Services;
using ItalianOpenData.Survey;
using ItalianOpenData.Transit;
using ItalianOpenData.Yaml;
using Microsoft.Data.Sqlite;

namespace ItalianOpenData.Database;

/// <summary>
/// Reads the database into the objects the program works with (<see cref="IndexData"/>), and back after writing it, to
/// prove that it holds all of them (<see cref="DatabaseVerifier"/>).
/// </summary>
public static class DatabaseReader
{
    public static string? Meta(SqliteConnection connection, string key)
    {
        using var command = new SqliteCommand("SELECT value FROM meta WHERE key = $key", connection);
        command.Parameters.AddWithValue("$key", key);
        return command.ExecuteScalar() as string;
    }

    /// <summary>Opens a database to read it; stops if its schema is not the one this program knows.</summary>
    public static SqliteConnection Open(string path)
    {
        var connection = DatabaseBuilder.Open(path);
        using var command = new SqliteCommand("PRAGMA user_version", connection);
        if ((long)command.ExecuteScalar()! is var version && version != DatabaseBuilder.SchemaVersion)
        {
            connection.Dispose();
            throw new InvalidDataException($"{path} has schema version {version}: this program reads version {DatabaseBuilder.SchemaVersion}");
        }

        return connection;
    }

    /// <summary>The date the scores refer to, and when they were computed.</summary>
    public static (DateOnly Date, DateTimeOffset Time) ScoredOn(SqliteConnection connection) =>
        (DateOnly.ParseExact(Meta(connection, "reference_date") ?? throw new InvalidDataException("the database does not say the date of its scores"), "yyyy-MM-dd", CultureInfo.InvariantCulture),
            Time(Meta(connection, "scores_updated_at") ?? Meta(connection, "built_at")) ?? default);

    /// <summary>
    /// The municipalities and their records. The catalog comes from git. A dataset still to verify has no record: the
    /// scorer treats the two alike. The folder in the repository follows from codes and names, as when it was created.
    /// </summary>
    public static Repository Repository(SqliteConnection connection, Catalog catalog)
    {
        var files = new Dictionary<(string, string), List<(string? Period, string Status, string? Url, string? Format, string? Publisher)>>();
        foreach (var r in Rows(connection, "SELECT istat_code, dataset_id, period, status, url, declared_format, publisher FROM record_file LEFT JOIN url ON url.id = url_id ORDER BY istat_code, dataset_id, position"))
        {
            var key = (r.Text(0), r.Text(1));
            if (!files.TryGetValue(key, out var list))
            {
                files[key] = list = [];
            }

            list.Add((r.TextOrNull(2), r.Text(3), r.TextOrNull(4), r.TextOrNull(5), r.TextOrNull(6)));
        }

        var records = new Dictionary<string, Dictionary<string, DatasetRecord>>(StringComparer.Ordinal);
        foreach (var r in Rows(connection, $"SELECT istat_code, dataset_id, origin, status, holder, landing_page, license, documented, verified_by, verified_on, notes, {(HasColumn(connection, "record", "held_since") ? "held_since" : "NULL")} FROM record"))
        {
            var (istat, id) = (r.Text(0), r.Text(1));
            if (catalog.Dataset(id) is null)
            {
                continue; // no longer expected
            }

            var listed = files.GetValueOrDefault((istat, id)) ?? [];
            var verifiedOn = r.DateOrNull(9);
            var verifiedBy = r.Text(2) == "program" ? DiscoveryApplier.MachineCurator : r.TextOrNull(8);
            if (!records.TryGetValue(istat, out var byId))
            {
                records[istat] = byId = new Dictionary<string, DatasetRecord>(StringComparer.Ordinal);
            }

            byId[id] = new DatasetRecord
            {
                Expected = id,
                Status = Enum<DatasetStatus>(r.Text(3)),
                Holder = r.TextOrNull(4),
                LandingPage = r.TextOrNull(5),
                License = r.TextOrNull(6),
                Documented = r.Flag(7),
                Editions = Editions(listed.Where(f => f.Publisher is null)),
                OtherSources = listed.Where(f => f.Publisher is not null).Select(f => new OtherSource(f.Publisher!, f.Url!, f.Format)).ToList(),
                Curation = new Curation(verifiedBy, verifiedOn, r.TextOrNull(10)),
                HeldSince = r.TimeOrNull(11),
                File = r.Text(2) == "program" ? $"{istat}/{id}" : $"{Corrections.Folder}/{istat}.yaml {id}",
            };
        }

        var municipalities = Rows(connection, """
            SELECT m.istat_code, m.name, p.istat_code, p.name, p.code, r.istat_code, r.name, m.size_class, m.population, m.population_year,
                   m.population_source, m.website, m.transparency_section, m.open_data_portal, m.federated_catalogs, m.services
            FROM municipality m JOIN province p ON p.istat_code = m.province_code JOIN region r ON r.istat_code = p.region_code
            ORDER BY m.istat_code
            """)
            .Select(r => new MunicipalityEntry
            {
                Info = new Municipality
                {
                    IstatCode = r.Text(0),
                    Name = r.Text(1),
                    Province = new AreaRef(r.Text(2), r.Text(3), r.TextOrNull(4)),
                    Region = new AreaRef(r.Text(5), r.Text(6), null),
                    SizeClass = Enum<SizeClass>(r.Text(7)),
                    Population = r.IntOrNull(8) is { } people ? new Population(people, r.Int(9), r.TextOrNull(10)) : null,
                    Website = r.TextOrNull(11),
                    TransparencySection = r.TextOrNull(12),
                    OpenDataPortal = r.TextOrNull(13),
                    FederatedCatalogs = r.List(14) ?? [],
                    Services = r.Flags(15),
                },
                Datasets = records.GetValueOrDefault(r.Text(0)) ?? [],
            })
            .ToList();
        return new Repository { Root = string.Empty, Catalog = catalog, Municipalities = municipalities };
    }

    public static SurveyFile Survey(SqliteConnection connection) => new()
    {
        UpdatedAt = Time(Meta(connection, "survey_updated_at")) ?? default,
        PlatformsVersion = Meta(connection, "platforms_version"),
        Municipalities = Rows(connection, """
            SELECT s.istat_code, coalesce(s.listed_name, m.name), m.ipa_code, s.surveyed_at, s.result, s.website_listed, s.website, s.website_http_status,
                   s.website_platform, s.website_generator, s.website_server, s.website_dns, s.transparency_url, s.transparency_dns,
                   s.transparency_http_status, s.transparency_platform, s.transparency_generator, s.adapter, s.problem, s.reason,
                   s.failures, s.platforms_version
            FROM survey s JOIN municipality m USING (istat_code) ORDER BY s.istat_code
            """)
            .Select(r => new SurveyEntry
            {
                IstatCode = r.Text(0),
                Name = r.Text(1),
                IpaCode = r.TextOrNull(2),
                SurveyedAt = r.TimeOrNull(3)!.Value,
                Result = r.Text(4),
                WebsiteListed = r.TextOrNull(5),
                Website = r.TextOrNull(6),
                WebsiteHttpStatus = r.IntOrNull(7),
                WebsitePlatform = r.TextOrNull(8),
                WebsiteGenerator = r.TextOrNull(9),
                WebsiteServer = r.TextOrNull(10),
                WebsiteDns = r.List(11),
                TransparencyUrl = r.TextOrNull(12),
                TransparencyDns = r.List(13),
                TransparencyHttpStatus = r.IntOrNull(14),
                TransparencyPlatform = r.TextOrNull(15),
                TransparencyGenerator = r.TextOrNull(16),
                Adapter = r.TextOrNull(17),
                Problem = r.TextOrNull(18),
                Reason = r.TextOrNull(19),
                Failures = r.Int(20),
                PlatformsVersion = r.TextOrNull(21),
            })
            .ToList(),
    };

    public static DiscoveryFile Discoveries(SqliteConnection connection)
    {
        var file = new DiscoveryFile
        {
            UpdatedAt = Time(Meta(connection, "discoveries_updated_at")) ?? default,
            SectionsVersion = Meta(connection, "sections_version"),
        };
        var municipalities = new Dictionary<string, MunicipalityDiscovery>(StringComparer.Ordinal);
        foreach (var r in Rows(connection, """
            SELECT d.istat_code, coalesce(d.listed_name, m.name), d.platform, d.transparency_url, d.discovered_at, d.problem, d.reason, d.failures, d.reader_version
            FROM discovery d JOIN municipality m USING (istat_code) ORDER BY d.istat_code
            """))
        {
            var discovery = new MunicipalityDiscovery
            {
                IstatCode = r.Text(0),
                Name = r.Text(1),
                Platform = r.Text(2),
                TransparencyUrl = r.TextOrNull(3),
                DiscoveredAt = r.TimeOrNull(4)!.Value,
                Problem = r.TextOrNull(5),
                Reason = r.TextOrNull(6),
                Failures = r.Int(7),
                ReaderVersion = r.Int(8),
            };
            municipalities[discovery.IstatCode] = discovery;
            file.Municipalities.Add(discovery);
        }

        var findings = new Dictionary<(string, string), DatasetDiscovery>();
        foreach (var r in Rows(connection, $"SELECT istat_code, dataset_id, outcome, section_urls, note, without_period_withheld, withheld_formats, {(HasColumn(connection, "finding", "read_at") ? "read_at" : "NULL")} FROM finding ORDER BY istat_code, dataset_id"))
        {
            var finding = new DatasetDiscovery
            {
                Dataset = r.Text(1),
                Outcome = r.Text(2),
                SectionUrls = r.List(3) ?? [],
                Note = r.TextOrNull(4),
                WithoutPeriodWithheld = r.Int(5),
                WithheldFormats = r.List(6) ?? [],
                ReadAt = r.TimeOrNull(7),
            };
            findings[(r.Text(0), finding.Dataset)] = finding;
            municipalities[r.Text(0)].Datasets.Add(finding);
        }

        var editions = new Dictionary<(string, string, string), DiscoveredEdition>();
        foreach (var r in Rows(connection, "SELECT istat_code, dataset_id, period, whole_year, withheld, item_count, files_not_loaded FROM edition ORDER BY istat_code, dataset_id, position"))
        {
            var edition = new DiscoveredEdition { Period = r.Text(2), WholeYear = r.Flag(3), Withheld = r.Flag(4), ItemCount = r.Int(5), FilesNotLoaded = r.Int(6) };
            editions[(r.Text(0), r.Text(1), edition.Period)] = edition;
            findings[(r.Text(0), r.Text(1))].Editions.Add(edition);
        }

        DiscoveredItem? item = null;
        long last = 0;
        foreach (var r in Rows(connection, """
            SELECT p.id, p.istat_code, p.dataset_id, p.period, p.title, p.published_on, u.url, d.name, d.format
            FROM publication p LEFT JOIN document d ON d.publication_id = p.id LEFT JOIN url u ON u.id = d.url_id
            ORDER BY p.id, d.position
            """))
        {
            var (id, title) = (r.Long(0), r.Text(4));
            if (r.TextOrNull(3) is not { } period)
            {
                findings[(r.Text(1), r.Text(2))].WithoutPeriod.Add(title);
                continue;
            }

            if (item is null || id != last)
            {
                item = new DiscoveredItem { Title = title, PublishedOn = r.DateOrNull(5) };
                last = id;
                editions[(r.Text(1), r.Text(2), period)].Items.Add(item);
            }

            if (r.TextOrNull(6) is { } url)
            {
                item.Documents.Add(new DiscoveredDocument(url, r.TextOrNull(7) ?? title, r.TextOrNull(8)));
            }
        }

        return file;
    }

    public static StateFile Links(SqliteConnection connection)
    {
        var state = new StateFile { UpdatedAt = Time(Meta(connection, "links_updated_at")) };
        foreach (var r in Rows(connection, """
            SELECT u.url, l.first_seen_at, l.last_checked_at, l.outcome, l.problem, l.http_status, l.final_url, l.content_type, l.detected_format,
                   l.bytes, l.etag, l.last_modified, lower(hex(l.sha256)), l.last_changed_at, l.failing_since, l.reason, l.failures, l.detail
            FROM link l JOIN url u ON u.id = l.url_id
            """))
        {
            state.Urls[r.Text(0)] = new UrlState
            {
                Url = r.Text(0),
                FirstSeenAt = r.TimeOrNull(1)!.Value,
                LastCheckedAt = r.TimeOrNull(2)!.Value,
                Outcome = r.Text(3),
                Problem = r.TextOrNull(4),
                HttpStatus = r.IntOrNull(5),
                FinalUrl = r.TextOrNull(6),
                ContentType = r.TextOrNull(7),
                DetectedFormat = r.TextOrNull(8),
                Bytes = r.LongOrNull(9),
                ETag = r.TextOrNull(10),
                LastModified = r.TimeOrNull(11),
                Sha256 = r.TextOrNull(12) is { Length: > 0 } hash ? hash : null, // hex(NULL) is ''
                LastChangedAt = r.TimeOrNull(13),
                FailingSince = r.TimeOrNull(14),
                Reason = r.TextOrNull(15),
                Failures = r.Int(16),
                Detail = r.TextOrNull(17),
            };
        }

        return state;
    }

    /// <summary>The score of each dataset as it is written, without what comes from the catalog and from the links.</summary>
    public static IEnumerable<(string IstatCode, DatasetScore Score)> Scores(SqliteConnection connection) =>
        Rows(connection, """
            SELECT s.istat_code, d.id, d.category, d.title, d.title_it, d.priority, d.frequency, d.holder, s.status, s.score, s.availability, s.format,
                   s.timeliness, s.completeness, s.license, s.expected_latest_period, s.expected_latest_due_date, s.latest_listed_period,
                   s.latest_available_period, s.best_format, s.format_class, s.links_total, s.links_working, s.available_anywhere, s.actions
            FROM score s JOIN dataset d ON d.id = s.dataset_id ORDER BY s.istat_code, s.dataset_id
            """)
            .Select(r => (r.Text(0), new DatasetScore
            {
                Id = r.Text(1),
                Category = r.Text(2),
                Title = r.Text(3),
                TitleIt = r.TextOrNull(4),
                Priority = r.Text(5),
                Frequency = r.Text(6),
                Holder = r.Text(7),
                Status = r.Text(8),
                Score = r.NumberOrNull(9),
                Availability = Points(r, 10),
                Format = Points(r, 11),
                Timeliness = Points(r, 12),
                Completeness = Points(r, 13),
                License = Points(r, 14),
                ExpectedLatestPeriod = r.TextOrNull(15),
                ExpectedLatestDueDate = r.DateOrNull(16),
                LatestListedPeriod = r.TextOrNull(17),
                LatestAvailablePeriod = r.TextOrNull(18),
                BestFormat = r.TextOrNull(19),
                FormatClass = r.TextOrNull(20),
                LinksTotal = r.Int(21),
                LinksWorking = r.Int(22),
                AvailableAnywhere = r.Flag(23),
                Actions = r.List(24) ?? [],
            }));

    /// <summary>The indexes of each municipality as they are written, without its details and its datasets.</summary>
    public static IEnumerable<MunicipalityScore> Totals(SqliteConnection connection) =>
        Rows(connection, """
            SELECT istat_code, publication_index, coverage_index, census_progress, category_a, category_b, category_c, links_total, links_working
            FROM municipality_score ORDER BY istat_code
            """)
            .Select(r => new MunicipalityScore
            {
                IstatCode = r.Text(0),
                Name = string.Empty,
                Province = string.Empty,
                Region = string.Empty,
                SizeClass = string.Empty,
                PublicationIndex = r.NumberOrNull(1),
                CoverageIndex = r.NumberOrNull(2),
                CensusProgress = r.NumberOrNull(3) ?? 0,
                Categories = new(StringComparer.Ordinal) { ["A"] = r.NumberOrNull(4), ["B"] = r.NumberOrNull(5), ["C"] = r.NumberOrNull(6) },
                LinksTotal = r.Int(7),
                LinksWorking = r.Int(8),
                Datasets = [],
            });

    public static List<RunRow> Runs(SqliteConnection connection) =>
        Rows(connection, "SELECT id, started_at, finished_at, source_commit FROM run ORDER BY id")
            .Select(r => new RunRow(r.Long(0), r.TimeOrNull(1)!.Value, r.TimeOrNull(2), r.TextOrNull(3))).ToList();

    private static bool HasColumn(SqliteConnection connection, string table, string column)
    {
        using var command = new SqliteCommand("SELECT count(*) FROM pragma_table_info($table) WHERE name = $column", connection);
        command.Parameters.AddWithValue("$table", table);
        command.Parameters.AddWithValue("$column", column);
        return (long)command.ExecuteScalar()! > 0;
    }

    private static bool HasTable(SqliteConnection connection, string table)
    {
        using var command = new SqliteCommand("SELECT count(*) FROM sqlite_schema WHERE type = 'table' AND name = $name", connection);
        command.Parameters.AddWithValue("$name", table);
        return (long)command.ExecuteScalar()! > 0;
    }

    /// <summary>Empty for a database made before the steps were written down.</summary>
    public static List<StepRow> Steps(SqliteConnection connection) =>
        !HasTable(connection, "run_step") ? [] :
        Rows(connection, "SELECT run_id, step, started_at, finished_at, due, done, failed, left_alone FROM run_step ORDER BY run_id, started_at, step")
            .Select(r => new StepRow(r.Long(0), r.Text(1), r.TimeOrNull(2)!.Value, r.TimeOrNull(3)!.Value, r.IntOrNull(4), r.IntOrNull(5), r.IntOrNull(6), r.IntOrNull(7))).ToList();

    /// <summary>Empty for a database made before the pages of services.</summary>
    public static ServiceFile Services(SqliteConnection connection)
    {
        List<string> order = [.. PlaceSheets.Kinds, .. WasteServices.Kinds];
        var places = !HasTable(connection, "service_place") ? [] : Rows(connection, $"SELECT istat_code, dataset_id, kind, url, item_count, {(HasColumn(connection, "service_place", "year") ? "year" : "NULL")} FROM service_place")
            .GroupBy(r => (r.Text(0), r.Text(1)), r => new PlaceSheet(r.Text(2), r.Text(3), r.IntOrNull(4), r.IntOrNull(5)))
            .ToDictionary(g => g.Key, g => (IReadOnlyList<PlaceSheet>)g.OrderBy(s => order.IndexOf(s.Kind)).ToList());
        return new ServiceFile
        {
        Pages = !HasTable(connection, "service_page") ? [] :
            Rows(connection, $"SELECT istat_code, dataset_id, url, outcome, item_count, is_total, read_at, attempted_at, reason, problem, failures, reader_version, {(HasColumn(connection, "service_page", "year") ? "year" : "NULL")} FROM service_page ORDER BY istat_code, dataset_id")
                .Select(r => new ServicePage
                {
                    IstatCode = r.Text(0),
                    Dataset = r.Text(1),
                    Url = r.TextOrNull(2),
                    Outcome = r.TextOrNull(3),
                    Items = r.IntOrNull(4),
                    IsTotal = r.Int(5) != 0,
                    ReadAt = r.TimeOrNull(6),
                    AttemptedAt = r.TimeOrNull(7)!.Value,
                    Reason = r.TextOrNull(8),
                    Problem = r.TextOrNull(9),
                    Failures = r.Int(10),
                    ReaderVersion = r.Int(11),
                    Year = r.IntOrNull(12),
                    Places = places.GetValueOrDefault((r.Text(0), r.Text(1))) ?? [],
                })
                .ToList(),
        };
    }

    /// <summary>Empty for a database made before the figures of the national portals.</summary>
    public static PortalFile Portals(SqliteConnection connection)
    {
        if (!HasTable(connection, "portal"))
        {
            return new PortalFile();
        }

        var figures = Rows(connection, "SELECT portal_id, istat_code, dataset_id, item_count, period FROM portal_figure ORDER BY portal_id, istat_code, dataset_id")
            .Select(r => (Key: (r.Text(0), r.Text(1)), Figure: new PortalFigure(r.Text(2), r.IntOrNull(3), r.TextOrNull(4)))).ToLookup(f => f.Key, f => f.Figure);
        var pages = Rows(connection, "SELECT portal_id, istat_code, read_at, reader_version FROM portal_page ORDER BY portal_id, istat_code")
            .Select(r => (Portal: r.Text(0), Page: new PortalPage(r.Text(1), r.TimeOrNull(2)!.Value, r.Int(3), figures[(r.Text(0), r.Text(1))].ToList()))).ToLookup(p => p.Portal, p => p.Page, StringComparer.Ordinal);
        return new PortalFile
        {
            Portals = Rows(connection, "SELECT id, attempted_at, reason, problem, failures FROM portal ORDER BY id")
                .Select(r => new PortalState { Id = r.Text(0), AttemptedAt = r.TimeOrNull(1)!.Value, Reason = r.TextOrNull(2), Problem = r.TextOrNull(3), Failures = r.Int(4), Municipalities = pages[r.Text(0)].ToList() }).ToList(),
        };
    }

    /// <summary>Empty for a database made before the national lists.</summary>
    public static NationalFile National(SqliteConnection connection)
    {
        if (!HasTable(connection, "national_source"))
        {
            return new NationalFile();
        }

        var counts = Rows(connection, $"SELECT source_id, istat_code, kind, item_count, {(HasColumn(connection, "national_count", "edition") ? "edition" : "NULL")}, {(HasColumn(connection, "national_count", "code") ? "code, read_at" : "NULL, NULL")} FROM national_count ORDER BY source_id, istat_code, kind")
            .Select(r => (Source: r.Text(0), Count: new NationalCount(r.Text(1), r.Text(2), r.Int(3), r.DateOrNull(4), r.TextOrNull(5), r.TimeOrNull(6)))).ToLookup(c => c.Source, c => c.Count, StringComparer.Ordinal);
        return new NationalFile
        {
            Sources = Rows(connection, $"""
                SELECT id, dataset_id, title, title_it, address, publisher, license, landing_page, attempted_at, reason, problem, failures,
                       reader_version, read_at, data_date, bytes, item_count, items_elsewhere,
                       {(HasColumn(connection, "national_source", "municipality_page") ? "municipality_page" : "NULL")},
                       {(HasColumn(connection, "national_source", "region") ? "region" : "NULL")}
                FROM national_source ORDER BY id
                """)
                .Select(r => new NationalSourceState
                {
                    Id = r.Text(0),
                    Dataset = r.Text(1),
                    Title = r.Text(2),
                    TitleIt = r.TextOrNull(3),
                    Address = r.Text(4),
                    Publisher = r.Text(5),
                    License = r.TextOrNull(6),
                    LandingPage = r.Text(7),
                    AttemptedAt = r.TimeOrNull(8)!.Value,
                    Reason = r.TextOrNull(9),
                    Problem = r.TextOrNull(10),
                    Failures = r.Int(11),
                    ReaderVersion = r.Int(12),
                    ReadAt = r.TimeOrNull(13),
                    DataDate = r.DateOrNull(14),
                    Bytes = r.LongOrNull(15),
                    ItemCount = r.Int(16),
                    ItemsElsewhere = r.Int(17),
                    MunicipalityPage = r.TextOrNull(18),
                    Region = r.TextOrNull(19),
                    Municipalities = counts[r.Text(0)].ToList(),
                })
                .ToList(),
        };
    }

    /// <summary>Empty for a database made before the bus timetables.</summary>
    public static TransitFile Transit(SqliteConnection connection)
    {
        if (!HasTable(connection, "transit_feed"))
        {
            return new TransitFile();
        }

        var services = Rows(connection, "SELECT feed_id, istat_code, stop_count, route_count, local_route_count FROM transit_service ORDER BY feed_id, istat_code")
            .Select(r => (Feed: r.Text(0), Service: new TransitService(r.Text(1), r.Int(2), r.Int(3), r.Int(4)))).ToLookup(s => s.Feed, s => s.Service, StringComparer.Ordinal);
        return new TransitFile
        {
            Realtime = !HasTable(connection, "transit_realtime") ? [] :
                Rows(connection, "SELECT feed_id, kind, address, license, landing_page, attempted_at, reason, problem, failures, answered_at, format, data_at, item_count, open_to_pages FROM transit_realtime ORDER BY feed_id, kind")
                .Select(r => new RealtimeState
                {
                    FeedId = r.Text(0),
                    Kind = r.Text(1),
                    Address = r.Text(2),
                    License = r.TextOrNull(3),
                    LandingPage = r.TextOrNull(4),
                    AttemptedAt = r.TimeOrNull(5)!.Value,
                    Reason = r.TextOrNull(6),
                    Problem = r.TextOrNull(7),
                    Failures = r.Int(8),
                    AnsweredAt = r.TimeOrNull(9),
                    Format = r.TextOrNull(10),
                    DataAt = r.TimeOrNull(11),
                    ItemCount = r.Int(12),
                    OpenToPages = r.Int(13) == 1,
                })
                .ToList(),
            Feeds = Rows(connection, """
                SELECT id, address, publisher, publisher_type, license, landing_page, attempted_at, reason, problem, failures,
                       reader_version, read_at, bytes, last_modified, valid_from, valid_until, stop_count, route_count, stops_elsewhere
                FROM transit_feed ORDER BY id
                """)
                .Select(r => new TransitFeedState
                {
                    Id = r.Text(0),
                    Address = r.Text(1),
                    Publisher = r.Text(2),
                    PublisherType = r.Text(3),
                    License = r.TextOrNull(4),
                    LandingPage = r.TextOrNull(5),
                    AttemptedAt = r.TimeOrNull(6)!.Value,
                    Reason = r.TextOrNull(7),
                    Problem = r.TextOrNull(8),
                    Failures = r.Int(9),
                    ReaderVersion = r.Int(10),
                    ReadAt = r.TimeOrNull(11),
                    Bytes = r.LongOrNull(12),
                    LastModified = r.TimeOrNull(13),
                    ValidFrom = r.DateOrNull(14),
                    ValidUntil = r.DateOrNull(15),
                    StopCount = r.Int(16),
                    RouteCount = r.Int(17),
                    StopsElsewhere = r.Int(18),
                    Municipalities = services[r.Text(0)].ToList(),
                })
                .ToList(),
        };
    }

    /// <summary>In the order they were written.</summary>
    public static List<ChangeRow> Changes(SqliteConnection connection) =>
        Rows(connection, "SELECT run_id, at, entity, istat_code, dataset_id, url, field, old_value, new_value FROM change LEFT JOIN url ON url.id = url_id ORDER BY change.id")
            .Select(r => new ChangeRow(r.LongOrNull(0), r.TimeOrNull(1)!.Value, r.Text(2), r.TextOrNull(3), r.TextOrNull(4), r.TextOrNull(5), r.Text(6), r.TextOrNull(7), r.TextOrNull(8))).ToList();

    /// <summary>The value of a metric at a date: the last row up to it.</summary>
    public static Dictionary<(string IstatCode, string Method, string Metric), List<(string Date, double? Value)>> ScoreHistory(SqliteConnection connection)
    {
        var history = new Dictionary<(string, string, string), List<(string, double?)>>();
        foreach (var r in Rows(connection, "SELECT istat_code, method_version, metric, date, value FROM score_history ORDER BY istat_code, method_version, metric, date"))
        {
            var key = (r.Text(0), r.Text(1), r.Text(2));
            if (!history.TryGetValue(key, out var values))
            {
                history[key] = values = [];
            }

            values.Add((r.Text(3), r.NumberOrNull(4)));
        }

        return history;
    }

    private static List<Edition> Editions(IEnumerable<(string? Period, string Status, string? Url, string? Format, string? Publisher)> files)
    {
        // The files of an edition follow one another: a new period, or a new status, is a new edition.
        var editions = new List<(string Period, string Status, List<Distribution> Files)>();
        foreach (var f in files)
        {
            if (editions.Count == 0 || editions[^1].Period != f.Period || editions[^1].Status != f.Status)
            {
                editions.Add((f.Period!, f.Status, []));
            }

            if (f.Url is not null)
            {
                editions[^1].Files.Add(new Distribution(f.Url, f.Format));
            }
        }

        return editions.Select(e => new Edition
        {
            Period = Period.TryParse(e.Period, out var period) ? period : throw new InvalidDataException($"'{e.Period}' is not a period"),
            Status = Enum<DatasetStatus>(e.Status),
            Distributions = e.Files,
        }).ToList();
    }

    private static ScoreComponent? Points(Row r, int column) => r.NumberOrNull(column) is { } points ? new ScoreComponent(points, 0) : null;

    private static T Enum<T>(string text)
        where T : struct, Enum =>
        EnumText.TryParse<T>(text, out var value) ? value : throw new InvalidDataException($"'{text}' is not a {typeof(T).Name}");

    private static DateTimeOffset? Time(string? text) =>
        text is null ? null : DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    private static IEnumerable<Row> Rows(SqliteConnection connection, string sql)
    {
        using var command = new SqliteCommand(sql, connection);
        using var reader = command.ExecuteReader();
        var row = new Row(reader);
        while (reader.Read())
        {
            yield return row;
        }
    }

    /// <summary>The current row of a query, by column number.</summary>
    private sealed class Row(SqliteDataReader reader)
    {
        public string Text(int i) => reader.GetString(i);

        public string? TextOrNull(int i) => reader.IsDBNull(i) ? null : reader.GetString(i);

        public int Int(int i) => reader.GetInt32(i);

        public int? IntOrNull(int i) => reader.IsDBNull(i) ? null : reader.GetInt32(i);

        public long Long(int i) => reader.GetInt64(i);

        public long? LongOrNull(int i) => reader.IsDBNull(i) ? null : reader.GetInt64(i);

        public double? NumberOrNull(int i) => reader.IsDBNull(i) ? null : reader.GetDouble(i);

        public bool Flag(int i) => reader.GetInt64(i) != 0;

        public DateTimeOffset? TimeOrNull(int i) => Time(TextOrNull(i));

        public DateOnly? DateOrNull(int i) => TextOrNull(i) is { } text ? DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null;

        public List<string>? List(int i)
        {
            if (TextOrNull(i) is not { } text)
            {
                return null;
            }

            using var json = JsonDocument.Parse(text);
            return json.RootElement.EnumerateArray().Select(v => v.GetString()!).ToList();
        }

        public Dictionary<string, bool?> Flags(int i)
        {
            if (TextOrNull(i) is not { } text)
            {
                return [];
            }

            using var json = JsonDocument.Parse(text);
            return json.RootElement.EnumerateObject().ToDictionary(
                p => p.Name, p => p.Value.ValueKind == JsonValueKind.Null ? (bool?)null : p.Value.GetBoolean(), StringComparer.Ordinal);
        }
    }
}
