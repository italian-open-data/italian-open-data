-- The public contract of the index's data: see docs/STORAGE.md before changing anything here.
-- Codes are text (071020 keeps its zero), dates are ISO 8601 in UTC, lists are JSON.

PRAGMA user_version = 1;

-- What this version is: schema_version, method_version, catalog_version, platforms_version, sections_version,
-- built_at, source_commit, reference_date, and when each part was last read: survey_updated_at,
-- discoveries_updated_at, links_updated_at. "excerpt" is there only in a copy with a few municipalities.
CREATE TABLE meta (
  key   TEXT PRIMARY KEY,
  value TEXT NOT NULL
) WITHOUT ROWID;

-- One update. finished_at is null for a run that stopped.
CREATE TABLE run (
  id            INTEGER PRIMARY KEY,
  started_at    TEXT NOT NULL,
  finished_at   TEXT,
  source_commit TEXT
);

-- Where the time of an update goes: one row for each step that learned something.
CREATE TABLE run_step (
  run_id      INTEGER NOT NULL REFERENCES run,
  step        TEXT NOT NULL,                    -- survey, discover, apply, transit, check…; discover_slow, check_slow: the slow platforms, during the others
  started_at  TEXT NOT NULL,
  finished_at TEXT NOT NULL,                    -- the end of the work: saving the database comes after
  due         INTEGER,                          -- municipalities or links to read; null for a step that counts nothing
  done        INTEGER,
  failed      INTEGER,                          -- of those done: no answer, or an error of the server
  left_alone  INTEGER,                          -- of those due: not asked for, their provider refuses or does not answer
  PRIMARY KEY (run_id, started_at, step)
) WITHOUT ROWID;

-- ---- Places and catalog ----

CREATE TABLE region (
  istat_code TEXT PRIMARY KEY,
  name       TEXT NOT NULL
) WITHOUT ROWID;

CREATE TABLE province (
  istat_code  TEXT PRIMARY KEY,
  region_code TEXT NOT NULL REFERENCES region,
  name        TEXT NOT NULL,
  code        TEXT                              -- FG
) WITHOUT ROWID;

CREATE TABLE municipality (
  istat_code           TEXT PRIMARY KEY,
  province_code        TEXT NOT NULL REFERENCES province,
  name                 TEXT NOT NULL,
  ipa_code             TEXT,
  size_class           TEXT NOT NULL,           -- small, medium, large
  population           INTEGER,
  population_year      INTEGER,
  population_source    TEXT,
  website              TEXT,
  transparency_section TEXT,
  open_data_portal     TEXT,
  federated_catalogs   TEXT,                    -- JSON list
  services             TEXT                     -- JSON: {"urban_public_transport": true}
) WITHOUT ROWID;

-- A copy of catalog/expected.yaml, so that the database can be read by itself.
CREATE TABLE dataset (
  id                          TEXT PRIMARY KEY, -- A01
  category                    TEXT NOT NULL,
  title                       TEXT NOT NULL,
  title_it                    TEXT,
  priority                    TEXT NOT NULL,
  frequency                   TEXT NOT NULL,
  holder                      TEXT NOT NULL,
  legal_basis                 TEXT,
  counts_for_publication_index INTEGER NOT NULL
) WITHOUT ROWID;

-- ---- What the program found ----

-- The last survey of each municipality: its platform, and whether a program may read it.
CREATE TABLE survey (
  istat_code               TEXT PRIMARY KEY REFERENCES municipality,
  listed_name              TEXT,                -- the name in IndicePA, when it is not the municipality's
  surveyed_at              TEXT NOT NULL,
  result                   TEXT NOT NULL,
  reason                   TEXT,
  problem                  TEXT,
  failures                 INTEGER NOT NULL DEFAULT 0,
  website_listed           TEXT,                -- as written in IndicePA
  website                  TEXT,                -- after redirects
  website_http_status      INTEGER,
  website_platform         TEXT,
  website_generator        TEXT,
  website_server           TEXT,
  website_dns              TEXT,                -- JSON list
  transparency_url         TEXT,
  transparency_http_status INTEGER,
  transparency_platform    TEXT,
  transparency_generator   TEXT,
  transparency_dns         TEXT,                -- JSON list
  adapter                  TEXT,                -- none, planned, available
  platforms_version        TEXT
) WITHOUT ROWID;

-- The last discovery of each municipality.
CREATE TABLE discovery (
  istat_code       TEXT PRIMARY KEY REFERENCES municipality,
  listed_name      TEXT,                        -- as in survey
  discovered_at    TEXT NOT NULL,
  platform         TEXT NOT NULL,
  transparency_url TEXT,
  reason           TEXT,
  problem          TEXT,
  failures         INTEGER NOT NULL DEFAULT 0,
  reader_version   INTEGER NOT NULL DEFAULT 1
) WITHOUT ROWID;

-- How far the discovery got for one dataset.
CREATE TABLE finding (
  istat_code              TEXT NOT NULL REFERENCES discovery ON DELETE CASCADE,
  dataset_id              TEXT NOT NULL REFERENCES dataset,
  outcome                 TEXT NOT NULL,
  section_urls            TEXT NOT NULL,        -- JSON list
  note                    TEXT,
  without_period_withheld INTEGER NOT NULL DEFAULT 0,
  withheld_formats        TEXT,                 -- JSON list
  read_at                 TEXT,                 -- when it was read alone, after the rest of the municipality (NULL: with the rest)
  PRIMARY KEY (istat_code, dataset_id)
) WITHOUT ROWID;

CREATE TABLE edition (
  istat_code       TEXT NOT NULL,
  dataset_id       TEXT NOT NULL,
  period           TEXT NOT NULL,               -- 2026, 2026-Q1, current
  position         INTEGER NOT NULL,            -- 0 is the latest
  whole_year       INTEGER NOT NULL DEFAULT 0,
  withheld         INTEGER NOT NULL DEFAULT 0,
  item_count       INTEGER NOT NULL,
  files_not_loaded INTEGER NOT NULL DEFAULT 0,
  PRIMARY KEY (istat_code, dataset_id, period),
  FOREIGN KEY (istat_code, dataset_id) REFERENCES finding ON DELETE CASCADE
) WITHOUT ROWID;

-- One item of a section. period is null when the title does not say it.
CREATE TABLE publication (
  id           INTEGER PRIMARY KEY,
  istat_code   TEXT NOT NULL,
  dataset_id   TEXT NOT NULL,
  period       TEXT,
  title        TEXT NOT NULL,
  published_on TEXT,
  FOREIGN KEY (istat_code, dataset_id) REFERENCES finding ON DELETE CASCADE
);
CREATE INDEX publication_finding ON publication (istat_code, dataset_id, period);

-- Every address, written once. It is searched by hash: an index on the address itself would weigh as much as the
-- addresses. hash = the first 8 bytes of the SHA-256 of the address, as a signed big-endian integer; always compare
-- the address too.
CREATE TABLE url (
  id   INTEGER PRIMARY KEY,
  hash INTEGER NOT NULL,
  url  TEXT NOT NULL
);
CREATE INDEX url_hash ON url (hash);

CREATE TABLE document (
  publication_id INTEGER NOT NULL REFERENCES publication ON DELETE CASCADE,
  position       INTEGER NOT NULL,
  url_id         INTEGER NOT NULL REFERENCES url,
  name           TEXT,                          -- null when it is the title of the publication
  format         TEXT,
  PRIMARY KEY (publication_id, position)
) WITHOUT ROWID;
CREATE INDEX document_url ON document (url_id);

-- ---- The records: what the index says, corrections included ----

CREATE TABLE record (
  istat_code   TEXT NOT NULL REFERENCES municipality,
  dataset_id   TEXT NOT NULL REFERENCES dataset,
  origin       TEXT NOT NULL CHECK (origin IN ('program', 'person')),
  status       TEXT NOT NULL,                   -- published, missing, not_applicable, to_verify
  holder       TEXT,
  landing_page TEXT,
  license      TEXT,
  documented   INTEGER NOT NULL DEFAULT 0,
  verified_by  TEXT,                            -- a GitHub handle; null for the program, or if not signed
  verified_on  TEXT,
  notes        TEXT,
  held_since   TEXT,                            -- the first reading that found less than the record lists: it stays until a second one says the same
  PRIMARY KEY (istat_code, dataset_id)
) WITHOUT ROWID;

-- The files of a record: the ones whose links are checked, at most 3 per period for the program's records.
-- publisher is set for a source other than the municipality; period is then null.
CREATE TABLE record_file (
  istat_code      TEXT NOT NULL,
  dataset_id      TEXT NOT NULL,
  position        INTEGER NOT NULL,
  period          TEXT,
  status          TEXT NOT NULL DEFAULT 'published',
  url_id          INTEGER REFERENCES url,       -- null for an edition that is missing
  declared_format TEXT,
  publisher       TEXT,
  PRIMARY KEY (istat_code, dataset_id, position),
  FOREIGN KEY (istat_code, dataset_id) REFERENCES record ON DELETE CASCADE
) WITHOUT ROWID;
CREATE INDEX record_file_url ON record_file (url_id);

-- The last check of each link that a record or a discovery still lists.
CREATE TABLE link (
  url_id          INTEGER PRIMARY KEY REFERENCES url,
  first_seen_at   TEXT NOT NULL,
  last_checked_at TEXT NOT NULL,
  outcome         TEXT NOT NULL,
  reason          TEXT,
  problem         TEXT,
  detail          TEXT,
  failures        INTEGER NOT NULL DEFAULT 0,
  failing_since   TEXT,
  http_status     INTEGER,
  final_url       TEXT,
  content_type    TEXT,
  detected_format TEXT,
  bytes           INTEGER,
  sha256          BLOB,
  etag            TEXT,
  last_modified   TEXT,
  last_changed_at TEXT
);

-- ---- Bus timetables: where the official GTFS files are and what they cover, never the timetables themselves ----

-- The feeds of catalog/transit-feeds.yaml. After a failure, what is below read_at is still of the last good reading.
CREATE TABLE transit_feed (
  id              TEXT PRIMARY KEY,
  address         TEXT NOT NULL,                -- of the GTFS file; the current edition's, when it changes
  publisher       TEXT NOT NULL,
  publisher_type  TEXT NOT NULL,                -- operator, municipality, region
  license         TEXT,                         -- null when we found none stated
  landing_page    TEXT,
  attempted_at    TEXT NOT NULL,
  reason          TEXT,
  problem         TEXT,
  failures        INTEGER NOT NULL DEFAULT 0,
  reader_version  INTEGER NOT NULL,
  read_at         TEXT,                         -- null: never read
  bytes           INTEGER,
  last_modified   TEXT,                         -- as the server says
  valid_from      TEXT,                         -- the first and the last day with a bus
  valid_until     TEXT,
  stop_count      INTEGER NOT NULL,             -- stops where a bus calls
  route_count     INTEGER NOT NULL,             -- lines, as the publisher divides them
  stops_elsewhere INTEGER NOT NULL              -- stops in no Italian municipality
) WITHOUT ROWID;

-- What a feed has in a municipality. The same stop can be in the feeds of two operators: do not add them up.
CREATE TABLE transit_service (
  istat_code        TEXT NOT NULL REFERENCES municipality,
  feed_id           TEXT NOT NULL REFERENCES transit_feed ON DELETE CASCADE,
  stop_count        INTEGER NOT NULL,
  route_count       INTEGER NOT NULL,           -- lines with at least a stop here
  local_route_count INTEGER NOT NULL,           -- of these, the ones with no stop in another municipality
  PRIMARY KEY (istat_code, feed_id)
) WITHOUT ROWID;
CREATE INDEX transit_service_feed ON transit_service (feed_id);

-- The live data (GTFS-Realtime) that go with a timetable: where to ask for them, and whether they answer. Never a bus,
-- a trip or a position. After a failure, what is below answered_at is still of the last good answer.
CREATE TABLE transit_realtime (
  feed_id         TEXT NOT NULL REFERENCES transit_feed ON DELETE CASCADE,
  kind            TEXT NOT NULL,                -- vehicle_positions, trip_updates, service_alerts
  address         TEXT NOT NULL,
  license         TEXT,                         -- null when we found none stated
  landing_page    TEXT,
  attempted_at    TEXT NOT NULL,
  reason          TEXT,
  problem         TEXT,
  failures        INTEGER NOT NULL DEFAULT 0,
  answered_at     TEXT,                         -- null: never
  format          TEXT,                         -- GTFS-RT (binary) or JSON
  data_at         TEXT,                         -- the newest time in the answer
  item_count      INTEGER NOT NULL,             -- buses, trips or notices in it: none at night is no fault
  open_to_pages   INTEGER NOT NULL,             -- 1: the page of another site can read it by itself (CORS)
  PRIMARY KEY (feed_id, kind)
) WITHOUT ROWID;

-- ---- National lists: where they are and how much each has in a municipality, never the lists themselves ----

-- The lists of catalog/national-sources.yaml. After a failure, what is below read_at is still of the last good reading.
CREATE TABLE national_source (
  id              TEXT PRIMARY KEY,
  dataset_id      TEXT NOT NULL REFERENCES dataset, -- the dataset it answers to
  title           TEXT NOT NULL,
  title_it        TEXT,
  address         TEXT NOT NULL,                -- of the last edition found
  publisher       TEXT NOT NULL,
  license         TEXT,                         -- null when we found none stated
  landing_page    TEXT NOT NULL,
  attempted_at    TEXT NOT NULL,
  reason          TEXT,
  problem         TEXT,
  failures        INTEGER NOT NULL DEFAULT 0,
  reader_version  INTEGER NOT NULL,
  read_at         TEXT,                         -- null: never read
  data_date       TEXT,                         -- the day the publisher gives to the data; 31 December for a whole year; null: it gives none
  bytes           INTEGER,
  item_count      INTEGER NOT NULL,             -- everything counted, in Italy
  items_elsewhere INTEGER NOT NULL,             -- of these, the ones in no municipality of the index
  municipality_page TEXT,                       -- the page of one municipality: {region} (2 digits), {istat} (6), {istat_number}
                                                -- (without the zeros in front) and {code} stand for its codes
  region          TEXT                          -- the only region, or autonomous province, the list is about; null: all of Italy
) WITHOUT ROWID;

-- No row, for a list that was read: the list has nothing in that municipality. It is not an answer for the list of one region, nor for
-- traffic_cameras: a municipality can have a zone without them.
CREATE TABLE national_count (
  istat_code      TEXT NOT NULL REFERENCES municipality,
  source_id       TEXT NOT NULL REFERENCES national_source ON DELETE CASCADE,
  kind            TEXT NOT NULL,                -- pharmacy, dispensary; nursery, primary, lower_secondary, upper_secondary;
                                                -- residents; employees; project_paid, project_running; fuel_station, motorway_fuel_station;
                                                -- tender_call, tender_award (of the last year); market, market_undated;
                                                -- hotspot_working, hotspot_faulty, hotspot_unknown;
                                                -- parking: areas that tell their free places in real time, never how many;
                                                -- charging_station: places where cars are charged, the same way;
                                                -- defibrillator_always (reached at any hour), defibrillator (not said);
                                                -- traffic_cameras: allowed to watch its limited traffic zone with them;
                                                -- waste: whose the figures are: own, group (several together), former (before a merger);
                                                -- vote: the municipality voted; report: years with a report, on its own page;
                                                -- calendar: of the waste collection, one for each zone: no row is no answer
  item_count      INTEGER NOT NULL,
  edition         TEXT,                         -- vote: the last day the municipality is in; its file has this day in place
                                                -- of data_date in national_source.address; report: 31 December of the last year;
                                                -- calendar: 31 December of its year, null when the page does not say
  code            TEXT,                         -- the publisher's code of the municipality, {code} in national_source.municipality_page;
                                                -- calendar: what leads to it there, null when there are several
  read_at         TEXT,                         -- of a report, when that page was read; null: not yet, and the count says nothing
  PRIMARY KEY (istat_code, source_id, kind)
) WITHOUT ROWID;
CREATE INDEX national_count_source ON national_count (source_id);

-- ---- National portals: how much each has for a municipality, never the data ----

-- The portals of catalog/portals.yaml. After a failure, what is known of the municipalities is still of the last good reading.
CREATE TABLE portal (
  id              TEXT PRIMARY KEY,
  attempted_at    TEXT NOT NULL,
  reason          TEXT,
  problem         TEXT,
  failures        INTEGER NOT NULL DEFAULT 0
) WITHOUT ROWID;

-- The municipalities whose file was read, and when.
CREATE TABLE portal_page (
  istat_code      TEXT NOT NULL REFERENCES municipality,
  portal_id       TEXT NOT NULL REFERENCES portal ON DELETE CASCADE,
  read_at         TEXT NOT NULL,
  reader_version  INTEGER NOT NULL,
  PRIMARY KEY (istat_code, portal_id)
) WITHOUT ROWID;

-- No row, for a municipality whose file was read: the portal has nothing about that dataset there.
CREATE TABLE portal_figure (
  istat_code      TEXT NOT NULL REFERENCES municipality,
  portal_id       TEXT NOT NULL REFERENCES portal ON DELETE CASCADE,
  dataset_id      TEXT NOT NULL REFERENCES dataset,
  item_count      INTEGER,                      -- null: nothing to count
  period          TEXT,                         -- 2026, 2026-12 or 2026-12-26; null: it does not say
  PRIMARY KEY (istat_code, portal_id, dataset_id)
) WITHOUT ROWID;

-- ---- Pages of services on the municipality's site: where they are and how much they list, never what ----

-- Places (B04), events (B07) and the waste calendar (B03), read by `iod services`. After a failure, what is read_at and before is still of the last good reading.
CREATE TABLE service_page (
  istat_code      TEXT NOT NULL REFERENCES municipality,
  dataset_id      TEXT NOT NULL REFERENCES dataset,
  url             TEXT,                         -- null when the site has no link to it; for the waste calendar, it can be a file or a page of the operator
  outcome         TEXT,                         -- found, empty, unclear, no_link; null: never read
  item_count      INTEGER,                      -- null, with "found": it lists some, and we cannot count them
  is_total        INTEGER NOT NULL,             -- 1: the page says how many; 0: the ones on its first screen, there can be more
  read_at         TEXT,
  attempted_at    TEXT NOT NULL,
  reason          TEXT,
  problem         TEXT,
  failures        INTEGER NOT NULL DEFAULT 0,
  reader_version  INTEGER NOT NULL,
  year            INTEGER,                      -- of the waste calendar; null when the site does not say
  PRIMARY KEY (istat_code, dataset_id)
) WITHOUT ROWID;

-- Where the site speaks of the places people look for: never their names, nor their hours.
CREATE TABLE service_place (
  istat_code      TEXT NOT NULL,
  dataset_id      TEXT NOT NULL,
  kind            TEXT NOT NULL,                -- cemetery, library, town_hall, recycling_centre, sports, museum, theatre, park; with the waste calendar (B03), recycling_centre and bulky_waste
  url             TEXT NOT NULL,                -- the sheet when there is one; with several, the page of the kind, or the list
  item_count      INTEGER,                      -- null: the site shows only some
  year            INTEGER,                      -- of a notice about the waste; null for a page that lasts
  PRIMARY KEY (istat_code, dataset_id, kind),
  FOREIGN KEY (istat_code, dataset_id) REFERENCES service_page ON DELETE CASCADE
) WITHOUT ROWID;

-- ---- Scores: computed again at every update ----

CREATE TABLE score (
  istat_code              TEXT NOT NULL REFERENCES municipality,
  dataset_id              TEXT NOT NULL REFERENCES dataset,
  status                  TEXT NOT NULL,        -- as in record, or unreadable
  score                   REAL,
  availability            REAL,
  format                  REAL,
  timeliness              REAL,
  completeness            REAL,
  license                 REAL,
  expected_latest_period  TEXT,
  expected_latest_due_date TEXT,
  latest_listed_period    TEXT,
  latest_available_period TEXT,
  best_format             TEXT,
  format_class            TEXT,
  links_total             INTEGER NOT NULL,
  links_working           INTEGER NOT NULL,
  available_anywhere      INTEGER NOT NULL,
  actions                 TEXT,                 -- JSON list
  PRIMARY KEY (istat_code, dataset_id)
) WITHOUT ROWID;

CREATE TABLE municipality_score (
  istat_code        TEXT PRIMARY KEY REFERENCES municipality,
  publication_index REAL,
  coverage_index    REAL,
  census_progress   REAL,
  category_a        REAL,
  category_b        REAL,
  category_c        REAL,
  links_total       INTEGER NOT NULL,
  links_working     INTEGER NOT NULL
) WITHOUT ROWID;

-- ---- History: only what changed ----

-- A row when a value differs from the one before; the value holds until the next row. null: no longer assessed.
CREATE TABLE score_history (
  istat_code     TEXT NOT NULL REFERENCES municipality,
  metric         TEXT NOT NULL,                 -- publication_index, coverage_index, links_working_pct…
  date           TEXT NOT NULL,
  method_version TEXT NOT NULL,
  value          REAL,
  PRIMARY KEY (istat_code, metric, date, method_version)
) WITHOUT ROWID;

-- What appeared, changed or disappeared. Never a title or the name of a file. For a link, the municipality and the
-- dataset are the first ones that list it.
CREATE TABLE change (
  id         INTEGER PRIMARY KEY,
  run_id     INTEGER REFERENCES run,            -- null for what comes from the old files
  at         TEXT NOT NULL,
  entity     TEXT NOT NULL,                     -- survey, edition, record, link
  istat_code TEXT REFERENCES municipality,
  dataset_id TEXT REFERENCES dataset,
  url_id     INTEGER REFERENCES url ON DELETE CASCADE,
  field      TEXT NOT NULL,                     -- transparency_platform, period, status, outcome, sha256… (docs/STORAGE.md)
  old_value  TEXT,                              -- null: it appeared
  new_value  TEXT                               -- null: it disappeared
);
CREATE INDEX change_municipality ON change (istat_code, at);
CREATE INDEX change_url ON change (url_id);
