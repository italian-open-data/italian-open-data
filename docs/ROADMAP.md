# Roadmap

*Written on 2026-12-21. A short list of milestones, to keep track of where we are going. Ideas and studies
are in [VISION.md](VISION.md); open questions in [OPEN-POINTS.md](OPEN-POINTS.md).*
*[Italiano](it/ROADMAP.md)*

Each layer is built on the one below it and only reads it: the index stays independent (see *Decision: the
index stays independent* in [VISION.md](VISION.md)).

| # | Milestone | Status |
|---|---|---|
| 1 | Collect the data, always | almost done |
| 2 | Store the data so it is easy to get and explore | decided, to build |
| 3 | The GitHub page: every piece of data readable at once, after every update | partly done |
| 4 | The game: the municipality as a city to run | idea |
| 5 | The portal: the data shown the ordinary way | idea |
| — | Asking vendors and municipalities to open what is closed | after 1 and 3 |
| — | Across all of them: REST API and hosting | to decide |

## 1. Collect the data, always

A GitHub Action that never stops: it surveys every municipality, discovers the datasets, checks the links and
commits what changed. Data with errors and gaps is fine, as long as every gap says why.

- **Done:** all of Italy (7,893 municipalities), workflow every 2 hours with self-dispatch, a reason for each item
  not updated, files split under GitHub's limits.
- **Left:** adapters for the platforms not read yet (ComuneWeb, Municipium,
  the last unknown ones) and the quality points in OPEN-POINTS.md (empty sections).
- **Done when:** the workflow runs for a month without failures and every municipality has a reading, or a
  reason it has none.

## 2. Store the data

How to keep the collections so they are easy to get and explore.

- **Before:** YAML records (236,790 files, about 200 MB of content that take 1.1 GB on disk) and JSON split by province.
  The git history grew with every update.
- **Decided on 2026-12-22:** one **SQLite database** is the source of the collected data. The update writes it and
  publishes it on GitHub Releases, never in git. Code, catalog and people's corrections stay in git as text. The site
  and one JSON per municipality are built from the database. The design, the schema and the steps are in
  [STORAGE.md](STORAGE.md).
- **Done:** since 2026-12-23 the update works on the database and publishes it; the old files are out of git.
- **Left:** one JSON per municipality, for the pages and the game.
- **Done when:** the update commits no data, and the site, scores and downloads come from the database.

## 3. The GitHub page

The most important and most informative part of the project: the readable face of the source of truth, which
every other layer is built on. Rebuilt at every update.

- **Today:** bilingual site. The main page says at a glance how many municipalities we can read, which data they have
  and who scores highest; the list of the municipalities has an icon for every dataset, the outcome of the reading and
  the reason, with search and filters. Then rankings, reasons, survey and discoveries.
- **Left:** a page per region, light pages for discoveries (60 MB) and broken links (20 MB), and the downloads of
  milestone 2. The local services (buses, waste, parking…) have an icon but nobody searches them automatically yet.
- **Limit:** GitHub Pages sites up to 1 GB (660 MB on 23 December).

## 4. The game

The city-builder view: each municipality as a city whose buildings are its datasets, updated periodically and,
for buses, in real time.

- Reads the files of milestone 2, never the sources directly.
- **To decide:** load the data in memory or from a database. One municipality weighs a few hundred KB: a file
  per municipality is enough for the game, and SQLite in the browser (sql.js, DuckDB-Wasm) for queries across
  municipalities.
- Real time (GTFS-RT) cannot come from GitHub Actions (every 2 hours at best): it needs a server (see below).
- **Extra, to weigh last:** the weather, shown in the same game style (rain, sun, snow over the city). It would come
  from an open weather source, still to choose, read live by the game and not stored in the index.

## 5. The portal

The ordinary view of the data, for citizens who do not want a game: search a municipality, see its datasets
and its score. Last or in parallel with milestone 4. It is cheaper than the game and can share the same files
and components.

## Asking for the data that is closed

Some vendors close the data of all their municipalities with one line (L190, trasparenzaPA.it, Diaphanum, URBI,
OpenCity behind Bunny Shield): one change each would open them. We write to them and to the municipalities **after** the
surveys are complete and the GitHub page (milestone 3) is presentable, so that the request shows what the data are for.
Not before, and not during the holidays.

- **Ready for it:** the list of who must act and why (the reasons on the site; points 23 and others in OPEN-POINTS.md).

## Across all of them: REST API and hosting

- **Static API first:** versioned JSON files on GitHub Pages (`api/v1/comuni/071020.json`) cover most reads at
  no cost and with no keys.
- **Private API with an API key**, for now: only for what files cannot do (queries, real time). It needs a
  server, so a choice of hosting and its cost: to decide when milestone 4 or 5 needs it.
- **Licenses to decide before publishing more:** the code (MIT or EUPL-1.2, open point 9) and the data
  (CC BY 4.0 is the usual choice for open public data).
