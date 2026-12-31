# Roadmap

*Written on 2026-12-21. A short list of milestones, to keep track of where we are going. Ideas and studies
are in [VISION.md](VISION.md); open questions in [OPEN-POINTS.md](OPEN-POINTS.md).*
*[Italiano](it/ROADMAP.md)*

Each layer is built on the one below it and only reads it: the index stays independent (see *Decision: the
index stays independent* in [VISION.md](VISION.md)).

| # | Milestone | Status |
|---|---|---|
| 1 | Collect the data, always | almost done |
| 1b | Public data beyond *Amministrazione trasparente*, bus timetables first | started: bus timetables indexed |
| 1c | The other mandatory data: lighter site first, then one group at a time | started: the site is ready |
| 1d | Fresh data in the shortest time: measure and improve the updates | continuous, started |
| 2 | Store the data so it is easy to get and explore | decided, to build |
| 3 | The GitHub page: every piece of data readable at once, after every update | partly done |
| 4 | The game: the municipality as a city to run | idea |
| 5 | The portal: the data shown the ordinary way | idea |
| 5b | The site in English, in a project of its own built from the database we publish | planned, after the data and the pages |
| 6 | Scoring: a new method, once the data are there | set aside |
| — | Asking vendors and municipalities to open what is closed | after 1 and 3 |
| — | Across all of them: REST API and hosting | to decide |

## 1. Collect the data, always

A GitHub Action that never stops: it surveys every municipality, discovers the datasets, checks the links and
commits what changed. Data with errors and gaps is fine, as long as every gap says why.

- **Done:** all of Italy (7,894 municipalities), workflow every hour with self-dispatch, a reason for each item
  not updated, files split under GitHub's limits.
- **Left:** adapters for the platforms not read yet (ComuneWeb, Municipium,
  the last unknown ones) and the quality points in OPEN-POINTS.md (empty sections).
- **Done when:** the workflow runs for a month without failures and every municipality has a reading, or a
  reason it has none.

## 1b. Public data beyond *Amministrazione trasparente*

*Added on 2026-12-23.* Today the adapters look only for the 12 datasets of category A. The other 18 of the catalog
(services, B; data held by other bodies, C) were researched by hand in the three pilot municipalities at most. Many
are not on the municipality's site at all: they are in regional or national sources, where one reading covers many
municipalities and no adapter per platform is needed.

**The rule does not change: index, don't copy.** We keep the address where each piece of data can be fetched, who
publishes it, its format, license and date. A file may be opened to learn what it covers, then it is thrown away.

**First: bus timetables (GTFS)**, B01 and B02.

1. **Measured on 2026-12-23**, on the feeds of two open catalogs (Mobility Database, Transitous) that a program may
   open. Municipalities with at least one bus stop of a feed still valid: **1,954 (25%, 38% of the population)** from
   official sources; 5,331 (68%, 78% of the population) adding two services that rework the data of others (BusOne,
   free for non-commercial use only, and one for Sicily). Almost complete with official sources alone: Sardinia,
   Calabria, Tuscany.
2. **Built on 2026-12-24**: `iod transit`, part of the normal update, every 7 days per feed. On the first try 27 of the 31
   feeds in [`catalog/transit-feeds.yaml`](../catalog/transit-feeds.yaml) could be read: **2,224 municipalities (28%, 42% of the
   population)**, Bologna and Ferrara included. For each one: the link, who publishes it, the stops, the lines and the last
   day covered; never the feed ([STORAGE.md](STORAGE.md#bus-timetables)).
3. Lines with all their stops in one municipality are told from the ones that pass through: 236 municipalities have some.
4. **On the site since 2026-12-24**: the page of each municipality says who publishes the timetable, the stops, the
   lines, until when it is valid and the official link; “Buses”, under the local services, opens the file.
5. **Real time since 2026-12-26** (GTFS-Realtime): South Tyrol, Tuscany, Rome, Bari, and Turin if it answers: 441 municipalities. At every run each
   address is asked once, to say whether it answers and how fresh it is; the index gives the address and never keeps a bus ([study](DATA-STUDY.md)).
   Showing the buses on a map is for the portal, which would ask the addresses itself: today a web page can read only South Tyrol's, the others need a server.

**Decided on 2026-12-23: official sources only, for now**: feeds published by the operator, the municipality or the
region. A feed reworked by others is not indexed, even where it is the only one.

**Still to clarify:** whether a program may read the public catalog of the national access point (cciss.it), where
many official feeds are: its robots.txt sends to a login page, so we have not opened it. And the official feeds closed to
programs or broken: Naples (ANM's file is on a server whose robots.txt forbids it), Milan and Lecce (access denied), Nuoro
and Sassari (the address leads to Google's home page).

**Then: what else can be collected.** A study, not a list of promises. For each candidate: who holds it, whether it
is open and under which license, whether a program may read it, how many municipalities it covers, how often it
changes, whom it helps, and whether it holds personal data (if so, it stays out).

- *Already in the catalog:* waste collection, municipal facilities, parking and restricted traffic zones,
  defibrillators, events, Wi-Fi, markets (B03–B09); population, accounts, SIOPE payments, urban waste, public
  contracts, funded projects, election results, land use (C01–C09).
- *New candidates, to verify:* public competitions, health services, air quality, landslide
  and flood risk, places of culture.

**The study was done on 2026-12-24:** [How much public data can a municipality give?](DATA-STUDY.md) In short: 95 mandatory
obligations for small municipalities, of which our 12 datasets cover 20; another 36 are in the sections our readers already
open, and a trial on 120 municipalities found most of them; the best optional ones come from open national sources.
What to add, and in which order, is milestone 1c.

**One cycle for everything.** A new kind of data joins the update that already runs, with the same rules on what is due.
Only the starting point changes: a regional or national source is opened once and its data are assigned to all the
municipalities it covers, instead of once per municipality. These data do not enter the score for now (milestone 6).

- **Done when:** every municipality says whether a GTFS feed covers it, and every candidate has a yes, a no or a
  "not now" with its reason.

Where the idea comes from: *Scenario: the virtual municipality* in [VISION.md](VISION.md).

## 1c. The other mandatory data: a plan before adding them

*Added on 2026-12-24, after the [study](DATA-STUDY.md). The first group of data is built.*

**What is missing.** The law's 95 obligations do not become 95 datasets: many are parts of the same one, and 39 stay out or
come from a national database. We had 12, and since 2026-12-24 we have 36, traffic fines included. Only the time and cost of public works is missing, because its national database is closed for maintenance: the goal is **37 mandatory datasets**, in seven themes,
plus the local services.

| Theme | We have | To add |
|---|---|---|
| Budget and payments | Budget (A01), accounts (A02), payments (A03), payment times (A04), budget indicators (A13), cost of each service (A14), debts to suppliers (A19), traffic fines (A36) | – |
| Grants and services | Grants (A05), service charter (A25), procedures (A26), criteria for grants (A27) | – |
| Staff | Headcount and cost (A06), absences (A07), bonuses (A15), local agreements (A30), performance (A31), job competitions (A32), temporary staff (A33); beside them, the employees in the State's accounts (C12) | – |
| Organisation | PIAO (A12), statute and by-laws (A28), organisation chart (A29) | – |
| Assets and companies | Real estate (A08), rents (A16), companies (A17), other controlled bodies (A35) | – |
| Territory and works | Public works (A09), town planning (A10), environment (A11), emergency measures (A34) | Time and cost of works |
| Checks | Anti-corruption report (A18), auditors' reports (A20), Court of Auditors (A21), transparency check (A22), access requests (A23), accessibility and catalogue of data (A24) | – |
| Residents and vote | Population (C01), elections (C08) | – |
| Local services | Buses (B01), pharmacies (C10), schools (C11), waste figures (C04) | The others of category B; see the study for who holds them |

Apart from these: public contracts (national database).

**Three things would break if we just added them.** Measured on 24 December:

| | Today | With the 23 new datasets | Limit |
|---|---|---|---|
| Site | 606 MB in two languages, 94% of it municipality pages; 314 MB in Italian, 119 MB after step 1 | about 950 MB in two languages, 500 MB in Italian, 150 MB after step 1, and more with every municipality that opens | 1 GB (GitHub Pages) |
| Files to check every week | 135,000, some 135 GB in all | about 220,000 | our time and the suppliers' servers |
| Reading the sections | 12 per municipality | the slowest supplier needs about 25 hours for a full round | 30 days for a round: enough |
| Database | 340 MB (58 MB compressed) | about 550 MB | 2 GB per file of a release |
| Icons for each municipality | 21 | 44 | what a person can take in |

So the site comes first, then the checks; reading is not the obstacle. The figures of the second column are estimates from the
trial on 120 municipalities.

### The plan

Each step is measured before the next one starts.

1. **Lighter pages.** *Done on 2026-12-24.* The detail of the datasets (editions, files, outcome of every link) was 71% of a
   municipality page, most of it the frame of 30 boxes, often empty. It is now in one compressed JSON file per
   municipality, `data/municipalities/<ISTAT code>.json.gz`, which the page loads and shows; the page itself keeps the icons,
   each with the period of the latest file and the way to it. The site went from 314 MB to 119 MB, and shows the same data;
   the details of all the municipalities take 14 MB. It is also the JSON file per municipality that milestone 2 lacked, and
   what the game needs. A check warns over 600 MB and does not publish a site over 800 MB.
2. **Themes instead of icons.** *Done on 2026-12-24.* The list of municipalities shows one tile per theme, each with how many
   of its data open ("3/4"), "–" when we do not know; a click shows the names of the data, with the way to each file. The
   municipality page, the main page and the regions have one box per theme. The filter by single dataset stays. The theme is
   a field of the catalog, so a new dataset adds a line, never an icon. *Controls* appeared with its first dataset, in step 4. The addresses of the files, which the list used to load all together (9.6 MB), now come one municipality
   at a time: the site went from 119 MB to 108 MB.
   *Done when:* adding a dataset to the catalog changes no page layout.
3. **Check each file as often as it needs.** *Built on 2026-12-24, to be confirmed after the first full week.* Every link was
   checked again after 7 days. The first rule made the files of past years monthly; the measures then showed that the year is
   not what counts: of 2,815 files read again after five days or more, 1 had changed; of 55 web pages, 48. So a file that
   opens and never changed (105,000 of 135,000 links) now waits 30 days, a web page as long as it has stayed the same, and
   what does not open 7 days. Simulated over eight weeks: from about 110,000 requests a week to 25,000 on average, 64,000 in
   the busiest week, late in January. The busiest update so far checked 33,600 links in two hours.
   *Done when:* a week of checks fits in the updates of that week, with the new data too.
4. **Then the data, one group at a time.** They fill in during the normal 30-day round, with no special run. After each
   group we look at site, time and database, and at a sample of the documents found; only then the next one.
   1. *Data with figures:* anti-corruption report, budget indicators, companies, bonuses, rents, cost of services, debts to
      suppliers. *Built on 2026-12-24 (A13–A19), being filled in until late January.* Tried on 60 municipalities the study had
      not used; 57 could be read. Found: companies 84%, budget indicators 82%, anti-corruption report 81%, debts 60%, rents
      54%, bonuses 49%, cost of services 32%. Debts went from the study's 16% to 60% because they are now looked for where ANAC
      puts them, among the payment times. Titles about single payments, leases and appointments are left out, so bonuses,
      rents and costs are fewer than in the study. Of 648 new links checked, 78% open, 8% are forbidden by robots.txt, 13% did
      not answer (nearly all on two servers) and 1% are broken. About 14 new links for each municipality, some 50,000 in all.
      A municipality not read again yet is judged only on the data already looked for.
   2. *Open national sources:* pharmacies and schools, then waste, elections, population, staff accounts. One reading covers
      every municipality, closed sites included. **Pharmacies and schools done on 24 December 2026** (`iod national`,
      [STORAGE.md](STORAGE.md#national-lists)): 20,783 pharmacies and dispensaries in 7,148 municipalities and 50,176 school
      places in 6,885. Every item found its municipality, thanks to a table of 161 old codes that the next sources can use
      too. It costs 27 MB, and only when a new edition is out: every week for the pharmacies, once a year for the schools.
      **Waste done on 24 December 2026:** ISPRA has the 2025 figures of all 7,893 municipalities, and the cost of the service
      for 6,876 of them; each page leads to ISPRA's own page of that municipality. 4 MB a year.
      **Elections done on 24 December 2026:** last European, general and referendum votes for all 7,893 municipalities, last
      municipal election for 6,932 (the other 961 are in the four regions that run them), last regional one for 6,194. Each leads to the ministry's file of that day. The first reading takes about 160 MB, then one file for each vote.
      **Population done on 24 December 2026:** ISTAT's official residents of all 7,894 municipalities on 1 January 2026, in place of
      an estimate that was exact for 923 of them and over 5% off for 18; and the file on births, deaths and moves. 9 MB a year.
      The comparison also found a mistake in IndicePA, which gives Caines and Rifiano (Bolzano) the same ISTAT code: Rifiano was
      missing from the index. Now there are 7,894 municipalities, and the survey says when a code is given twice.
      **Staff accounts done on 24 December 2026:** the State General Accounting Office has the 2024 figures of 7,698
      municipalities, 324,946 permanent employees. The other 196 have none there: some have their staff in a union of municipalities,
      others probably did not send the figures. 14 MB a year. It adds to the theme of the staff and does not
      count for it: the municipality must publish its own all the same. With this the group is finished.
      **Digital projects done on 25 December 2026,** the first optional one after it: 59,020 projects of the recovery plan in 7,891 municipalities, from the file PA digitale 2026
      renews every day; read once a week, 20 MB.
      **Fuel stations done on 25 December 2026:** a new dataset (C13), 24,029 stations in 5,338 municipalities, from the Ministry of Enterprise; 4 MB a week.
      **Contracts above the European thresholds done on 25 December 2026** (C05): 6,228 calls and results in a year, in 1,189 municipalities, from the EU tender journal (TED); 27 MB a week. The smaller contracts stay with ANAC, which does not let programs in.
      **Traffic zones and markets done on 25 December 2026** (B05, B09): 571 municipalities allowed to watch their zone with cameras, from the Ministry of Transport, and 1,425 markets in 1,000 municipalities of Lombardy, the first list of a region. Half a megabyte a week.
      **Wi-Fi done on 25 December 2026** for Friuli-Venezia Giulia (B08): 749 hotspots in 179 municipalities of 215, 332 of them working. For the rest of Italy we wait for Piazza Wifi Italia to answer.
      **Defibrillators done on 25 December 2026** for the province of Bolzano (B06): 381 defibrillators, 284 of them within reach at any hour, in 102 municipalities of 116. For the other regions, the letters, after 10 January.
      **Parking and charging stations done on 26 December 2026,** the first lists of things that change by the minute ([REAL-TIME.md](REAL-TIME.md)): 74 parking areas in 17 municipalities of the province of Bolzano (B05) and a new dataset (C14), 866 charging stations of two networks in 291 municipalities. Only where to ask; just over a megabyte a week.
      **Cruscotto Italia (AgID) done on 26 December 2026:** for every municipality, 16 datasets, most of which we cannot reach or do not collect, five of them new in the catalog (C15–C19); how much it has there is read once a month ([DATA-STUDY.md](DATA-STUDY.md#cruscotto-italia)). **Several sources for the same dataset** done the same day: the page of a municipality has a row for each dataset and a label for each source, and `sources` in its file has them all. **Original sources of incomes, earthquake zones, hospitals and broadband** done the same day: four more national lists ([DATA-STUDY.md](DATA-STUDY.md#optional-the-useful-ones-and-who-holds-them)).
   3. *Audit documents and services:* auditors, Court of Auditors, transparency check, access requests, accessibility and
      catalogue of data; service charter, procedures, criteria for grants; statute and by-laws, organisation chart; staff
      agreements, performance report. *Built on 24 December 2026 (A20–A31), being filled in during the normal 30-day round.*
      Tried on 90 municipalities the study had not used, all of them read: on average 8.7 of the 12 were found. On the second half:
      statute and by-laws 86%, transparency check 86%, staff agreements 84%, auditors 82%, performance 77%, criteria for grants 73%, Court of
      Auditors 71%, service charter and organisation chart 66%, procedures 57%, access requests 55%, accessibility 48%. Of 1,281
      new links 84% open, 15% are forbidden by robots.txt, 5 do not work. About 28 new links for each municipality, some 87,000 in all.
      - Left out: papers that name people (who the auditor is, evaluations of one employee, delegations, single payments of
        grants), and opinions on every change to the budget.
      - The requests a municipality may cost for opening its files were 80, set for 12 datasets: with more, the last ones lost their files
        on some portals. They are now 220, at the same pace; a test keeps them in step with the catalog.
      - Two were moved to the next group. Emergency measures: many are orders about single citizens. Time and cost of public works:
        often only a link to the national database, which is under maintenance.
   4. *Those that need rules first.* **Rules approved on 24 December 2026.** First tried on the titles collected in
      119 municipalities during the study. All built, but the time and cost of works; the waste calendar is optional and comes later.
      - **Job competitions.** We keep the link to the file of the call, only if its title says call, notice or selection. Never
        ranking lists, results, admitted or other candidates, boards, minutes, dates of the tests: the law makes municipalities publish the
        ranking lists too (art. 19 of legislative decree 33/2013), so they are in the same section. Never the page of a competition, which lists them all. A call
        leaves the index after 12 months. The national portal inPA forbids programs (robots.txt). 
        *Built on 24 December 2026 (A32).* Tried on 180 municipalities. In the first 90, under titles that were clean, 231 files of 399 had to stay
        out (ranking lists, candidates, boards): so the file itself must say it is the call, and in doubt it is left. In the other 90, 21
        have a recent call with a file, 35 an empty section or only old calls, 14 calls without a date, which we count and do not link; of 49 files
        none is a ranking list. A municipality is read every 30 days: this is an index, not an alert for people looking for a job.
      - **Non-permanent staff.** Only tables and total costs. No contracts, hirings, appointments, extensions or lists of
        people: since 2016 the list of names is no longer due (art. 17). This leaves 39 of the 61 municipalities that have something. "We have none" counts
        as an answer. *Built on 24 December 2026 (A33).* Tried on 140 municipalities the study had not used: 50 have tables, 60 an empty section; what is
        left out of the titles is left out of the file names too.
      - **Emergency measures.** No titles and no links to single acts: only how many there are and the link to the section, as for grants
        (A05). Of 656 titles 404 are orders, which may be about people, and much of the rest dates from Covid.
        *Built on 24 December 2026 (A34).* On the same 140: 79 have some, 876 in all, 49 an empty section.
      - **Other controlled bodies.** Public bodies supervised and private ones controlled, such as consortia, foundations and special agencies; not who sits on
        the boards. *Built on 24 December 2026 (A35).* On the same 140: 43 have something, 80 an empty section. In one city the page listed 284 notices of
        every kind: so the title must name a body.
      - **Time and cost of public works.** From the national database (BDAP), when its maintenance ends: not from the municipalities' sections. *Still closed on
        24 December 2026 at 20:00 UTC:* to be tried again in January.
      - **Traffic fines.** From the national source: the Ministry of the Interior publishes the reports of every body, zero ones too
        ([circular 11/2026](https://dait.interno.gov.it/documenti/circ-dait-011-finloc-05-02-2026.pdf), in Italian). They are on
        `finanzalocale.interno.gov.it`, whose robots.txt redirects to an ordinary page: it says neither yes nor no. Reading it was approved on 24 December 2026. On the
        municipalities' own sites the report is found in only 17 of 119.
        *Built on 24 December 2026 (A36).* The ministry has no file for everyone, only a page for each municipality: the site leads there, with the last
        year reported. One page every two or three seconds, read while an update does the rest: about six hours the first time, in several updates, and none
        gets longer. A page with the last year expected is not asked for again until the July after. Of the first 140 read, 133 have the report on 2025, 5 only older
        ones, 2 none: a union can have reported for them, so it does not count as missing.
      - **Waste calendar.** Optional and with no fixed place: 1 municipality of 119 has it among its transparency pages. First a study on 100 municipalities, starting from the
        municipality's site and from the operator it points to; one link for each municipality, with its year. *Ready on 25 December 2026* ([sample and
        program](../studies/waste-calendar/README.md)): done on 28 December 2026: 37 municipalities of 100 have a calendar on
        their side, 46 with the operators, some of which list all their municipalities in one page. **The operators are built:** 17 of them give the link
        for 728 municipalities with one page each, read every week with the national lists. **The municipalities' sites are built too** (28 December 2026, `iod services`): the search of the study, about six requests for each site, every 30 days. To build: more operators. No national list helps: ARERA's register of who runs the
        service in each municipality is open only to the operators.
      - **Places and events.** Optional. *Built on 25 December 2026* (`iod services`): the pages the municipality's own site has for them, every 30 days; only where they are
        and how much they list ([study](DATA-STUDY.md#facilities-and-events-the-home-page-already-says-where-they-are)).
      - **Empty section.** For data that exist only if the case does (Court of Auditors, companies, rents, competitions, temporary staff,
        emergencies) the site says "empty section: there may be nothing to publish" and does not count it as missing. *Built on 24 December 2026*; the scores (milestone 6) will have to follow the same rule.
      - **For all of them:** if a title names a person the link is not kept, and in doubt it stays out. *Since 24 December 2026* the same goes for the names of the files; *since 31 December* the filter also knows the titles that are only a name and a surname, alone or with words of offices.

- **Done when:** the 37 mandatory datasets are read for every municipality that lets us in, the site is under 500 MB, and
  every round ends on time.

## 1d. Fresh data in the shortest time

**Goal:** what a municipality publishes reaches the index as soon as possible, with updates as short as possible. It is
maintenance that never ends: sites, suppliers and data change, and every new dataset adds work. So it has no end date, but
figures to watch and a list of things to try, one at a time.

### What we watch

| Figure | On 24 December 2026 | Where we want it (a proposal, to review with the figures) |
|---|---|---|
| Delay: from the day something is published to the day it is in the index | up to 30 days, the time between two readings of a section | 7 days for what comes out often |
| Length of an update | 47 to 271 minutes in the last seven that ended; 16 in the first with the shorter waits, with little to do | under 30 minutes when there is little to do |
| Requests for each change found | in the first repeat checks, 3,074 links for 49 changes | fewer every month, with the same delay |

### What we know

- **Files stay the same, web pages do not** (milestone 1c, step 3). What is new is almost always a new file, found by reading
  the section again, not by opening the old files again. So the requests saved on the files should go to the sections.
- **With little to do, the time goes into sites that do not answer.** On 24 December the survey took 28 minutes of an update
  of 47: 174 of its 315 municipalities were unreachable, many of them waited for up to 25 seconds at each request.
- **One silent server holds hundreds of sites.** On 24 December 1,422 municipalities did not answer the survey: 879 of them are on 12 servers,
  where not one site answered. Of the 70 to 80 minutes some searches for documents took, all but the first 5 to 10 were spent on Halley's sites, which
  cut our connections: over 900 municipalities asked one by one, and none read.
- **When a slow supplier comes back, it fills the update.** The night of 24 December, after days of cut connections, Halley's servers answered some
  municipalities: 36 read in two hours, one every three or four minutes, because they are slow and we ask three at once at most. The search for documents used all of its 120 minutes, for 143 municipalities of 485,
  and everything else waited. Now it stops after 60: the same readings, in more updates, and what is found comes out earlier.
- **There are holes. In the update before, the survey closed almost no municipality for about 35 minutes, then went on.
  Very probably because of one portal (TINN): its requests ended one every 30 seconds, and the municipalities waiting for their turn on it held
  every place.
- **GitHub skips most of the scheduled starts:** from 21 to 24 December 3 or 4 a day out of 12, and up to 6 and a half hours without an update.
- **Our own limits are not to be touched:** one request every 2 seconds per site, 3 at once per supplier, robots.txt. Faster
  means asking for fewer things and waiting less for nothing, never pressing harder on a server.

### What to try, in order

1. **Write down the time of every step.** *Done on 24 December 2026:* the table `run_step` ([STORAGE.md](STORAGE.md)) has, for each
   step, its length and how much was due, read, failed and left alone. Left: the same by supplier.
2. **Remove the waits for nothing.** *First part done on 24 December 2026, confirmed for the survey:*
   - a server that leaves 10 requests in a row without an answer is not asked again until the next update. It is tried again every time, on
     other sites of its own: when it comes back, all its municipalities are read at once. On the logs of the last updates the
     search for documents would have gone from 70–80 minutes to about 10–15, the survey to about half;
   - the municipalities that wait for a slow portal no longer take the places of the others;
   - a site that has just failed to answer is not asked for another of its pages;
   - the update is scheduled every hour instead of every two, because GitHub skips many starts. If the empty hours stay, look for a
     start that does not depend on GitHub's schedule.

   First update with all this, on 24 December at 16:00 UTC: 16 minutes. The survey closed 136 municipalities in 3 minutes, and
   left 81 of them in peace; in the update before, 315 had taken 28. The search for documents took 5 minutes for 134
   municipalities, but Halley's were not due: its gain is still to be seen. The national lists took 1 minute.

   *Second part done on 24 December 2026:* in an update of 14 minutes, the database was written and read back 7 times, about 30 seconds each,
   and published 5 times; the last `git pull` took 39 seconds to download the whole history. Now:
   - all the steps are one command, which reads the database once and saves it once. Longer updates save and publish it every 20
     minutes, once a step ends;
   - a server that did not answer the survey is not waited for again by the search for documents and by the links;
   - `git pull` runs only if something else was pushed meanwhile.

   Before this, an update with almost nothing to do took 7 minutes. Of these, over 4 were not reading: saving,
   publishing, the site. In the first update with all this, from 17:59 to 22:17 UTC, that part took 2 and a half minutes, 39 seconds of
   which for a `git pull` that is usually not needed. The next update, the
   same evening, took 19 minutes: Halley had stopped answering again and 819 of its municipalities were left in peace, but a single slow
   municipality held the search for documents for 6 minutes. An update with almost nothing to do is still to be measured.

   The first of the two took 4 hours and 18 minutes, nearly all of it for Halley, whose servers had started answering again: two hours in the search
   for documents, and 864 of the 1,233 links checked, about 7 a minute. In each of the three steps of the links the other suppliers were
   almost finished before the end, and the update went on for Halley alone.

   *Third part done on 25 December 2026.* The night before, the same again: 3 hours and 44 minutes, 14 municipalities read in 77 minutes, 11 of
   them Halley's. Halley takes 22 seconds for an answer on average, all the others under 3. Now the program times the answers, and a supplier over
   8 seconds is slow. Slow suppliers are read as before, together with the others. But when only they are left, the search for documents goes on for
   10 minutes, the survey and each step of the links for 5, then the step closes: what is left comes in the next update, which starts at once. And
   in the last third of its time the search starts no slow municipality, because each can take 25 minutes.

   The same day: a municipality read before a dataset was added is read again without waiting for its 30 days. The 23 datasets added on
   24 December had been looked for in fewer than 100 municipalities, and the others were due from 16 January.

   *Fourth part done on 25 December 2026.* In the first update of the second reading of Italy, 199 municipalities were read in 69 minutes: each search now looks for 35
   datasets instead of 12, so per dataset it goes about as fast as before. But 16 places in all were too few: the first five or six suppliers in line, three
   municipalities each, held them all, and hundreds of municipalities of free suppliers waited. Now the places are 48, and 32 for the links instead of
   12; a supplier still gets three requests at once at most. On the real queue the simulation, which gives the measured pace for 16 places, says three times as
   many in the first hour. The end does not move: 722 municipalities of Maggioli are on one server, and at three at once they take about 19 hours of reading.

   *Measured on 25 December 2026, in the third update:* 481 municipalities read well in the first hour, against 187 in the update before: 2.6 times as many. The same update
   showed a waste: of a check of links that lasted 36 minutes, the last 28 went on for 8 sites. Now a check ends 5 minutes after only 8 sites are left, and
   what they still have comes first the next time.

   *Fifth part done on 28 December 2026.* When a reader learnt to read more, or a dataset was added, the whole municipality was read again: all the 35 datasets,
   for the one or two that could change. On 28 December 992 municipalities were waiting for that, for 1,665 sections of 34,720. Now only
   those sections are read; the rest stays as it was found, with its date, and is read again when its turn comes. Tried on four municipalities, one per supplier: 4 to 8
   seconds instead of 5 to 7 minutes for Siscom, ComWeb and jCityGov, 53 seconds instead of 15 minutes for MyCity. In the first update with this, the same evening, 801 municipalities were read or tried in 32 minutes, against 165 in 76 minutes a few hours before, and the whole update took 62 minutes instead of 2 and a half hours. The next two took 23 and 8.
   And a municipality whose supplier takes longer than the time left, by those read so far, waits for the next update: in the update of 15:54 UTC the last
   four had kept everything else waiting for 9 minutes.

   Left: the waste calendars that dozens of municipalities keep on one slow host of Halley's made the step of the services last 21 minutes instead of 10.

   *Sixth part done on 30 December 2026.* Halley takes about 16 minutes for each municipality, because its sites want 20 seconds between two requests: when it answers, an update lasted up to 2 hours and 50 minutes,
   and everything else waited. Now the platforms marked `slow` in `catalog/platforms.yaml` are read in the background, from the search for documents to the end of
   the update, for an hour at least. A version is saved and published while the reading goes on,
   so what the other steps learned no longer waits; a reading still at work 20 minutes after the end is dropped, and comes first next time.
   In the first update, the same afternoon, the other steps ended in 45 minutes and the database came out twice before the end.

   *Seventh part done on 31 December 2026.* In the night an update lasted almost 3 hours again: the three checks of the links used all their 40 minutes, waiting for the files of Halley, one
   every 20 seconds on each site. Now those links are read in the background too, one at a time for each supplier, so that the other places stay with the municipalities still to read.
   This also mends a mistake of the day before: the check of the links counted its waits by itself, so a site read by two steps at once could get twice the requests it wants. Now every request, whoever
   makes it, takes its turn in the same queues.
   To be measured on the next updates.

   **How the readings are spread.** Each item is due by its own last reading, 30 days ± 15%, and the shift is fixed for each municipality. So what was read on one day does not fall due on one
   day. Forecast on 30 December for January: the search for documents at most 417 municipalities a day, instead of 1,352; the survey 410 instead of
   1,255; the waste calendars about 660 instead of 5,270. The last week of January stays the busiest; every further round spreads them more.

   More memory for SQLite, another setting of the memory of the program and a build for speed made no difference on a save (38 seconds): not kept.

   Left: Tuscany's timetable, 6 and a half minutes of download every week during which nothing else goes on.
3. **Learn when each dataset comes out.** From the dates of the new editions: how often each section really changes, by
   dataset and by supplier. It takes some weeks of history. Then read the sections when something is expected (the payment
   times after each quarter, the budgets in spring), and the quiet ones less.
4. **Ask only "has it changed?".** For 22% of the links the server gives what is needed to ask without sending the file
   again. For the sections: a page of the supplier that lists the latest publications, where there is one, instead of 12
   sections.
5. **Tell real changes from noise.** A web page can differ only by a date or a code. On a sample: how many of the changes are
   real, and whether the fingerprint can skip the rest.

**How it goes on:** once a month, and after each new group of data, we look at the three figures, choose the slowest thing and
try to fix it; what was tried, and what it gave, is written here. A change that makes the data older or the updates longer is
taken back.

## 2. Store the data

How to keep the collections so they are easy to get and explore.

- **Before:** YAML records (236,790 files, about 200 MB of content that take 1.1 GB on disk) and JSON split by province.
  The git history grew with every update.
- **Decided on 2026-12-22:** one **SQLite database** is the source of the collected data. The update writes it and
  publishes it on GitHub Releases, never in git. Code, catalog and people's corrections stay in git as text. The site
  and one JSON per municipality are built from the database. The design, the schema and the steps are in
  [STORAGE.md](STORAGE.md).
- **Done:** since 2026-12-23 the update works on the database and publishes it; the old files are out of git.
- **Done:** one JSON per municipality, for the pages and the game (2026-12-24, see *One file per municipality* in
  [PLAN.md](PLAN.md)).
- **Done when:** the update commits no data, and the site, scores and downloads come from the database.

## 3. The GitHub page

The most important and most informative part of the project: the readable face of the source of truth, which
every other layer is built on. Rebuilt at every update.

- **Today:** a site in Italian (English was taken off on 2026-12-24: see milestone 5b). The main page says at a glance how many municipalities we can read, and which data
  they have; the list of the municipalities has a tile for every theme, with the data inside, the outcome of the reading and
  the reason, with search and filters; every region has a summary, province by province. Then reasons, survey and discoveries.
- **Left:** the downloads of milestone 2. Buses come from the official timetables; the other local
  services (waste, parking…) have a place but nobody searches them automatically yet.
- **Limit:** GitHub Pages sites up to 1 GB (108 MB on 24 December).

## 4. The game

The city-builder view: each municipality as a city whose buildings are its datasets, updated periodically and,
for buses, in real time.

- Reads the files of milestone 2, never the sources directly.
- **To decide:** load the data in memory or from a database. One municipality weighs a few hundred KB: a file
  per municipality is enough for the game, and SQLite in the browser (sql.js, DuckDB-Wasm) for queries across
  municipalities.
- **Real-time data the game can already use**, with addresses and examples, are in [REAL-TIME.md](REAL-TIME.md): the buses in 441 municipalities (South Tyrol, Tuscany,
  Rome, Bari), the free places of the car parks in 17 municipalities of the province of Bolzano, the free sockets of 866 charging stations, and every day the fuel prices of all Italy. **The index gives the
  address, the game asks the source.**
- They cannot come from GitHub Actions (every hour at best). South Tyrol's can be read by the game itself, in the browser; the others need a small server that asks and passes them on (see below).
- **Achievements** (idea of 28 December 2026): beside the leaderboards, goals each municipality unlocks with what it publishes ("Open doors", "Speaks to machines",
  "Always fresh"…). Positive only, each with the data that prove it; they need no score. [First list and rules](VISION.md#achievements-for-municipalities).
- **Extra, to weigh last:** the weather, shown in the same game style (rain, sun, snow over the city). It would come
  from an open weather source, still to choose, read live by the game and not stored in the index.

## 5. The portal

The ordinary view of the data, for citizens who do not want a game: search a municipality, see its datasets
and its score. Last or in parallel with milestone 4. It is cheaper than the game and can share the same files
and components.

## 5b. The site in English

*Added on 2026-12-24.* Two languages doubled the space of the site, and the goal now is to consolidate the data and the way
they are shown. So the site is in Italian only; English comes back later, outside this repository.

- **How:** a second project on GitHub. An Action of its own downloads the latest database from our
  [releases](https://github.com/italian-open-data/italian-open-data/releases/latest), builds the pages and publishes them on
  its own GitHub Pages, with a 1 GB limit of its own. It never reads the sites of the municipalities and never changes the data.
- **Ready already:** the English words stay in the program: `iod site --language en` writes the same site in English.
- **When:** after steps 1 and 2 of milestone 1c, so that the pages are not made twice.
- **Good for others too:** it proves that anybody can build a site of their own from the database, without asking us.
- **Done when:** the English site updates by itself after every new version of the database.

## 6. Scoring

*Set aside on 2026-12-24.* A score makes sense when the data it measures are there. Today there are the 12 datasets of
*Amministrazione trasparente*, not even complete, and every new kind of data would change the scores. We come back to
it when milestone 1b has brought the data we need. Until then the current method (v0.2) does not change.

What we know already, to start from:

- **More data must never lower a score.** The current index is an average: a municipality at 78 that publishes one
  more dataset worth 40 goes down. One way out: a base of 0–100 for the data the law requires, plus extra points for
  the others.
- **A missing dataset is not always a fault:** a small town may have no buses, and we often cannot know.
- **Who publishes:** if the operator or the region publishes the data, does the municipality get the points?
- **National data equal for everyone** (population, for example) say nothing about the municipality.
- **Closed is not the same as missing:** today both are worth 0.
- **Municipalities of different size:** compared together or apart.

- **Done when:** the new method is written, agreed and applied to data that cover most of Italy.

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
