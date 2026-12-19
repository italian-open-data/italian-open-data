# Open points

> Italian translation: [docs/it/PUNTI-APERTI.md](it/PUNTI-APERTI.md).

Questions and work put aside to settle later, when there is time for a dedicated session. Each point
says why it is open and what would close it. Close a point by moving it to *Closed* with the date
and the outcome.

## Access

| # | Point | Why it is open | What would close it |
|---|---|---|---|
| 1 | **Reading the municipalities on Halley** (34 in the province of Foggia, the largest group) | Halley's transparency portals (`*.halleyweb.it`, `www.halleyweb.com`, `egov.hseweb.it`) reset connections from cloud addresses; Halley-hosted websites forbid unnamed bots in `robots.txt`; Lesina's portal (`halleyegov.it`) does the same. We do not get around either, from another network or through copies. | Halley or the municipalities allow `ItalianOpenDataBot` (draft request: [outreach/halley-access-request.it.md](outreach/halley-access-request.it.md)), or an official read-only export. Then: study the portal and write the adapter. |
| 2 | **Websites unreachable from the cloud** (12 in the province of Foggia; in Bari, more) | Some are Halley, some are not; we cannot tell a block from a fault from here. Since method v0.2 their datasets score 0 until a program can read them. Some block only data-centre addresses: Deliceto (website and Traspare portal) answers HTTP 403 to GitHub's servers since 2026-12-17, while other networks read it. Turi, Cellamare, Acquaviva and Gioia del Colle showed GitHub an anti-bot page on 2026-12-17. Some portals refuse every program, robots.txt included, and the survey now names them (from the address, the page or DNS): Soluzioni PA OpenWeb (403 "The request is blocked": Giovinazzo, Modugno, Acquaviva), ComuneWeb (connection reset: Ruvo di Puglia, Mola di Bari), OpenCity sites behind Bunny Shield (a JavaScript challenge: Molfetta, Noci, Casamassima). | Same request as point 1 for Halley; for the others, ask the municipality and its vendor. |
| 4 | **Parsec's SOAP API** | It exposes write operations without authentication. We never use it. | Report it privately to Parsec. |
| 16 | **Akropolis portals** (`*.akropolis.cloud`; Capurso in the province of Bari) | The page `/fo/` is an Angular app that reads everything from an API (`/bo/api/v1/groups`, `/bo/api/v1/parameters` …); robots.txt does not exist (it redirects to the page). The API answers 401 to a plain request; the public page sends a fixed header, `Authorization: Basic DEPRECATED`, written in its own code and the same for every visitor. Whether a program may send it too was not settled: the session that studied the portal refused to send an authorisation header, and we do not get around access controls. | Decide whether that header counts as an access control; or ask Akropolis (or Capurso) whether `ItalianOpenDataBot` may read the API, or for a public export. Then write the adapter. |

## Coverage and quality

| # | Point | Why it is open | What would close it |
|---|---|---|---|
| 5 | **28 records of category A to research by hand** (December 2026) | The adapters did not find them (no matching section, or no period in titles and files). | A census session, municipality by municipality; the rankings page lists what is missing. |
| 6 | **Foggia: A12 (PIAO) not found by the adapter** | Foggia publishes it under the performance plan section. | Teach the section locator that alternative, or leave it to the person-verified record. |
| 7 | **Category C (C01–C09)** | Data published by other bodies; a source is known (Cruscotto Italia) but not wired. | A reader for Cruscotto Italia. |
| 14 | **Stornara between two portals** | The home page now links a new Maggioli JCityGov transparency portal, which is still empty ("0 risultati"); the publications are on the old one. The records researched by hand are kept; the discoverer finds nothing new. | Check again in a few months; when the new portal fills up, rediscover Stornara. |

## Project

| # | Point | Why it is open | What would close it |
|---|---|---|---|
| 9 | **Code license** | MIT is provisional; EUPL-1.2 is the alternative, designed for public-sector software. | A decision by the maintainers. |
| 10 | **Guide for contributing with AI** | Agreed as a later step: AGENTS.md / CLAUDE.md, a checkbox in the pull request template, an issue form "Report a dataset". | Write it. |
| 11 | **Who verified a record** | `verified_by` should carry the GitHub handle of the person who checked it. | Agree on the handle to use. |
| 12 | **Catalog v0.1 review** | Entries A, B and C were written before the census; the census showed where municipalities publish them. | Review the entries with what the census found. |

## Closed

| Date | Point | Outcome |
|---|---|---|
| 2026-12-16 | GitHub organisation | Created: `italian-open-data`. |
| 2026-12-16 | Name | "Italian Open Data", for now. |
| 2026-12-17 | 13 · Scoring links that robots.txt forbids | Decided: what a program cannot read counts as not published, 0 points (method v0.2). The same holds for whole sites closed to automated clients. Siscom records are now applied. |
| 2026-12-17 | 15 · Reading closed municipalities again | Done: `discover.yml` runs survey, discover and apply every month on every province in the index; new editions enter on their own, and readings that find less are held for a person. |
| 2026-12-17 | 3 · Cagnano Varano | The anti-bot page was gone at the survey of 2026-12-17: its Parsec portal was read (8 of 12 datasets found). |
| 2026-12-17 | 8 · Link check outgrowing its time | Done: rotation. Every night checks the links checked longest ago, each at least every 7 days, within a 2-hour budget; survey and discovery rotate the same way (30 days). `daily.yml` replaces the weekly and monthly runs. |
| 2026-12-17 | 8 · Update cadence | Done: the update (`update.yml`) is always on. It starts every 2 hours and reads only what is due: never read first, then what got old (survey and discovery 30 days, links 7 days, each item spread ±15% so work spreads over the days), then failures after a wait by reason (1 hour doubling for a server that did not answer; 6 hours doubling for an anti-bot page or an access denied; 1 day doubling for an address not found). A run stopped by its budget is continued at once by the next; a run with nothing due commits nothing. Every failure has a reason and a remedy (ask for access, the municipality must fix its site, our work, wait), listed on the site page *Why not updated*; a site that has not answered for 5 tries in a row moves to "ask for access". |
| 2026-12-18 | Platforms of Calabria and Sicily | Studied the 219 municipalities on an unknown platform. 47 were Halley served from the municipality's own server or from Halley Sud and Immedia (now recognised by the /zf/index.php/trasparenza link). New in the catalog (v0.4): Asmenet AV2 (62 municipalities; open to programs, simple pages: the next adapter), Tinn Vision TraspAmm (robots.txt forbids every download), Italsoft Nuvola PA and Intradata (servers that reset connections from cloud networks), eTrasparenza (403 outside Italy), PA33/Enti33, ISWEB, ConTrasparenza, OnlinePA. A municipality on an unknown platform is surveyed again as soon as the catalog changes. Crawl-delay in robots.txt is now honoured (up to 120 s). |
| 2026-12-18 | Asmenet adapter | Done: `asmenet-av2` is `available`. Tried on Calopezzati, Campana, Bonifati, Caloveto and Sant'Andrea Apostolo dello Jonio: 5 to 8 of 12 datasets found, all 132 links working, scores 18 to 38 (they publish, often old editions). Act numbers such as "n. 2099" are no longer read as years. |
| 2026-12-18 | Lazio, Abruzzo and Sardinia | Queued for the update. Rome is listed in IndicePA as "Roma Capitale", not "Comune di Roma": now kept. Sardinia's provinces were reorganised by regional law 9/2023: IndicePA gives its municipalities the new codes 112–119, while the ISTAT list still has 090, 091, 092, 095 and 111; the new codes are mapped to their provinces (Sassari, Nord-Est Sardegna, Nuoro, Oristano, Ogliastra, Medio Campidano, Cagliari, Sulcis Iglesiente). To review when ISTAT publishes the new codes. |
| 2026-12-19 | The rest of Italy | The 64 provinces left (Piedmont to Umbria, 4,961 municipalities) are queued. The update surveys provinces for at most 40 minutes a run and leaves the rest in the queue for the next, so a run keeps its time for discovery, the links and the site. IndicePA names five municipalities without "Comune di" ("Comune Alluvioni Piovera", "Montagna sulla strada del vino"…): now kept, Presicce-Acquarica in Puglia included. Folder names keep accented letters without the accent ("Nabrežina" → "nabrezina"), and a bilingual region or province is named in Italian ("02-valle-d-aosta", "021-bolzano"). The six municipalities of Trieste reset connections from our test network: to watch from GitHub's. Platform studies of the new regions are left for the end. |
| 2026-12-19 | Files past GitHub's limit | Three updates (19 December, 11:02, 14:10 and 18:26 UTC) did their work but could not push it: with the new regions `scores/latest.json` reached 137 MB and GitHub refuses files over 100 MB. The big generated files are now split: scores and discoveries one file per province (`scores/latest/072.json`, `discoveries/latest/072.json`), the link state in 16 parts (`state/latest/0.json`…), the score history and the observations one file per day. A part that did not change is not rewritten. The old single files are read and replaced at the first run. The site no longer copies these files (with all of Italy it would pass GitHub Pages' 1 GB): it links to them in the repository. Still to watch: some pages grow with the index (`discoveries.html` is 14 MB): to split by region later. |
