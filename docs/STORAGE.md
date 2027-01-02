# Storage

*Decided on 2026-12-22, in use since 2026-12-23.*
*[Italiano](it/ARCHIVIAZIONE.md)*

How the index keeps its data: milestone 2 of the [roadmap](ROADMAP.md).

## The decision

| What | Where | Who writes it |
|---|---|---|
| **Collected data**: survey, discoveries, records, links, scores, history | One **SQLite** database, published on **GitHub Releases** | The update (`update.yml`) only |
| **Code, catalog, corrections** made by people | Text files in git | People, with a pull request |
| **Site, one JSON per municipality** | Built from the database at every update | Nobody by hand |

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

1. Download the latest database; check its SHA-256 and the version of its schema.
2. Survey, discover, apply, read the bus timetables, the national lists and the pages of places and events, check the links: only what is due. Each command reads the whole database, with the catalog
   and the corrections from git; adds what it learned; computes the scores again; writes the changes in `change`; and
   replaces the file with a new one, read back and checked. It takes about 30 seconds, and any version saved is complete.
3. Check the new version against the published one (below), then publish it.
4. Build and publish the site.

Two updates never run together: the workflow's `concurrency` group already prevents it.

**A run can last more than 4 hours**, so it also publishes every 20 minutes, once a step ends and while the next ones work (the links are three steps). A run that
stops loses only what came after; one that ends deletes its partial
versions. A version that a check refused stays among the files of the run for 7 days.

### Checks before publishing

Any failure stops the publication, leaves the previous version as the latest and opens an issue:

- `PRAGMA integrity_check` and `PRAGMA foreign_key_check` find nothing;
- the database read back is equal to what the program had in memory, field by field: municipalities, records, survey,
  discoveries, links, scores and their history. The scores computed again from the database are the same too;
- nobody else published a version meanwhile;
- no municipality is missing, and the version of the schema is the same;
- records, documents and links are not more than 5% fewer than in the previous version. A person can allow a larger
  drop, for a run started by hand (*Actions → Update → Run workflow*, "allow_drops").

The 5% is a starting value, to adjust during the trial.

### Releases and copies

- Each version is a new release, `data-YYYYMMDD-HHMM`. It is a draft until every file is uploaded, and only then
  becomes the latest: nobody downloads half a version.
- The latest version always has the same address:
  `https://github.com/italian-open-data/italian-open-data/releases/latest/download/italian-open-data.sqlite.gz`
- Files: `italian-open-data.sqlite.gz` and `SHA256SUMS`. CSV files for spreadsheets are put off: to look at later.
- Kept: every version of the last 2 days, one a day for 30 days, one a month for ever. The others are deleted with
  their tag.
- Releases of the code, if there will be any, must not be marked as the latest.

GitHub turns off scheduled workflows in a public repository after 60 days without activity. The update still commits a
few figures (the main page, two short reports): that counts as activity.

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
- **Removing it** gives the record back to the program at the next update. A field of the municipality keeps the value it
  had, until the program or another correction changes it.
- **A corrected website is the one the survey opens**, in place of the address IndicePA lists.
- **On the site** a municipality's page shows the addresses the last survey found, or the record's where it found nothing.
  An address that passed to somebody else (an expired domain) is never shown.

The first corrections are the 63 records verified in December (Foggia, Cerignola, Stornara) and the fields written by
hand about the same three municipalities. On 26 December came the addresses of Ladispoli, L'Aquila, Rocchetta Nervina,
Carinola, Castelnuovo Cilento and Castelvecchio Subequo.

## Personal data

The rules do not change: no personal data, never the *albo pretorio*, never copies of the municipalities' files. A
database with a history and dated copies needs four more:

- `change` never holds titles or names of files, only codes, dates, outcomes and the number of the address.
- If personal data get in by mistake, the rows are deleted, the file is rewritten (`VACUUM`) and **every published
  copy that holds them** is corrected or deleted, monthly ones included.
- A link that no record or discovery lists any more stays out of the database, with its history: it may be a paper about
  one person, dropped since.
- What was removed must not come back at the next reading: the filter that let it through is corrected first.

## The schema

Version 1. Names are in English, codes are text (`071020` keeps its zero), dates are ISO 8601 in UTC, lists are JSON.
The values of `outcome`, `reason` and `status` are those of the files of today.

A dataset with no row in `record` is still to verify: the empty templates disappear.

The SQL is in [`src/ItalianOpenData.Cli/Database/schema.sql`](../src/ItalianOpenData.Cli/Database/schema.sql), with a
comment on every table that needs one. The program builds the database from that file, so the two cannot differ.

| Table | What it holds |
|---|---|
| `meta`, `run`, `run_step` | The versions of schema, method and catalog; the updates made, and how long each step took |
| `region`, `province`, `municipality` | The places, with population, website and services |
| `dataset` | A copy of the catalog of the 30 expected datasets |
| `survey` | The last survey of each municipality: its platform, and whether a program may read it |
| `discovery`, `finding` | The last discovery of each municipality, and how it went for each dataset (`finding.read_at`: when a dataset was read alone, after the rest) |
| `edition`, `publication`, `document` | The periods found, the publications and their files |
| `url` | Every address, written once |
| `record`, `record_file` | The records: what the index says, corrections included, and the files to check. `held_since`: a reading found less than the record lists; it stays until a second reading, a day later or more, says the same |
| `link` | The last check of each link |
| `transit_feed`, `transit_service` | The official bus timetables, and what each has in each municipality |
| `transit_realtime` | The live data that go with a timetable: where to ask for them, and whether they answer |
| `national_source`, `national_count` | The national lists, and what each has in each municipality: how many residents, pharmacies and schools, whose the waste figures are, when it last voted, the last report on traffic fines |
| `service_page` | The pages of places and events on the municipalities' own sites: where they are and how much they list |
| `service_place` | Where those sites speak of the cemetery, the library, the town hall… |
| `portal`, `portal_page`, `portal_figure` | What a national portal has about each municipality: how many things, and of when |
| `score`, `municipality_score` | The scores, computed again at every update |
| `score_history`, `change` | The history: only what changed |

Every check updates `link.last_checked_at`; `change` gets a row only when something differs:

| `entity` | `field` | When |
|---|---|---|
| `survey` | `result`, `transparency_platform` | From the second survey of a municipality |
| `edition` | `period` | A period that appeared or disappeared between two readings that both worked |
| `record` | `status`, `period` (the latest), `origin` | A record that appears has only the status |
| `link` | `outcome`, `sha256` | From the second check of a link; the content only when both are known |

A row belongs to an update, in `run`; the ones from before the switch have none. An update with no `finished_at` stopped
halfway: what it had published stays.

`run_step` says where the time of an update goes, since 24 December 2026: for each step that learned something, when it began and
ended, how much was due, how much was done, how much of it had no answer, and how much was left alone because its provider refuses
or does not answer. A step that finds nothing to do leaves no row. `discover_slow` and `check_slow` are the reading of the slow platforms and of their links, which go on during the other steps.

### Bus timetables

`iod transit` opens the GTFS files listed in [`catalog/transit-feeds.yaml`](../catalog/transit-feeds.yaml), official
sources only, counts what they cover and throws them away. The database keeps the address to fetch them from.

- **Only buses**: trolleybuses and coaches included; trams, metros, trains and ferries of the same file are not counted.
- **A stop counts** if a bus of the timetable calls there. It belongs to the municipality whose boundaries hold it, or to
  the nearest one within 300 metres (piers, boundaries drawn a little off).
- **A line** is what the publisher calls one: some give a number to each variant of the route, so lines of different
  feeds are not to be compared. It is *local* when all its stops are in one municipality.
- **`valid_until`** is the last day with a bus. A timetable that expired stays, with its date.
- After a failure the last good reading stays, with its date in `read_at`.
- They have no score, and `change` does not follow them.

Boundaries: ISTAT, 2026 edition, distributed by [openpolis/geojson-italy](https://github.com/openpolis/geojson-italy)
under CC BY 4.0. They are downloaded when a timetable is due, and not kept.

#### Live data of the buses

Some publishers also say where their buses are now (GTFS-Realtime). The index keeps **where to ask, never the answer**: `iod transit` asks each address
once per run, a few seconds in all, reads how many buses, trips or notices there are and the newest time, and throws it away.

- The municipalities are the ones of the timetable it goes with (`feed_id`).
- **`item_count` 0 is no fault**: at night there are no buses. What tells a dead source is an address that has given no answer for a day, or whose
  newest time (`data_at`) is more than a day old.
- **`open_to_pages`** says whether the page of another site can read it in the browser (CORS). Otherwise it takes a program or a server.
- An address that answers is asked at every run; one that fails, after 1 hour, 2, 4… up to once a day.
- Another good answer is not enough to publish a new edition of the database, unless the last check saved is 6 hours old: a run with nothing else to
  say stays short.

### National lists

`iod national` opens the lists of [`catalog/national-sources.yaml`](../catalog/national-sources.yaml), each kept by a ministry
or a national body for the whole country, counts what each municipality has and throws them away. One reading covers every municipality, the ones
whose site is closed included. An edition already read is not downloaded again.

- **Pharmacies**: the ones open today. *Dispensary* is a smaller point that depends on a pharmacy.
- **Schools**: the places with lessons, counted level by level; two schools of the same level at the same address count once.
  Offices, and schools inside hospitals and prisons, are left out. The nursery schools run by the provinces of Trento and
  Bolzano are in no list of the ministry.
- **Waste**: ISPRA has one row for each municipality, so there is nothing to count: `item_count` only says that the figures are
  there and `kind` whose they are. `own`; `group`, several municipalities together; `former`, still under the municipalities
  that merged into this one. The figures are not kept: `national_source.municipality_page` is the address of ISPRA's page of one
  municipality, where `{region}` (two digits) and `{istat}` (six) stand for its codes. It has no page for a `former` one.
- **Population**: of ISTAT's file on the residents, by age, sex and marital status, only the total of each municipality is
  kept (`residents`): it is the figure of the site, and `municipality.population`, often an estimate, stays for the municipalities it
  does not have. Of births, deaths and moves, only that they are there (`own`, `former`).
- **Staff**: of the annual accounts of the public staff, only how many permanent employees each municipality has at the end of
  the year (`employees`). The bodies have a code of the accounts, so the name and the region say which municipality each is. A municipality
  without a row can have its staff in a union of municipalities, or not have sent the figures: it is not said to have none.
- **Votes**: the Ministry of the Interior has a ZIP file for each day of a vote, with the results of who voted then. The other
  lists have a latest edition that replaces the one before; here every day since 2019 is read once, and `edition` is the last
  one each municipality is in. Its file is `national_source.address` with that day (`20240609`) in place of the one in
  `data_date`. The files have no ISTAT codes: the name and the region say which municipality it is, with the other names
  of `former-codes.yaml`. The archive does not have the municipal elections of the regions that run them (Aosta Valley,
  Trentino-Alto Adige, Friuli-Venezia Giulia, Sicily), and lacks some regional ones (Marche, Molise, Sardinia): the latest there is not
  always the last that was held.
- **Traffic fines**: the Ministry of the Interior has no file with every municipality, only a page for each, found with its own code. The
  codes are in one file; `national_count.code` is the one of the municipality, for `{code}` in `national_source.municipality_page`. Of a page
  only how many years have a report (`report`) and the last one (`edition`) are kept. `national_count.read_at` is when it was read: with none, the count says nothing yet.
- **Digital projects**: the Department for Digital Transformation publishes on GitHub, every day at the same address, the projects of the recovery plan (PNRR) it
  gave a grant to. Of each municipality only how many are finished and paid (`project_paid`) and how many are not paid yet (`project_running`) are kept; the ones it gave
  up are left out. With no edition in the address the file is opened every time it is due, and `data_date` is the last day in it. Its codes come from IndicePA,
  which gives Caines the one of Rifiano: so the name of the body has the last word inside a province.
  It also gives the code of Rome to an association of mountain towns: the body with the code of a municipality (`c_h501`) is taken.
- **Fuel stations**: the Ministry of Enterprise renews every day, at the same address, the list of the stations that must tell it their prices. How many there are on the
  roads (`fuel_station`) and on the motorways (`motorway_fuel_station`) is kept; the prices are in another file of the same page. There are no ISTAT codes: the name says which
  municipality it is, and the position when two have the same name or the name is an old one. `data_date` is the day in the first line of the file.
- **Contracts above the European thresholds**: there is no file. The open search of the EU tender journal (TED) is asked for the calls and the results of the last year whose buyer is one of our municipalities, 600 at a time, by the tax code IndicePA gives. How many calls and how many results are kept, with the tax code for the link; no notice, amount or name. A notice of several buyers counts for each of them. None does not mean no contracts: the smaller ones are not there.
- **Limited traffic zones**: the Ministry of Transport publishes every January a PDF with a line for each municipality it lets watch its zone with cameras. A small reader of our own takes the text out; it is enough for a page made with a word processor, not for a scan. Only the fact of being there is kept (`traffic_cameras`). The list is typed by hand: names that are misspelt are in `former-codes.yaml`, and a wrong province does not count when only one municipality has that name. Not being there is no answer: a zone can be watched by the police.
- **Markets**: Lombardy only, the one region whose list programs may read. How many have a day (`market`) and how many do not (`market_undated`) is kept; places, days and hours are behind the link, which asks the region for the rows of that municipality. `data_date` is the day the site gives to the file. `national_source.region` names the only region a list is about: outside it, and for a municipality that is not there, we do not know.
- **Wi-Fi**: Friuli-Venezia Giulia only. The region says every night how each hotspot is: how many have a device that works (`hotspot_working`), how many have only devices with problems (`hotspot_faulty`) and how many are in a state it does not know (`hotspot_unknown`) is kept, as of `data_date`. The municipality is the one of the cadastral code in the name of the hotspot (unless it is in another region: a few are typed wrong), otherwise of the address, otherwise of the position, which is wrong now and then.
- **Defibrillators**: the province of Bolzano only. How many are within reach at any hour (`defibrillator_always`) and how many have no hours given (`defibrillator`) is kept. The file has no date, so `data_date` is null and the site gives the day we read it. The municipalities are written in many ways, now and then in German: the position decides when the name is not ours.
- **Parking**: the province of Bolzano only. How many areas told their free places in the last week (`parking`) is kept, never how many places: whoever wants them asks the address ([REAL-TIME.md](REAL-TIME.md)). The municipality is the one of the position. A car park with several entrances or floors can be several areas.
- **Charging stations**: only the networks that publish theirs (Neogy, Route220), wherever they are. How many places told their free sockets in the last week (`charging_station`) is kept, never how many sockets. Some networks list every column, others every socket: what stands within about ten metres counts once. Not being there is no answer, there can be other networks.
- **Incomes**: the Department of Finance publishes every spring a ZIP file with the incomes declared in each municipality. Only how many taxpayers there are (`taxpayers`) is kept; the incomes are in the file.
- **Earthquake zones**: Civil Protection gathers the zones the regions set, from 1 (the most dangerous) to 4. The zone is the `kind` (`seismic_zone_2`), without the letters some regions add ("2A", "3S"); a municipality in two zones has two rows. `data_date` is the last day of the month in the name of the file.
- **Hospitals**: from the beds on 1 January, by the Ministry of Health. How many places are of the public service (`hospital`) and how many are private and accredited (`accredited_clinic`) is kept: a hospital with several places counts in each. The ministry has a page for each year, which its site map lists, and only that page says where the file is (`edition_page` and `file_pattern` in the catalog). Private clinics outside the public service are not there.
- **Broadband**: every quarter AGCOM makes a page for programs that leads to a file with every municipality. Only that a municipality is there (`broadband`) is kept: how many families fibre reaches is in the file. `data_date` is the end of the quarter the page names.
- **Waste calendars**: not one list but the pages of the companies that collect the waste (section `calendars` of the catalog), each with the calendars of tens of municipalities. For each municipality (`calendar`): how many there are, their year (`edition`, its last day; null when the page does not say) and, in `code`, what goes in place of `{code}` in the `municipality_page` of the company. A town with a calendar for each zone has no `code`: the page with all of them is `landing_page`. With the calendars of two years, the one good today is kept. The page is read again every time it is due. Having no row is no answer: the company can be one we do not read. Teknoservice has a page for each municipality, listed in the maps of its site. That page can also speak of the recycling centre (`recycling_centre`) and of the notices (`waste_notices`): only the address of each part is kept, its anchor in `code`, never the hours. `waste_page` is such a page with no calendar, or not read yet: a link, that does not count as the data. Each page is read once a month; `read_at` is when.
- **A file that cannot be read**, often an error page sent in its place, is asked for again after a day, then two, four, and never more than a week; the figures of the last good reading stay.
- **No row**, for a list with a `read_at`, means that the list has none there; for the costs of waste, that ISPRA does not have them. Two municipalities born from a part of another,
  Mappano and Misiliscemi, are the exception: a list can still count theirs with the one they left.
- **Old codes**: the ministries go on using codes that changed or municipalities that merged.
  [`catalog/former-codes.yaml`](../catalog/former-codes.yaml) says which municipality they are today. `items_elsewhere` counts
  what found no place.
- **People**: the files also have names (of who runs a pharmacy or a fuel station, too) and tax numbers. The program never looks at those columns. The files of the votes have the names and the birth dates of the candidates:
  the same.
- After a failure, or a file with less than half of what the edition before had, the last good reading stays.
- They have no score, and `change` does not follow them.

### Places and events

`iod services` finds on the home page of a municipality the links to its places (*Luoghi*, dataset B04) and to its events (*Eventi*, B07), opens the two
pages every 30 days and counts what they list. Table `service_page`, a row for each municipality and dataset:

- **Never what they list**, only where the page is and how much is there: no name of a place, no title of an event.
- **The places people look for** have their own address, in `service_place`: cemetery, library, town hall, recycling centre, sports facilities, museum, theatre, park. OpenCity gives its places through the open data API that its robots.txt allows, one request for a hundred; ComWeb keeps them in the pages "Cultura", "Sport" and "Cosa vedere".
  `url` is the sheet of the place; with several, the page of the kind, or the list. `item_count` is null when the site shows only some. The kind is told by how the
  name begins ("Chiesa del cimitero" is a church); the name and the opening hours are not kept. They come from the page opened anyway; a WordPress site, whose page
  shows the first few, is also asked for the list it makes for search engines: one request more, two at most.
- `is_total` is 1 when the page says how many there are ("27 luoghi trovati"); with 0, `item_count` is what its first screen shows, and there can be more.
- `outcome` is `found`; `empty`, when the page says it has nothing: for the events the site says that there may be nothing to publish, for the places that they
  are missing; `unclear`, when nothing on it was recognised, often because it is filled by JavaScript; `no_link`, when the home page does not link it.
- **Only the municipality's own site**, and only if its home page opened at the last survey; robots.txt is respected. The home page is opened to find
  the links, and after that only when one is missing or no longer works.
- After a failure the last good reading stays, with its `read_at`. They have no score, and `change` does not follow them.
- **The waste calendar** (B03) is in the same table, but it has no fixed place: it can be a page, a news item or a file. The search asks the site for the
  addresses it lists for programs (`sitemap.xml`, or the search of WordPress), then follows only the links that speak of waste: ten requests or so for each
  municipality, two of them at most on the site of the operator the municipality links. The file is never opened: `url` is the file, or the page when it has
  several; `year` is the year in the title or in the link, null when they do not say; `item_count` how many files of that year the page has. `no_link`
  means searched in vain, `empty` a page with the title and nothing in it. A calendar of this year is only opened again, one request, until
  December, when the next one comes out. A month after its year it counts as expired. The operators' lists ("Waste calendars" above) stay beside it.
- **The recycling centre and bulky waste** are looked for on the way, five requests more at most (and three of the search, on WordPress sites): two rows of `service_place` with
  dataset B03, `recycling_centre` and `bulky_waste`, whether there is a calendar or not. A page counts when it says where the centre is or when it opens;
  closures, regulations and inaugurations do not, and a page of somebody else must name the municipality. Neither its hours nor its street are kept: `year` is the year of a notice, null for a
  page that lasts, and after five years a notice is dropped. At each visit the ones found before are opened again. Rules and results: [the study](../studies/waste-places/README.md).

### National portals

[`catalog/portals.yaml`](../catalog/portals.yaml) lists the portals that gather the data of several bodies, municipality by municipality:
today Cruscotto Italia, by AgID. While an update does the rest, the program opens the file that the portal has for each municipality, one
every two seconds, each once in 30 days.

- `portal`: a row for each portal, with the last try and its failure. `portal_page`: when the file of a municipality was read.
- `portal_figure`: a row for each dataset it has there, with `item_count` (how many contracts, buildings, hospitals; null when it is not
  something to count) and `period` (the last year, month or day). **A municipality with a `portal_page` and no row for a dataset has none there**,
  unless `reader_version` is lower than the `since` of the dataset in the catalog: then it was not looked for yet, and will be at the next reading.
- **Never the data**: the rest of the file, which also names people, is not kept.
- The counts are those of the lists in the file, not those of its summary, which can differ.
- When the portal refuses, asks to slow down or fails five times in a row, the reading stops; what was known stays.
- They have no score, and `change` does not follow them: they do not say that the municipality publishes the data.

### Versions of the schema

The tables and columns above are the public contract (see *Decision: the index stays independent* in
[VISION.md](VISION.md)).

- `PRAGMA user_version` holds the number. A program that reads the database checks it and stops if it does not know it.
- A new table or column does not change the number: read columns by name, never `SELECT *` by position.
- Removing or renaming something, or changing its meaning, raises the number and is announced before.

## Weight

Measured on 2026-12-22 on all the data of the repository. It takes about 30 seconds.

| | Database | Compressed |
|---|---|---|
| Today: 2,174 municipalities discovered, 279,416 files listed | 212 MB | 30 MB |
| 5,000 municipalities (projection) | about 450 MB | about 65 MB |
| All 7,893 (projection) | about 700 MB | about 105 MB |

The projections assume that the next municipalities publish as much as the ones already read. Almost half of the
weight is the addresses. Recording only the changes keeps the history small: 83,390 checks of the first week give 212
rows of `change`, because most links were checked only once; 107,768 rows of score history become 33,898.

## Who reads what

- **The site** is built from the database: statistics, rankings, a page per municipality, a small index for the search.
- **The browser** cannot read the files of a release directly (GitHub does not allow it to other sites), so what pages
  and the game need is published with the site: `api/v1/comuni/071020.json`.
- **The REST API** downloads the database to its own server and opens it read-only.
- **People** open the database with any SQLite program.

GitHub Pages sites stop at 1 GB, and the site was 279 MB on 21 December: the JSON files must be measured before they
are added.

## The steps

| # | Step | Done when | Status |
|---|---|---|---|
| 1 | This document | Merged | done, 2026-12-22 |
| 2 | The update also builds the database from today's files and publishes it. Nothing else changes | A week of updates publishes it without failures | done, 2026-12-22 (the week was cut short) |
| 3 | Compare the database with the files, at every update | A week with no difference in counts, records, links and scores | done, 2026-12-23 (the week was cut short) |
| 4 | The switch: the update writes to the database; site and scores read it; corrections are read from `corrections/` | The site is the same before and after | done, 2026-12-23 |
| 5 | Clean up: `territories/`, `discoveries/`, `scores/`, `state/`, `observations/` and `survey/latest.json` leave git | The update commits no data | done, 2026-12-23 |

Step 4 was done in three parts: the site and its scores from the database, equal on all its 15,803 files to the one from
the files; the corrections in files of their own; the collection that writes to the database. Before the last one, all the
29,592 records of the program were made again from the discoveries by the old program and by the new one, and were equal.

- The old files, as they were at the switch, stay in the git history: [commit `8db200a123`](https://github.com/italian-open-data/italian-open-data/tree/8db200a1234f69d2607ab927a9769428b2b9d680). The program of that commit
  can still read them, and build the database from them (`iod import`): the switch can be undone.
- `survey/provinces-to-add.txt`, the queue, stays in git: people write it.
- The main README lists every municipality today: it becomes short, and the ranking stays on the site.
- The git history already written does not shrink. Rewriting it is not planned: it would break every clone and link.
- `Microsoft.Data.Sqlite` works with Native AOT, but SQLite itself is a file beside the program (`libe_sqlite3.so`):
  the update must keep the two together when it stores the binary.
