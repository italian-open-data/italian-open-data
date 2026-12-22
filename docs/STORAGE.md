# Storage

*Decided on 2026-12-22. Not built yet: until the switch (step 4 below) the files in the repository are the source.*
*[Italiano](it/ARCHIVIAZIONE.md)*

How the index keeps its data: milestone 2 of the [roadmap](ROADMAP.md).

## The decision

| What | Where | Who writes it |
|---|---|---|
| **Collected data**: survey, discoveries, records, links, scores, history | One **SQLite** database, published on **GitHub Releases** | The update (`update.yml`) only |
| **Code, catalog, corrections** made by people | Text files in git | People, with a pull request |
| **Site, CSV files, one JSON per municipality** | Built from the database at every update | Nobody by hand |

Everyone reads the same data: the GitHub page, the portal, the REST API, the game. The database is never
committed to git.

### Why

Measured on 2026-12-22:

- 212,799 of the 236,790 YAML records (90%) are empty templates; 63 were verified by a person.
- 99.4% of the addresses in the records are also in `discoveries/`.
- An update adds about 4 MB to the git history even when little changed: in one, 34 records changed and all the
  7,893 municipality pages were rewritten, mostly for the date.
- On 21 and 22 December the history grew by 56–61 MB a day, compressed.

### Why not the database in git

GitHub refuses files over 100 MB, and git would keep every version for ever. A release takes files up to 2 GB, with
no limit on total size or traffic, and old versions can be deleted.

### What we give up

- **The line-by-line history in git.** The `change` table replaces it.
- **Editing a record in place.** A person writes a correction instead (below).
- **The municipality pages on GitHub.** The site has them (milestone 3).

## The update

1. Download the latest database; check its SHA-256 and its schema version.
2. Load the catalog and the corrections from git.
3. Survey, discover, check the links: only what is due, as today. Only the rows that changed are written.
4. Compute the scores.
5. Check the database (below), then publish it.
6. Build and publish the site, the CSV files and the JSON files.

Two updates never run together: the workflow's `concurrency` group already prevents it.

**A run can last more than 4 hours**, so it also publishes after each long step (survey, discovery, links). A run
that stops loses only the step it was in.

### Checks before publishing

Any failure stops the publication, leaves the previous version as the latest and opens an issue:

- `PRAGMA integrity_check` and `PRAGMA foreign_key_check` find nothing;
- no municipality is missing;
- records, documents and links are not more than 5% fewer than in the previous version. A person can allow a larger
  drop, for a run started by hand.

The 5% is a starting value, to adjust during the trial.

### Releases and copies

- Each version is a new release, `data-YYYYMMDD-HHMM`. It is a draft until every file is uploaded, and only then
  becomes the latest: nobody downloads half a version.
- The latest version always has the same address:
  `https://github.com/italian-open-data/italian-open-data/releases/latest/download/italian-open-data.sqlite.gz`
- Files: `italian-open-data.sqlite.gz`, `municipalities.csv.gz`, `scores.csv.gz`, `documents.csv.gz`, `SHA256SUMS`.
- Kept: every version of the last 2 days, one a day for 30 days, one a month for ever. The others are deleted with
  their tag.
- Releases of the code, if there will be any, must not be marked as the latest.

GitHub turns off scheduled workflows in a public repository after 60 days without activity. When the update no
longer commits data, something else must count as activity: a short monthly summary committed to git
(`history/2026-12.md`) does it, and is a history anyone can read.

## Corrections

One file per municipality, only for the municipalities that have one: `corrections/071020.yaml`. The program never
writes these files, so a pull request never conflicts with an update.

```yaml
istat_code: "071020"
municipality:                    # only the fields to correct
  services:
    urban_public_transport: true
datasets:
  A01:                           # the whole record, with the fields of schema/dataset.schema.json
    status: published
    landing_page: https://www.example.it/bilanci
    editions:
      - period: "2026"
        distributions:
          - url: https://www.example.it/bilancio-2026.csv
            declared_format: CSV
    curation:
      verified_by: "@github-handle"
      verified_on: 2026-12-22
      notes: null
```

- **A correction wins** over what the program found, and replaces the whole record of that dataset, as a verified
  record does today.
- **It does not hide news.** If the program finds a newer period, the correction stays and goes in the list of
  records to review.
- **Removing it** gives the record back to the program at the next update.

The first corrections are the 63 records verified in December (Foggia, Cerignola, Stornara) and the fields written by
hand in the `municipality.yaml` of the same three.

## Personal data

The rules do not change: no personal data, never the *albo pretorio*, never copies of the municipalities' files. A
database with a history and dated copies needs three more:

- `change` never holds titles or names of files, only codes, dates, outcomes and the number of the address.
- If personal data get in by mistake, the rows are deleted, the file is rewritten (`VACUUM`) and **every published
  copy that holds them** is corrected or deleted, monthly ones included.
- What was removed must not come back at the next reading: the filter that let it through is corrected first.

## The schema

Version 1. Names are in English, codes are text (`071020` keeps its zero), dates are ISO 8601 in UTC, lists are JSON.
The values of `outcome`, `reason` and `status` are those of the files of today.

A dataset with no row in `record` is still to verify: the empty templates disappear.

```sql
PRAGMA user_version = 1;

-- What this version is: schema_version, method_version, catalog_version, platforms_version, sections_version,
-- built_at, source_commit, reference_date.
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
  PRIMARY KEY (istat_code, dataset_id)
) WITHOUT ROWID;

CREATE TABLE edition (
  istat_code       TEXT NOT NULL,
  dataset_id       TEXT NOT NULL,
  period           TEXT NOT NULL,               -- 2026, 2026-Q1, current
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
  verified_by  TEXT,                            -- a GitHub handle, null for the program
  verified_on  TEXT,
  notes        TEXT,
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

-- The last check of each link.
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

-- A row when a value differs from the one before; the value holds until the next row.
CREATE TABLE score_history (
  istat_code     TEXT NOT NULL REFERENCES municipality,
  metric         TEXT NOT NULL,                 -- publication_index, coverage_index, links_working_pct…
  date           TEXT NOT NULL,
  method_version TEXT NOT NULL,
  value          REAL,
  PRIMARY KEY (istat_code, metric, date, method_version)
) WITHOUT ROWID;

-- What appeared, changed or disappeared. Never a title or the name of a file.
CREATE TABLE change (
  id         INTEGER PRIMARY KEY,
  run_id     INTEGER REFERENCES run,            -- null for what comes from the old files
  at         TEXT NOT NULL,
  entity     TEXT NOT NULL,                     -- survey, edition, record, link
  istat_code TEXT REFERENCES municipality,
  dataset_id TEXT REFERENCES dataset,
  url_id     INTEGER REFERENCES url ON DELETE CASCADE,
  field      TEXT NOT NULL,                     -- transparency_platform, period, status, outcome, sha256…
  old_value  TEXT,                              -- null: it appeared
  new_value  TEXT                               -- null: it disappeared
);
CREATE INDEX change_municipality ON change (istat_code, at);
CREATE INDEX change_url ON change (url_id);
```

Every check updates `link.last_checked_at`; `change` gets a row only when the outcome or the content differs.

### Versions of the schema

The tables and columns above are the public contract (see *Decision: the index stays independent* in
[VISION.md](VISION.md)).

- `PRAGMA user_version` holds the number. A program that reads the database checks it and stops if it does not know it.
- A new table or column does not change the number: read columns by name, never `SELECT *` by position.
- Removing or renaming something, or changing its meaning, raises the number and is announced before.

## Weight

The schema was tried on 2026-12-22 with all the data of the repository: every field of the files it replaces has a
place or can be computed from the others, and the integrity checks pass.

| | Database | Compressed |
|---|---|---|
| Today: 2,174 municipalities discovered, 280,061 files listed | 210 MB | 30 MB |
| 5,000 municipalities (projection) | about 450 MB | about 65 MB |
| All 7,893 (projection) | about 700 MB | about 105 MB |

The projections assume that the next municipalities publish as much as the ones already read. Almost half of the
weight is the addresses. Recording only the changes keeps the history small: 83,390 checks of the first week give 365
rows of `change`, because most links were checked only once; 107,768 rows of score history become 32,513.

## Who reads what

- **The site** is built from the database: statistics, rankings, a page per municipality, a small index for the search.
- **The browser** cannot read the files of a release directly (GitHub does not allow it to other sites), so what pages
  and the game need is published with the site: `api/v1/comuni/071020.json`.
- **The REST API** downloads the database to its own server and opens it read-only.
- **People** open the CSV files in a spreadsheet, or the database with any SQLite program.

GitHub Pages sites stop at 1 GB, and the site was 279 MB on 21 December: the JSON files must be measured before they
are added.

## The steps

| # | Step | Done when | Status |
|---|---|---|---|
| 1 | This document | Merged | in progress |
| 2 | The update also builds the database from today's files and publishes it. Nothing else changes | A week of updates publishes it without failures | to do |
| 3 | Compare the database with the files, at every update | A week with no difference in counts, records, links and scores | to do |
| 4 | The switch: the update writes to the database; site and scores read it; corrections are read from `corrections/` | The site is the same before and after | to do |
| 5 | Clean up: `territories/`, `discoveries/`, `scores/`, `state/`, `observations/` and `survey/latest.json` leave git | The update commits no data | to do |

- The adapters can be worked on during steps 1–3. Step 4 touches the same code (loading, applying, checking), so nobody
  else should be changing it then.
- Before step 5 the old files are saved once in a release: the switch can be undone.
- `survey/provinces-to-add.txt`, the queue, stays in git: people write it.
- The main README lists every municipality today: it becomes short, and the ranking stays on the site.
- The git history already written does not shrink. Rewriting it is not planned: it would break every clone and link.
- `Microsoft.Data.Sqlite`, the library to use, declares itself compatible with Native AOT: to try first in step 2.
