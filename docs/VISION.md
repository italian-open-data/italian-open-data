# Vision: what to do with the index

*Study notes of 2026-12-20. None of this is to be built now: it is a list of ideas to check.*
*[Italiano](it/VISIONE.md)*

The aim: put our skills at the service of citizens, with our own free means, and make the index a layer
anyone can build on.

## What we have

For each of the about 7,890 Italian municipalities:

- website, platform, address of the Amministrazione trasparente, whether programs may read the site
  (robots.txt, anti-bot pages);
- 30 expected datasets (budgets, waste, contracts, defibrillators, Wi-Fi, events…), each with its state,
  latest edition found, real file format, working links;
- a score, the reason a dataset is not updated and who must act, the history over time.

What is rare: we look at the **content** (is this year's edition there? is it a CSV or a scan?), not only
whether the page exists, and the results are open data.

## Who already does what (so as not to duplicate)

| Who | What | Compared with us |
|---|---|---|
| ANAC, [Piattaforma unica della trasparenza](https://www.italiaoggi.it/enti-locali-e-pa/dati-pubblici-la-nuova-piattaforma-anac-monitora-23663-amministrazioni-xtyl7zq6) with [TrasparenzAI](https://lentepubblica.it/pa-digitale/arriva-la-trasparenza-controllata-dallai-il-nuovo-progetto-anac-cnr/) (CNR) | Since 19 September 2025, checks 52 obligations of Legislative Decree 33/2013 automatically on 23,663 administrations. Code open on [GitHub](https://github.com/trasparenzai). We found no results published as open data. | Complementary: we look at editions, formats, openness to programs, datasets that are not obligations, and publish everything. To study together, then to propose a comparison. |
| Department of Public Administration, [Bussola della Trasparenza](https://www.opengovpartnership.org/es/stories/the-compass-of-transparency-an-italian-instrument-for-open-government/) (2012) | Checked the structure of websites against the guidelines. | Whether it is still active is not known: to check. |
| National databases (BDAP, SIOPE, ANAC contracts, OpenCoesione, ISTAT) | Already gather some data of every municipality. | We link them and do not redo them. Decree-Law 19/2026 lets some obligations be met with a link to an external database, and ANAC [asked for corrections](https://www.lavoripubblici.it/news/trasparenza-pa-banche-dati-anac-correttivi-38509): the index will have to follow those links. |
| Civic communities (Openpolis, onData, Spaghetti Open Data, Developers Italia) | Reuse, analysis, data journalism. | To contact: natural users and possible allies. |

## Principles of the layer

- **Free** for citizens and for us: no server to maintain. Static pages (GitHub Pages), computing with
  GitHub Actions, big files in Releases, archive copies on Zenodo (with a DOI) and Software Heritage.
- **Open**: data CC BY 4.0, open-source code, stable identifiers (ISTAT code + dataset id) and addresses that
  do not change.
- **No personal data**, and an index only: links to the originals, never copies.
- **Light**: it must work on an old phone and a slow connection.
- **Lawful**: [article 7 of Legislative Decree 33/2013](https://leggeinchiaro.it/articolo-7-trasparenza-pa-dlgs-33-2013-dati-aperti-e-riutilizzo/)
  makes the data published by obligation reusable, the only duty being to cite the source and keep the data
  whole. [Article 7-bis](https://miolegale.it/testi-unici/trasparenza-amministrativa/art-7-bis/) limits
  personal data. To check on the text in force (Normattiva).

## The layer, in four levels

```
3  anyone's applications        maps, comparisons, investigations, apps, AI assistants
2  open access                  static API, complete files, feeds, DCAT catalog
1  the index (us)               where every public dataset is, in what state, readable or not
0  the sources                  municipal websites, IndicePA, ISTAT, national databases
```

Our work is levels 1 and 2. Others build level 3, if level 2 is easy to use.

## Ideas, by who uses them

### Citizens

1. **My municipality**: search by name or postcode. One page in plain language: what the municipality
   publishes, where (direct links), what is missing, how it compares with similar municipalities.
2. **Ask the municipality**: for a missing dataset, a ready request of civic access (art. 5 of Legislative
   Decree 33/2013), addressed to the institutional PEC taken from IndicePA. The citizen sends it; we keep
   nothing.
3. **RSS/Atom feeds** per municipality and province: new edition published, broken link. Static files, with
   no sign-up and no data about readers.
4. **Map of Italy** coloured by score, region by region.

### Journalists, researchers, developers

5. **Static API**: one JSON file per municipality at a stable address, documented (OpenAPI). Complete files
   (CSV and Parquet) in Releases every week, with a monthly copy on Zenodo and a DOI to cite it.
6. **SQL in the browser**: query the whole index with no server (DuckDB-WASM on Parquet files).
7. **DCAT-AP_IT catalog** of the datasets found, linking the originals, for dati.gov.it to harvest: a
   municipality's data can then be found even if it has no catalog of its own. To check with AgID whether
   third-party harvesting is accepted.
8. **AI assistants**: an `llms.txt` and clean JSON, so any assistant answers "where is the budget of
   Cerignola?" with the right link.

### Municipalities and vendors (the lever to improve)

9. **Report card per municipality**: one printable page with the actions in order of gain; a badge for
   their website.
10. **Practical guides**: a robots.txt that opens transparency to programs and still defends against abuse;
    CSV instead of PDF; how to publish better with the platform the municipality already has.
11. **Reports per vendor**: one fix by Halley improves hundreds of municipalities at once (Halley serves 372
    of the 1,060 municipalities of Lazio, Abruzzo and Sardinia). The most effective lever.
12. **Support for the yearly checks** by OIV and RPCT, and comparison with ANAC's checks.

### Institutions

13. Offer the index to ANAC and CNR (TrasparenzAI), AgID, the Regions and ANCI as an independent comparison.

## How to measure the effect

- The score over time: how many municipalities rise, and by how much.
- Municipalities that open their robots.txt after a contact; datasets that move from PDF to CSV.
- Use: downloads and requests, only as aggregate counts (no tracking of people).

## Risks and limits

- **Depending on GitHub**: copies on Codeberg and Software Heritage.
- **Repository growth**: every run rewrites generated files. Consider a branch or repository for data only,
  or Releases.
- **Pages too heavy**: discoveries and broken links are split by region since 24 December 2026.
- **Our own reading errors**: a correction channel (an issue, a form) is needed, for municipalities too.
- **Neutrality**: a public, versioned method, the same for everyone.
- **Sustainability**: more maintainers, clear documentation.

## Study plan (no development)

1. Talk to three kinds of users (a citizen, a councillor or journalist, a municipal employee or RPCT): what
   they would really use.
2. Read TrasparenzAI's documentation and code, compare their results with ours on a sample, then contact
   them.
3. Check the legal points (articles 7 and 7-bis, Decree-Law 19/2026) on the text in force.
4. Check with AgID the rules for having a DCAT-AP_IT catalog harvested by dati.gov.it.
5. Check the free limits (size and traffic of Pages, Release files, Zenodo).
6. Choose 2 or 3 ideas by value and effort. Proposed start: API and complete files with a DOI (5); report
   card and vendor reports (9, 11); my municipality (1).

## Scenario: the virtual municipality

*Added on 2026-12-20.*

Citizens enter their municipality and see at once, by need, whether what they need is there: for each
dataset "there / missing / closed to programs", the link to the original, when it was updated and in what
format.

| Need | Datasets (catalog) | Who really holds them | Where we take them from |
|---|---|---|---|
| Getting around | B01 timetables and stops (GTFS), B02 real-time positions, B05 parking and limited traffic zones | Almost always the transport company or the Region, rarely the municipality | [Mobility Database](https://mobilitydatabase.org/feeds/gtfs/mdb-1294) (open catalog of GTFS feeds, refreshed daily), regional portals, the national MMTIS access point of the Ministry of Transport |
| Getting online | B08 Wi-Fi hotspots | Municipality, Region or national projects | Websites and open data portals: to survey |
| Services | B03 waste, B04 offices, B06 defibrillators, B07 events, B09 markets | Municipality | Municipal website |
| Jobs | Public competitions (new dataset) | National: the [inPA](https://lentepubblica.it/pa-digitale/portale-inpa-obbligatorio-enti-locali/) portal is required for municipalities too since 2023, besides their own website | inPA: we found no open data or API, to check with the Department of Public Administration |
| Procurement | C05 public contracts | National: ANAC's database (BDNCP) | [ANAC open data](https://data.open-contracting.org/en/publication/117) (OCDS, JSON and CSV, monthly), filtered by contracting authority (the municipality's tax code, from IndicePA) |
| Grants and notices to citizens | A05 (counts only) | Municipality, with no standard | Municipal website; never the albo pretorio |

So for calls for tender and public competitions: **mostly they are no longer at the municipalities**.
Tenders and contracts are at ANAC, as open data; competitions on inPA (the municipality repeats them on its
website). Local notices (grants, bonuses, support) stay at the municipalities, with no common format. Ranking
lists hold personal data: we link the call, never the lists.

**Transport**:

- For timetables the index links the GTFS feeds with stops inside the municipality (ISTAT boundaries,
  open). We read a feed only to index it and keep its address and number of stops, not the feed.
- Real time (GTFS-Realtime) exists only where the company tracks its vehicles and publishes the positions.
  - [Delegated Regulation (EU) 2024/490](https://eur-lex.europa.eu/eli/reg_del/2024/490/oj) makes dynamic
    data on national access points mandatory, step by step. A
    [Commission presentation](https://tp-info.ch/sites/default/files/2024-11/Presentation_MOVE_B4_Soderqvist_MMTIS_12092024_0.pdf)
    gives 1 December 2028 for some of them: to check.
  - Where a company tracks its vehicles but does not publish, the Cerignola Bus Live experience can become
    a free GTFS-Realtime publisher to offer to companies.
  - Where vehicles are not tracked, the scheduled time is shown and said to be scheduled: never an estimated
    position passed off as real.

**API**:

- one file per municipality at a stable address (for example `api/v1/comuni/071020.json`), with the
  datasets grouped by need, their state and links;
- cross indexes: for example every GTFS feed of a province, or every municipality without published
  timetables;
- all static, documented with OpenAPI.

**To study**: the Mobility Database API and its coverage of Italy (real time included); the national MMTIS
access point and the Italian NeTEx profile; whether inPA offers reusable data; how to link ANAC's open data
to each municipality; whether to add "public competitions" to the catalog as a dataset held nationally.

## The municipality on a map

*Added on 2026-12-20.*

The virtual municipality can be browsed on a map too, in layers that switch on and off:

- **Static**: defibrillators, Wi-Fi hotspots, offices and facilities, markets, parking and limited traffic
  zones, waste collection zones, stops.
- **Changing during the day**: defibrillators and offices **open now** (from their hours), today's events,
  collection day.
- **Real time**: bus positions and free places in the car parks, where they are published: which, where and how to read them is in [REAL-TIME.md](REAL-TIME.md).
- **Transparency**: what is missing and why, what is closed to programs.

**Defibrillators (B06), a good first layer**:

- [Law 116/2021](https://www.normattiva.it/eli/id/2021/08/13/21G00126/ORIGINAL) requires every AED to be
  registered with the 118 emergency centre and provides for an app to find the nearest. We found no such
  registry as open data: to check, region by region.
- OpenStreetMap already maps them (tag
  [`emergency=defibrillator`](https://wiki.openstreetmap.org/wiki/IT:Tag:emergency%3Ddefibrillator), with
  hours and exact location). The Italian community chose them as the
  [project of the month of December 2025](https://community.openstreetmap.org/t/progetto-del-mese-dicembre-2025-defibrillatori-e-idranti/138745),
  and OpenAEDMap shows them. Some regions already have open data: for example Emilia-Romagna, with a
  [CC BY 4.0 catalog](https://wiki.openstreetmap.org/wiki/Import/Catalogue/DAE_Emilia-Romagna).
- What we add: for each municipality, whether it publishes its AEDs and where. Next to it, the community's
  map, said to be so. The most useful fact is "open now": an AED locked at night saves no one.

**How, with no server** (to study):

- MapLibre GL (free) for the map;
- a free base: OpenFreeMap's vector tiles, or Protomaps PMTiles files per region, served as static files;
- layers as GeoJSON per municipality, generated by the run;
- licences: OSM data is ODbL (share-alike). It should be shown as a separate layer, with attribution,
  without merging it into our CC BY index: to check.

## Ordered list of ideas

*Proposed order: first the foundations everything needs, then what is worth much and costs little.
Effort: S small, M medium, L large.*

| # | Idea | For whom | Effort | Notes |
|---|---|---|---|---|
| 1 | Static API and complete files with a DOI | developers, everyone | M | the foundation of the rest |
| 2 | Report card per municipality and reports per vendor | municipalities, vendors | M | the lever to improve |
| 3 | My municipality, by need (list version) | citizens | M | uses 1 |
| 4 | Tenders (ANAC) and competitions (inPA) per municipality | citizens, journalists | S–M | national data, to link |
| 5 | Index of GTFS feeds per municipality | citizens, developers | M | Mobility Database, ISTAT boundaries |
| 6 | Municipality map: AEDs "open now", Wi-Fi, services | citizens | L | start with AEDs |
| 7 | RSS/Atom feeds per municipality | citizens, journalists | S | static |
| 8 | Ask the municipality (ready civic access request) | citizens | S | we keep nothing |
| 9 | Practical guides (robots.txt, CSV) | municipalities | S | |
| 10 | Real-time buses where published | citizens | M | GTFS-Realtime |
| 11 | Free GTFS-Realtime publisher for companies | companies, citizens | L | from the Cerignola Bus Live experience |
| 12 | Map of Italy by score | everyone | S | |
| 13 | SQL in the browser | researchers, journalists | S | DuckDB-WASM, after 1 |
| 14 | llms.txt for AI assistants | everyone | S | after 1 |
| 15 | DCAT-AP_IT catalog for dati.gov.it | everyone | M | depends on AgID |
| 16 | Support for OIV and RPCT, comparison with ANAC | municipalities, institutions | M | after studying TrasparenzAI |
| 17 | Offer the index to institutions | institutions | S | when the index is mature |
| 18 | The municipality as a video game (browsing layer) | citizens, schools | L | after 1, 3 and 6 |
| 18b | Variant: the town as a city to run | citizens, schools | L | to explore step by step, after 18 |

## The municipality as a video game

*Added on 2026-12-20. A layer for browsing: the data stay the index's, only the way of looking at them
changes.*

Italy is the map of a world to explore. Each municipality is a town, and each expected dataset is a
building:

- the town hall for budgets, the station for bus timetables, the antenna for Wi-Fi;
- the post with a heart for the defibrillator, the square for the market, the recycling centre for waste.

**The state of the dataset becomes the state of the building**, taken from the reasons and remedies the
index already computes:

| State in the index | In the game | Tone, for example |
|---|---|---|
| published, up to date, readable | lit building | "Fresh data, readable by everyone." |
| old edition | cobwebs | "Cobwebs! The last update is from 2021." |
| scanned PDF only | parchment | "An ancient parchment: readable by eye, no program can decipher it." |
| missing | empty building site | "The bus stop should be here, but the builders have not arrived yet." |
| closed to programs (remedy: ask for access) | barred gate | "The gate is barred: the municipality does not let robot explorers in." |
| broken link (remedy: the municipality fixes its site) | collapsed bridge | "The bridge has collapsed: the link leads nowhere any more." |
| server not answering (remedy: wait) | fog | "Fog: the server is asleep, we will try again later." |
| not surveyed yet (remedy: our work) | unexplored land | "Unexplored land: our explorers have not been here yet." |

**Mechanics**:

- **Exploration**: fog covers the municipalities not surveyed yet, so the progress of the census shows. A
  town's level comes from its publication index, not from the municipality's size.
- **Quests for citizens**, leading to real actions:
  - "find the 2026 budget of…";
  - "ask the municipality to build the stop", which opens the ready civic access request (idea 8);
  - "map a defibrillator", which leads to OpenStreetMap's tools (OpenAEDMap, EveryDoor).
- **Achievements for municipalities**: "first CSV", "all up to date", "doors open to robots". Positive
  reinforcement only, also shown in the report card and badge (idea 2). The rules and a first list are [below](#achievements-for-municipalities).
- **Time travel**: with the index's history the town is seen growing.
- **A living world**: buses move and car parks fill up where real time is published ([which data, and how to get them](REAL-TIME.md#in-the-game)).
- **Leaderboards** only among municipalities of the same size.
- **No accounts and no personal data**: the player's progress stays in their browser.

**Rules**:

- **The game hides no fact**: every building opens a plain card with the link to the original, the date and
  the format. There is always a "plain mode", as a list.
- **The tone jokes about the situation, never about people**: no mocking of municipalities or employees,
  and the same method for everyone.
- **Accessible**: shapes and icons, not only colours (colour-blind people included), usable by keyboard and
  screen reader. Text alternatives for everything.
- **Light**: 2D, works on old phones; a municipality's data load only when you enter it (from the API
  files, idea 1).
- **Our own, original art style**, with freely licensed assets (CC0 art, for example), imitating no
  existing game.

**How, with no server** (to study):

- Italy and region views: a real map with a game style (MapLibre with our own icons);
- town view: a 2D scene with the buildings (Phaser or PixiJS, free libraries);
- town map view: for what has a precise place (defibrillators, Wi-Fi, stops).

**Depends on**: ideas 1 (API), 3 (my municipality), 6 (map). As idea 18 in the list: effort L.

### Achievements for municipalities

*Added on 2026-12-28.* Beside the leaderboards, which compare municipalities with each other, the achievements a municipality unlocks with what it
publishes. A leaderboard has one first place; an achievement is within anybody's reach, a municipality of 200 residents included, and it
says what the next step is. A first list, to review when the game is built:

| Achievement | Unlocked when |
|---|---|
| First stone | the first mandatory dataset is published and opens |
| Open doors | the site lets programs in |
| Speaks to machines | the first dataset is in an open format (CSV, JSON, XML) |
| Made to be reused | the first dataset declares an open licence |
| No fallen bridge | at the last check every link of the municipality opens |
| Always fresh | every yearly dataset is at the last edition expected |
| Good memory | the same dataset is there for five years in a row |
| Ready for the new year | next year's waste calendar is on the site before 1 January |
| Live | at least one service of the area has real-time data |
| Glass house | all the mandatory data we look for are there |
| Province lit up | as a group: every municipality of a province has "Open doors" |

**Rules**:

- **What counts is what the municipality publishes.** Data we find only at a national body, or through Cruscotto Italia, are useful to citizens but unlock
  no achievement of the municipality. The exception is the services of the area, such as buses, often published by the operator: there we say so.
- **Never a negative achievement**, and no list of who lacks one. What we could not read is "not explored yet", not "missed".
- **Each can be verified**: it shows the data that unlocked it, with the link and the day we saw them, which can be later than the day the
  municipality published them.
- **The "firsts" stay for good**; those that describe a state ("Always fresh", "No fallen bridge") hold while it is true, and the period they were held
  shows. A reading error of ours takes none away: first we check again.
- **What cannot be there does not weigh**: an empty section for data that exist only if the case does is no obstacle to "Glass house".
- **No score**: they come from what the index already knows, so they do not wait for the new scoring method, as the leaderboards do.

**To decide**: names and thresholds; whether some have grades (bronze, silver, gold); whether the game computes them, or the index publishes them in a
file, so that the municipality's page and the badge can use them too.

### Traits of municipalities

*Added on 2026-12-31, from an idea of the user.* Every municipality has a sheet like those of the characters in Japanese role-playing games (JRPGs), with its
traits shown as icons: municipalities take the place of the characters. We take the genre from those games, not names or art.

The [achievements](#achievements-for-municipalities) say what the municipality has done; the traits say **what its territory is like**. A first list, to be reviewed:

| Trait | From which data |
|---|---|
| Shaking ground: earthquake zone from 1 (the most dangerous) to 4 | C18, Civil Protection: already in the index for every municipality. Cerignola is in zone 2 |
| Size: village, town, city | C01, ISTAT population: already in the index |
| What is there: hospital, schools, pharmacies, charging stations | C19, C11, C10, C14: already in the index, where the national list has them |
| How much waste it sorts | C04, ISPRA: the percentage is in the source file, to be extracted |
| Landslides and floods | C18, ISPRA: robots.txt forbids the data, so no icon for now |
| Sea, mountain, plain, island | Not in the catalog: an official source is to be found, ISTAT for example |

**Rules**:

- **A trait is neither a merit nor a fault**: no points, and no ranking of territories. Being in earthquake zone 1 is not a weakness of the municipality.
- **No jokes about risks**: a sober icon and text, with the official explanation. The earthquake zone says how dangerous the territory is, not how safe the buildings are.
- **Every icon opens** the data, with the source, the date and the link. It always has a written name too: never colour or drawing alone.
- **No data, no icon**, and the sheet says that we do not know: a missing icon must not look like "no risk".

**To be decided**: which traits to keep, how many to show together, and whether to pick some of them to look for similar municipalities.

### The municipality's page: a single sheet, in pixel art

*Added on 2026-12-31, from the user's notes.* **The players are the municipalities**: by making data available they unlock elements and grow. The reference is no longer so much the
city builder, where towns would all end up looking alike, as the management game with a map and character sheets (the genre of Crusader Kings 3). As always, we take
the genre, not names or art.

Whoever opens a municipality sees **a single page**, all in pixel art, understood at a glance:

- **At the top, the sheet**: inhabitants, area, [traits](#traits-of-municipalities) (the earthquake zone, for example), score, [achievements](#achievements-for-municipalities).
- **In the middle, the game frame**: every piece of information that exists unlocks something to see. Defibrillators appear in their place; with public timetables (GTFS) buses drive around.
- **Where there is no data, a nebula.**
- **Everything can be consulted**: every element opens the data, with the source, the date and the link. It is a game, but also a site to consult.

**Proposals to weigh** (not decided yet):

- **The frame is the real territory**, stylised: the shape of the municipality from the ISTAT boundaries. Every municipality then differs from the others, and positions make sense. What has
  no position, such as the budget, sits in a symbolic building, declared as such.
- **The nebula always says why**: missing, the site is closed to programs, it does not answer, not searched yet. Only the first is a shortcoming of the municipality.
- **Buses**: the real position where there is real time; where there is only the timetable they drive with the words "according to the timetable".
- **Who unlocks what**: elements that come from a national body are shown, but are not to the municipality's credit.
- **The score** stays set aside until milestone 6 of the [roadmap](ROADMAP.md). Until then, achievements take its place in the sheet.
- **Readable**: pixel art for the drawings, ordinary type for long texts, and a list view with the same data.

### Variant to explore: the town as a city to run

*Added on 2026-12-20.* Inspiration: the city-building game genre (the one of SimCity). We take the
genre's mechanics, not the game: name, art and look stay our own and original.

The basic difference: in a city-builder the player builds. Here **the municipality's data build the city**,
and the player explores it, understands it and pushes for it to grow.

| Mechanic of the genre | With us |
|---|---|
| The city grows with its inhabitants | Houses come from the real ISTAT population; lit services come from the published data |
| Districts and zones | Three districts: transparency (category A), services (B), national data (C) |
| Advisors who point out problems | "The transport advisor: bus timetables are missing". Each warning leads to a real remedy (who must act, what to ask) |
| Data views over the city (traffic, pollution) | Views over the index: freshness, readability by programs, doors closed to robots, broken links |
| The city's budget | The real budget, if published as CSV; if there is only a PDF, "the treasure is locked in a parchment" |
| The growth plan | The actions the scorer already computes: "publish X and the town rises by N points" |
| Life in the city | Moving buses (where real time exists), the truck on collection day, today's events |
| The neighbouring city | Nearby municipalities on the region's map, by the same method |
| Free mode | "What if": the player switches on the missing services and sees the score the municipality would have. Useful at school too, for civic education |

**How feasible**:

- The town plan is not the real one: it is generated in a stable way from the ISTAT code (always the same
  for the same municipality). The real map stays for what has a precise place.
- Isometric 2D in the browser (Phaser or PixiJS), CC0 or our own art, no server.
- Large effort; the main risk is that it becomes heavy, or that the look suggests more than the data say.
  Rule: everything visible comes from a dataset, with the legend always at hand.

**How to explore it, step by step**:

1. A paper sketch of one town (Cerignola, for example) with its 30 buildings and their states.
2. The complete "dataset → look" table, for every state.
3. A clickable prototype for a single municipality, with placeholder art.
4. A trial with five people (a teacher, a teenager, an elderly person, a municipal employee, a developer).
5. Decide whether to go on, and how far.

## Decision: the index stays independent

*Decided on 2026-12-20.*

- **This repository is the source**: it collects, checks, scores and publishes the index. It depends on
  nothing that will be built on top of it.
- **Everything else lives in separate repositories**: the virtual municipality, the map, the video game and
  other applications. They read the index, or copy its data into a database of their own, but never change
  it.
- **The link is a public contract**:
  - versioned formats (`schema_version`) and stable addresses;
  - every breaking change is announced, with a new version;
  - applications choose the version they read.
- **How applications receive the data** (to decide in each):
  - they read the published files at every update, with a run of their own on GitHub Actions;
  - or the index notifies them at every update (a `repository_dispatch` event).
- **Their database**: the SQLite file the index will publish ([STORAGE.md](STORAGE.md), decided on 2026-12-22), or one
  built from it, which need no server; a database on a server only if an application really needs one.
- **The licence** (CC BY 4.0) follows the data: applications cite the index and the original sources.

Consequence for the list: idea 1 (API and complete files) is the contract between the index and everything
else, which is why it comes first.
