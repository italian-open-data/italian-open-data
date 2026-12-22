# Roadmap

*Written on 2026-12-21. A short list of milestones, to keep track of where we are going. Ideas and studies
are in [VISION.md](VISION.md); open questions in [OPEN-POINTS.md](OPEN-POINTS.md).*
*[Italiano](it/ROADMAP.md)*

Each layer is built on the one below it and only reads it: the index stays independent (see *Decision: the
index stays independent* in [VISION.md](VISION.md)).

| # | Milestone | Status |
|---|---|---|
| 1 | Collect the data, always | almost done |
| 2 | Store the data so it is easy to get and explore | to decide |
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

- **Today:** YAML records (1.1 GB, 236,790 files) and JSON split by province (scores 188 MB, discoveries 159 MB,
  link state 58 MB). The git history is 182 MB packed and grows with every update.
- **Option to weigh when we build it** (not decided): text files (YAML/JSON) stay the source, because git shows every change, keeps the history and
  lets anyone correct a record with a pull request. An **SQLite database** (and maybe Parquet) is *built* from
  them at each update and published as a download (GitHub release or Pages), never committed: a binary rebuilt
  every 2 hours would fill the git history.
- **To decide:** whether the 236,790 YAML records should become one file per municipality; how much history to
  keep in git; a versioned schema (the public contract the other layers read).

## 3. The GitHub page

The most important and most informative part of the project: the readable face of the source of truth, which
every other layer is built on. Rebuilt at every update.

- **Today:** bilingual site with rankings, statistics, reasons, survey and discoveries.
- **Left:** group and order everything by a clear criterion (Italy → region → province → municipality; by
  dataset; by platform; by reason), light pages (some weigh 14 MB today: one per region), a page per
  municipality that says at a glance what is there and what is missing, and the downloads of milestone 2.
- **Limit:** GitHub Pages sites up to 1 GB (today 279 MB).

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
