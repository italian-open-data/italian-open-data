# Italian Open Data

**An independent, citizen-built index of the public data published by Italian municipalities:
what exists, where it is, in what state, and what is missing.**

🇮🇹 [Leggi in italiano](README.it.md)

Public bodies publish a lot of data, but it is scattered across hundreds of websites, often in
formats nobody can reuse, and nobody keeps track of what is missing. This project keeps that
track, in the open:

- a **catalog** of the datasets every municipality is expected to publish;
- for each municipality, a **record per dataset**: where it is, which editions exist, in which format;
- an **automatic check** of every link, every week (what stays the same, up to a month): does it work, did the content change, what format
  is the file really, is it a scanned PDF or a page served in place of the file;
- for each municipality, **what is missing and why**, with the concrete actions that would fix it;
- a **public statistics page** with aggregate figures, and all the raw data as open data.

We **index, we don't copy**: data stays at its official source. We store descriptions, check results
and file fingerprints.

<!-- iod:stats:start -->
## Latest figures

*Updated automatically by the update run of 2026-12-31*

| | |
|---|---:|
| Municipalities indexed | **7894** |
| Datasets researched | **244128** of 505216 (48.3 %) |
| Published · Missing · Not applicable · Closed to robots | 80613 · 26698 · 2 · 136815 |
| Links checked | 307431, working **80.2 %** |
| Machine-readable files | **1.4 %** of working links (CSV, JSON, XML, GTFS…) |
| Closed to robots | **3242** of 7894: their website or Amministrazione trasparente cannot be read by a program |

**Platform survey** (7894 municipalities): platform recognised for 6405, robots.txt forbids automated access for 1591, website unreachable from the cloud for 1048 → [details](survey/README.md)

📊 **[Open the statistics page](https://italian-open-data.github.io/italian-open-data/)**: charts, history and all the data as open data (in Italian).

🏛️ **[Every municipality](https://italian-open-data.github.io/italian-open-data/municipalities/)**, with its page: what it publishes, what is missing and how to fix it (in Italian).
<!-- iod:stats:end -->

## Pilot

The province of Foggia (Puglia), all 61 municipalities; **Foggia** (large), **Cerignola** (medium)
and **Stornara** (small) were researched by hand first.
→ [Browse the municipalities](https://italian-open-data.github.io/italian-open-data/municipalities/)

## How it works

An automatic update always on, on GitHub Actions, plus a person where a program cannot go:

```
EVERY HOUR, only what is due: never read first, then what got old, then failures after their wait
  iod survey     each municipality at least every 30 days: which platform, may a program read the site?
  iod discover   each one with an adapter at least every 30 days: its "Amministrazione trasparente"
  iod apply      new editions into the records; a reading that finds less is held for a person
  iod transit    each official bus timetable at least every 7 days: which municipalities it covers; the addresses of live data at every run: whether they answer
  iod national   each national list at least every 7 days: residents, pharmacies, schools, employees, waste, votes, traffic fines, digital projects, fuel and charging stations, large contracts, traffic zones, markets, Wi-Fi hotspots, defibrillators, car parks, taxpayers, earthquake zone, hospitals and broadband of each municipality
  iod services   the pages of places and events and the waste calendar of each municipality at least every 30 days: where they are, how much they list
        │
        ▼
the database                          one record per dataset, found by the program; what people check is in corrections/ and wins
        │
        ▼
  iod check      each link every 7 days, up to 30 if it stays the same: does it work, did it change, what format is it really
  iod score · iod site
        │
        ▼
GitHub Releases (the database) · GitHub Pages (in Italian)
```

A person is needed only where the program stops: a platform with no adapter yet (written once, it
reads every municipality on that platform), a dataset the adapter did not recognise, and the review of
the records the program proposed. Records reviewed by a person are never rewritten by a program.

Each step has a time budget: it starts nothing new once it is spent, and the run starts the next one itself,
which continues at once (the schedule, every hour, is the fallback: GitHub starts scheduled runs late, or skips them, when busy). A run that finds nothing due ends in a couple of minutes and publishes nothing. So no
run gets near GitHub's time limit, however many municipalities there are: work is read as soon as it is due.

A failure is tried again after a wait that depends on its reason: 1 hour for a server that did not answer
(doubling at every new failure), 6 hours for an anti-bot page or an access denied, 1 day for an address not
found; robots.txt is read again when the item gets old. The page *Why not updated* (`reasons.html`) lists every
municipality or file that could not be read, grouped by who must act: the municipality must let programs in
(to be contacted), the municipality must fix broken links, we must write an adapter, or nobody (a temporary
failure).

To add provinces: list their ISTAT codes in [`survey/provinces-to-add.txt`](survey/provinces-to-add.txt), one per
line (the next run takes them and removes each once surveyed); or on GitHub, *Actions → Update → Run workflow*,
with the codes in "province"
(e.g. `072` for Bari, or `073 074 075` for three at once). That run surveys the whole provinces and creates their
municipalities (province and region from the ISTAT list); from then on the update reads them first, because they
were never read, run after run until they are all read.

- [Roadmap](docs/ROADMAP.md): the milestones, from collecting the data to the game and the portal
- [How much public data can a municipality give?](docs/DATA-STUDY.md): the mandatory and optional data, and which we can add
- [Real-time data](docs/REAL-TIME.md): buses and car parks, which there are and how to get them, for apps, maps and the game
- [The file of a municipality](docs/MUNICIPALITY-FILE.md): what we know of each dataset, and why it is not there when it is not
- [Storage](docs/STORAGE.md): how the data are kept, one SQLite database for everyone. The latest version is [here to download](https://github.com/italian-open-data/italian-open-data/releases/latest)
- [Action plan](docs/PLAN.md)
- [Scoring methodology](docs/METHODOLOGY.md)
- [Open points](docs/OPEN-POINTS.md): questions put aside for later
- [How to contribute](CONTRIBUTING.md): researching a dataset only takes a browser and a YAML file

## The `iod` tool

A single binary written in C# (.NET 10, Native AOT):

| Command | |
|---|---|
| `iod validate` | check the catalogs and the corrections (errors with file, line and column) |
| `iod check` | check every link politely (robots.txt, 2 s between requests to the same host, few at once to the same provider) |
| `iod score` · `iod site` | compute scores, build the statistics site |
| `iod run` | check, score and site, in this order |
| `iod extract` · `iod compare` | copy a few municipalities to a small database, to try something; compare two databases |
| `iod discover [--province <code>]` | for municipalities on a platform with an adapter, find the editions of each dataset in their *Amministrazione trasparente* ([results](discoveries/README.md)) |
| `iod apply` | turn the discoveries into records marked `verified_by: iod-discover`, to be reviewed by a person; what people wrote in `corrections/` is never touched, and a reading that finds less than the record lists is held |
| `iod transit [<feed>]` | read the official bus timetables of [`catalog/transit-feeds.yaml`](catalog/transit-feeds.yaml): stops and lines in each municipality; whether their live data answer; no timetable and no position is kept |
| `iod national [<source>]` | read the national lists of [`catalog/national-sources.yaml`](catalog/national-sources.yaml): how many residents, pharmacies, schools, employees, digital projects, fuel and charging stations, large contracts, markets, Wi-Fi hotspots and defibrillators each municipality has, whether it watches a traffic zone with cameras, where its waste figures are when it last voted, and where its waste calendar is, for the companies we read; no list is kept |
| `iod services` | find the pages of places and events on the municipalities' own sites and count what they list, and the address and year of the waste calendar; the lists and the files are not kept |
| `iod portals` | check that the national portals of [`catalog/portals.yaml`](catalog/portals.yaml), which the site leads to, still have those pages and files; an update reads once a month how much they have for each municipality |
| `iod survey [--province <code>]` | recognise the software platform of every municipality's website and *Amministrazione trasparente*, and whether a program may read them; with no option, every province already in the index ([results](survey/README.md)) |

## Licenses

- Code: [MIT](LICENSE)
- Catalog, records, observations and scores: [CC BY 4.0](LICENSE-DATA)

Data linked from this archive belongs to its publishers and keeps their licenses.

---

*Italian Open Data is a civic, independent project. It is not affiliated with any public
administration.*
