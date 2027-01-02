# How much public data can a municipality give?

*Study of 24 December 2026, milestone 1b of the [roadmap](ROADMAP.md). [Italiano](it/STUDIO-DATI.md)*

## In short

- **Mandatory: 95, not 12.** That is how many separate obligations we count in the official list that ANAC, the
  anti-corruption authority, wrote for small municipalities, those under 15,000 inhabitants: 9 out of 10. Our 12 datasets
  (A01–A12) are a choice made at the start, and cover **20** of them.
- **Another 36 are the next step.** They are in the same sections our readers already open: each one takes a few lines of
  configuration, not a new reader.
- **13 are about public contracts**: the right place is ANAC's national database, one for every municipality, which however
  refuses programs from here today.
- **26 stay out**: 11 hold names of people, 15 are texts or contacts, not data to reuse.
- **The optional ones have no number.** No law lists them: a municipality may publish anything it holds that is not
  confidential. Below are the ones useful to a citizen, with who really holds them.

| Group | Obligations | What we do with them |
|---|---|---|
| Already read (A01–A12) | 20 | In the index today |
| In the same sections, not read yet | 36 | Next iterations |
| Public contracts | 13 | From the national database, if it can be read |
| With names of people | 11 | Out |
| Texts, contacts, rare cases | 15 | Out, for now |
| **Total** | **95** | |

## Where the number 95 comes from

ANAC attached to the 2024 update of the National Anti-corruption Plan an
[Excel sheet](https://www.anticorruzione.it/documents/91439/db5c2677-0603-61d2-d658-8b06ed3e0ff8) with "all the publication
obligations that apply to municipalities under 5,000 and 15,000 inhabitants". We counted the entries of the column "name of
the single obligation", leaving out the headings, one entry that only concerns public companies, and "Further data", which is
optional. The PIAO appears twice, as in the original.

- It is **our own count**: counting every single content (curriculum, pay, duration…) would give about 200.
- Many obligations hold **only if the case exists**: a municipality with no companies has nothing to publish.
- Larger municipalities follow the general list of 2016
  ([resolution 1310, annex 1](https://www.anticorruzione.it/en/-/determinazione-n.-1310-del-28/12/2016-rif.-1)), which is
  longer; its entries on contracts were replaced by resolution 264/2023.

## What we collect today

Database of 23 December: 7,893 municipalities in the index, 3,072 whose "Amministrazione trasparente" section one of our
readers opened. The percentages are of these 3,072. The result, dataset by dataset and municipality by municipality, is
already on the [site](https://italian-open-data.github.io/italian-open-data/).

| Dataset | | Obligations | Municipalities where we find it |
|---|---|---|---|
| A01 | Budget forecast | 62 | 2,564 (83%) |
| A02 | Annual financial statement | 63 | 2,505 (82%) |
| A03 | Payments data | 74 | 2,573 (84%) |
| A04 | Payment timeliness indicator | 75 | 2,690 (88%) |
| A05 | Grants and subsidies (counts only) | 61 | 2,424 (79%) |
| A06 | Staff headcount and cost | 16, 17 | 2,688 (88%) |
| A07 | Absence rates | 20 | 2,324 (76%) |
| A08 | Real estate | 65 | 2,417 (79%) |
| A09 | Public works programme | * | 2,365 (77%) |
| A10 | Town planning | 79 | 2,368 (77%) |
| A11 | Environmental information | 80–87 | 1,797 (58%) |
| A12 | PIAO | 1, 89 | 2,214 (72%) |

\* The three-year programme is not an entry of the list for small municipalities; it was in the general one of 2016.

755 municipalities have all 12; 1,912 have at least 10. **The main limit is not which data to look for, but how many sites
let themselves be read:** the site of the other 4,821 municipalities is closed to programs, unreachable, or not read yet.

## What we can add: the trial

We added 24 sections to the configuration, in a trial copy, and read 120 municipalities drawn at random among those where we
find at least 6 of the 12 datasets today (leaving out Halley and Volto, which we do not query from here). We found something in 117: the percentages are of these. It is not an estimate
for all of Italy: it holds for the municipalities we already read, give or take about 9 points.

| Dataset | Obligations | Found | with a file | with a table (Excel, CSV…) | Section empty | Not found or not read |
|---|---|---|---|---|---|---|
| General acts (statute, by-laws) | 1 | **97%** | 89% | 9% | 1% | 4% |
| Budget indicators plan | 1 | **92%** | 90% | 7% | 8% | 2% |
| Yearly report of the anti-corruption officer | 1 | **89%** | 85% | 70% | 0% | 13% |
| Companies and controlled bodies | 5 | **88%** | 83% | 14% | 6% | 8% |
| Criteria for grants | 1 | **86%** | 56% | 3% | 14% | 2% |
| Acts of the evaluation body (transparency check) | 1 | **85%** | 83% | 10% | 3% | 14% |
| Local staff agreements and their cost | 2 | **85%** | 84% | 2% | 14% | 3% |
| Catalogue of data and databases, accessibility | 3 | **83%** | 64% | 9% | 16% | 3% |
| Auditors' reports | 1 | **79%** | 77% | 1% | 14% | 9% |
| Findings of the Court of Auditors | 1 | **78%** | 67% | 0% | 20% | 4% |
| Total amount of staff bonuses | 1 | **77%** | 70% | 15% | 23% | 2% |
| Performance report | 1 | **73%** | 67% | 0% | 25% | 4% |
| Types of administrative procedure | 1 | **72%** | 26% | 8% | 27% | 3% |
| Organisation chart | 1 | **71%** | 26% | 1% | 13% | 18% |
| Rents paid and received | 1 | **70%** | 56% | 11% | 26% | 5% |
| Extraordinary and emergency measures | 1 | **61%** | 41% | 3% | 38% | 3% |
| Cost of each service | 1 | **60%** | 53% | 6% | 39% | 3% |
| Register of access requests | 1 | **58%** | 43% | 10% | 21% | 23% |
| Service charter | 1 | **55%** | 29% | 0% | 40% | 7% |
| Job competitions | 1 | **52%** | – | – | 32% | 17% |
| Non-permanent staff | 2 | **52%** | 42% | 4% | 45% | 4% |
| Time, cost and indicators of public works | 1 | **23%** | 7% | 0% | 69% | 9% |
| Total debts to suppliers | 1 | **16%** | 14% | 3% | 3% | 82% |

- **21 out of 23 are found in at least half of the municipalities.** Together the 23 cover 31 of the 36
  obligations.
- "Section empty" does not have to mean a breach: often the case does not exist, or the data are written in the page's text.
- "Further data", optional, holds something in 79% of the municipalities: different things end up there (speeding fines,
  company cars, recovery plan), to be told apart by keywords.
- "Found" means the section has at least one publication, not that it is up to date, complete or the right one: we did not
  open the files. For job competitions, which may hold names, only counts were kept.
- **The best one is the anti-corruption report:** 70% of the municipalities publish it as a table, nearly always in Excel.
- **Debts to suppliers** have a section of their own in only 16% of the municipalities: for ANAC they belong to the section
  of the timeliness indicator (A04), where we discard them today. That rule is to be changed, not a section added.
- **Time and cost of public works** (23%) is empty in 7 municipalities out of 10: the national database is worth trying first.
- **What it costs:** 24 sections in 120 municipalities took 58 minutes and brought about 90 new links each. For all the
  municipalities we read, that would be some 280,000 more links, besides today's 450,000. The time depends on the suppliers'
  shared servers, which we read one municipality at a time.

### Another way: one source for every municipality

For several obligations, [article 9-bis](https://www.normattiva.it/uri-res/N2Ls?urn:nir:stato:decreto.legislativo:2013-03-14;33~art9bis)
and annex B of Legislative Decree 33/2013 say the data are in national databases. Where these open, they also cover the
municipalities that block us.

| Database | Obligations | Can a program read it? (24 December) |
|---|---|---|
| Conto annuale (SICO), State General Accounting Office | Staff, costs, local agreements | **Done** (C12): the 2024 employees of 7,698 municipalities. One ZIP file of CSV tables a year; costs, absences and local agreements are in the same file |
| BDAP / OpenBDAP, State General Accounting Office | Budgets, public works | The page opens; the data are to be tried |
| Patrimonio della PA, Ministry of Economy | Companies, real estate | No, 403 from here |
| BDNCP, ANAC | Public contracts | No, "Request Rejected" from here |
| PerlaPA, Department for Public Administration | Consultants, assignments | Holds names: out |

### Cruscotto Italia

[Cruscotto Italia](https://cruscotto-italia.dati.gov.it/), by AgID, has a page for each municipality that puts together the data of
some twenty national bodies (CC BY 4.0). Tried on 26 December on two municipalities whose site is closed to us, Cerignola and
Portici: it has seven things we could not reach, and more that we do not collect. **It has exactly our 7,894 municipalities, with
the same codes.**

From the ISTAT code we make the address of the page ([`catalog/portals.yaml`](../catalog/portals.yaml)). **Once a month we also open the
file of each municipality**, one every two seconds, and keep only how many things there are and of when
([STORAGE.md](STORAGE.md#national-portals)). Its robots.txt and its rules of use allow it: their limit is far higher, and for many
municipalities they ask to use these very files.

| Dataset | Who produces it | What is there |
|---|---|---|
| Payments (A03), receipts and payments (C03) | MEF, SIOPE | Totals by item, without who was paid |
| Real estate (A08) | MEF | Buildings and land of the public bodies |
| Public works (A09) | MEF, BDAP | Costs and progress |
| Contracts (C05) | ANAC | The small ones too: ours are only above the European thresholds |
| PNRR projects (C06) | Italia Domani | All of them: ours are only the digital ones |
| Land consumption (C09) | ISPRA | How much land is built on |
| Pharmacies (C10), state schools (C11), fuel stations (C13) | Ministries of Health, of Education, of Enterprise | Since 31 December 2026. We have the original lists, but they are files of all Italy: here a person finds the ones of a municipality, on a map |
| Charging stations (C14) | GSE | All the networks: ours are two |
| Incomes (C15), road accidents (C16), broadband (C17), earthquakes, landslides and floods (C18), hospitals (C19) | MEF; ACI and ISTAT; AGCOM; Protezione Civile and ISPRA; Ministry of Health | New in the catalog. Since 26 December incomes, earthquake zones, hospitals and broadband also come from the original source (below) |

**The source is a detail.** *Decided on 27 December 2026.* Who uses the site wants to know whether the data are there and can be read. So
the tiles, the filters, the main page and the regions count them the same way whoever publishes them, and never name the source; a source added
tomorrow, or by hand, enters the counts by itself (`Reading.Seen`). Which sources they are, only the page of the municipality says.

**The rules.** A dataset can have several sources: each has its label, and the ones we open ourselves come first. Those of Cruscotto Italia
are violet, with the name of who produces the data ("SIOPE 2026", "ANAC 130"). They count among the data that can be looked up, not among
what the municipality publishes: we never say that it does, and the scores do not see them. Until its file is read, hospitals and charging
stations show "?", since they are not everywhere; pharmacies, schools and fuel stations do not, because our lists already say whether there are any. Some topics have a file of their own, which a page or a game can read directly (`json`);
contracts and public works are only in the general file. The site does not lead to that one, because it names people (the register of the
third sector), and we keep nothing of that part. Once a week `iod portals` checks that the page and the files are still there.

## Mandatory, but outside "Amministrazione trasparente"

| Dataset | Who must publish it | In the catalog |
|---|---|---|
| Waste collection calendar and hours, collection centres, separate collection rate, rules of the waste tax | Whoever runs the service; the municipality, when it runs the service or the tariff itself ([ARERA, resolution 444/2019, art. 3](https://www.arera.it/allegati/docs/19/444-19titr.pdf)) | B03 |
| Yearly report on the revenue from traffic fines | Every local authority: on its own site within 30 days of sending it to the ministries ([Highway Code, art. 142 par. 12-quater](https://www.normattiva.it/uri-res/N2Ls?urn:nir:stato:decreto.legislativo:1992-04-30;285~art142)) | New |
| Streets and house numbers (ANNCSU) | The municipality updates the national archive, not its own site | New |

So B03 is not optional, as the catalog suggests: it is an obligation, but it is not in the same place everywhere.

## Optional: the useful ones, and who holds them

The national source is nearly always the better one: it is opened once and covers every municipality, closed sites included.

| Dataset | Who holds it | Can a program read it? (24 December) |
|---|---|---|
| Bus timetables (B01) | Operators, regions | **Done**: 2,224 municipalities |
| Pharmacies (C10) | Ministry of Health | **Done**: 7,148 municipalities |
| Schools (C11) | Ministry of Education | **Done**: 6,885 municipalities |
| Municipal waste and separate collection (C04) | ISPRA | **Done**: all 7,893 municipalities, and the costs in 6,876 |
| Election results (C08) | Ministry of the Interior | **Done**: the national votes of every municipality, the last municipal election of 6,932 |
| Population (C01) | ISTAT | **Done**: residents, births, deaths and moves of all 7,894 municipalities |
| Employees of the municipality (C12) | State General Accounting Office | **Done**: 7,698 municipalities |
| Charging stations (C14) | National single platform (PUN) | No: a map and a list for people, nothing to download. **Done on 26 December** for the networks that publish theirs, see below |
| Land consumption (C09) | ISPRA | One [official table](https://www.isprambiente.gov.it/it/attivita/suolo-e-territorio/suolo/il-consumo-di-suolo/i-dati-sul-consumo-di-suolo) of every municipality, but the site that holds it (snpambiente.it) cuts our connection |
| Budgets (C02), receipts and payments (C03) | State General Accounting Office (OpenBDAP) | Under maintenance: to be tried in January, with the time and cost of public works. siope.it answers 503 |
| Landslides and floods | ISPRA (IdroGEO) | No: robots.txt forbids the data |
| Places of culture | Ministry of Culture | No: robots.txt forbids nearly everything |
| Fuel stations and their prices (C13) | Ministry of Enterprise, [open data](https://www.mimit.gov.it/it/open-data/elenco-dataset/carburanti-prezzi-praticati-e-anagrafica-degli-impianti) | **Done**: 24,029 stations in 5,338 municipalities, renewed every day |
| Incomes (C15) | MEF, [Department of Finance](https://www1.finanze.gov.it/finanze/analisi_stat/public/index.php?opendata=yes) (CC BY 3.0) | **Done**: all 7,894 municipalities, incomes of 2024. One 1 MB file a year |
| Earthquake zones (C18) | [Civil Protection](https://rischi.protezionecivile.gov.it/it/sismico/attivita/classificazione-sismica/) (CC BY 4.0) | **Done**: all 7,894 municipalities, as of May 2025. Landslides and floods stay behind Cruscotto Italia: ISPRA's site about them does not answer our programs |
| Hospitals (C19) | Ministry of Health, beds of each hospital (IODL 2.0) | **Done**: 1,272 places in 736 municipalities, on 1 January 2023, the last year published |
| Broadband (C17) | AGCOM, [coverage reports](https://geo.agcom.it/reportistica/) (open data, no licence named) | **Read in a trial outside GitHub** (all 7,894 municipalities, on 30 September 2026; one 1 MB file a quarter), **not yet by the update**: on 26, 27 and 29 December GitHub got a web page of 7,058 bytes in place of the file, probably because its servers are treated differently. We do not work around it: the update tries again by itself, and meanwhile the data is reached through Cruscotto Italia |
| Road accidents (C16) | ISTAT, its [data service](https://esploradati.istat.it/databrowser/) | Only through Cruscotto Italia: ISTAT's service cuts the connection to us, ACI's page refuses programs, and the Ministry of Transport's portal is out of service (26 December) |
| Digital projects of the recovery plan (C06) | Department for Digital Transformation, [PA digitale 2026](https://padigitale2026.gov.it/open-data) | **Done**: 59,020 projects in 7,891 municipalities, renewed every day |
| Other funded projects (C06) | OpenCoesione, Italia Domani; OpenCUP | No: 403 from here; OpenCUP cuts our connection |
| Public contracts (C05) | ANAC; for the large ones, the [EU tender journal](https://docs.ted.europa.eu/api/latest/search.html) (TED) | ANAC no. **TED done**, with no key: 6,228 calls and results in a year, in 1,189 municipalities. Only contracts above the European thresholds |
| Streets and house numbers | Revenue Agency (ANNCSU) | No, 403 from here |
| Facilities (B04), events (B07) | Each municipality | **Built on 25 December** (`iod services`): the home page links them, see below |
| Traffic zones (B05) and markets (B09) | Ministry of Transport; Lombardy Region | **Done on 25 December**: 571 municipalities with cameras in all Italy; 1,425 markets in 1,000 municipalities of Lombardy. See below |
| Wi-Fi (B08) | Friuli-Venezia Giulia Region | **Done on 25 December** for that region: 749 hotspots in 179 municipalities of 215, 332 of them working. No national source that answers, see below |
| Parking (B05) | Each municipality, in its own way | **Done on 26 December** for 17 municipalities of the province of Bolzano, with the free places in real time; elsewhere no source, see below |
| Defibrillators (B06) | The emergency service of each region | **Done on 25 December** for the province of Bolzano, in 102 municipalities of 116; open in few other places, see below |
| Buses in real time (B02) | Transport operators | **Done on 26 December**: where to ask for them, in 441 municipalities, see below |

"403 from here" means the site refuses this environment: GitHub's servers may get another answer. We never work around a
refusal.

### Defibrillators: the regions have them all, almost none opens them

Whoever has a defibrillator must report it to the emergency service of its area
([law 116/2021, art. 6](https://www.normattiva.it/uri-res/N2Ls?urn:nir:stato:legge:2021-08-04;116)), so every region should have the list.
The law does not say it must be published. What a program finds (25 December 2026, first look):

| Where | What there is | Can a program read it? |
|---|---|---|
| Province of Bolzano | [Open data](https://data.civis.bz.it/dataset/collocazione-defibrillatori) of the civil protection: 381, 284 of them within reach at any hour | **Done**: 102 municipalities of 116 |
| Emilia-Romagna | [Regional register](https://opendata.comune.bologna.it/explore/dataset/progetto-dae/), CC BY 4.0, on the portal of Bologna | No: its robots.txt forbids the API and the downloads. Only the part of [Ferrara](https://dati.comune.fe.it/dataset/dae) is open elsewhere: 280 |
| Trento, and 5 municipalities of Apulia (Lecce, Martina Franca, Crispiano, Palagianello, Specchia) | One list each | **Yes** |
| Lombardy | [A map for people](https://www.areu.lombardia.it/web/home/mappa-dae-lombardia); as data only Desio (2017) and Lissone (2018) | Not as data |
| Sardinia | [A search for people](https://registrodae.areus.sardegna.it/) | Not as data |
| Lazio | The register is behind a login | No |
| Friuli-Venezia Giulia | Nothing in the open data portal | No |
| Calabria, Liguria, Basilicata, Piedmont, Umbria, Marche, Abruzzo, Sicily | Portal under maintenance, in error or not answering from here | To be tried again |
| Aosta Valley, Veneto, Tuscany, Campania, Molise | Not found yet | To be looked for |

The reader of Bolzano is done; the other open lists cover a handful of municipalities. The way forward is a letter, not code: ask Emilia-Romagna
and Bologna to let programs in (the data are already open), and the other regions to publish the list the law makes them keep.
We would keep only how many there are in each municipality and the link: the lists also hold phone numbers.

### Facilities and events: the home page already says where they are

The sites redone with the funds of the recovery plan follow one model, with *Vivere il Comune*, *Luoghi* and *Eventi*. On 25 December we opened the home
page of 60 municipalities taken at random among those that open (without Halley and a few others): 47 answered.

| Link on the home page | Municipalities of 47 | What is behind it |
|---|---|---|
| Offices | 43 | not opened |
| Events | 41 | 26 opened: something in about half; the others are empty, or filled by a script a program does not run |
| Places | 38 | 25 opened: something in 24 |
| Topics “Parking”, “Market”, “Traffic zones” | 2 to 5 | too few |

About 5,800 home pages open, so *Places* should reach over 4,000 municipalities. **The survey opens that page anyway:** the link costs no request, and seeing
whether the page is empty costs one or two a month. To keep: the address and how many places are listed, never the list. A link to an empty page does not
count as found. For offices there is also one [daily file of IndicePA](https://indicepa.gov.it/ipa-dati/dataset/unita-organizzative) (CC BY 4.0) for all of Italy; it also names people, so
only counts could be kept.

**Built on 25 December 2026** as a step of the update of its own (`iod services`, [STORAGE.md](STORAGE.md#places-and-events)) and not inside the survey: that would
have taken a month to pass everywhere. The home page is opened once more the first time, then only if a link is missing or broken. Trial in the
provinces of Forlì-Cesena, Bari and Vercelli: of 94 municipalities read, places in 81 and events in 34 (in 44 the page is empty, in 7 a program cannot
tell what is on it, 7 sites want a password).

### Traffic zones, markets, Wi-Fi, parking: two good sources, a partial one, none

Tried on 25 December 2026, official sources only and only where robots.txt allows it.

| Data | Source | What there is | Worth it? |
|---|---|---|---|
| Limited traffic zones | [Ministry of Transport](https://www.mit.gov.it/normativa/autorizzazioni-per-le-zone-traffico-limitato-ztl-ai-comuni), a PDF with a line per municipality, new every January | 571 municipalities allowed to control the zone with cameras (27 January 2026; one is there twice). Typed by hand: 16 names and a few provinces are wrong, and we set them right | **Done**: all Italy, 40 KB |
| Markets | [Lombardy Region](https://www.dati.lombardia.it/d/68zx-njaw), open data (CC0), updated on 22 December 2026 | 1,425 markets in 1,000 municipalities of 1,501: 971 with day and hours, 454 only with the place | **Done**, saying that it is Lombardy only |
| Markets | Emilia-Romagna | Only a report with the totals; the search for people is closed to programs | No |
| Markets | [Veneto](https://www.regione.veneto.it/web/attivita-produttive/al-dettaglio-su-aree-pubbliche) | A calendar in PDF every year: robots.txt forbids the documents | No |
| Wi-Fi | [Friuli-Venezia Giulia](https://www.dati.friuliveneziagiulia.it/d/53ur-f9mj), open data (IODL 2.0) | 749 hotspots in 179 municipalities of 215, renewed every night: 332 work, 232 have problems, 185 are in a state the region does not know | **Done**, saying that it is that region only |
| Wi-Fi | Provinces of Trento and Bolzano | 254 hotspots, still at 2016; 22 hotspots | No |
| Wi-Fi | [Piazza Wifi Italia](https://wifi.italia.it), Umbria | They should have open data, but close our connection | To be tried again |
| Wi-Fi | [WiFi4EU](https://digital-strategy.ec.europa.eu/en/library/wifi4eu-networks-maps), European Commission | Maps in PDF of 2022, with dots | No |
| Parking | Open data portals: Lombardy, Trento, Lecce | A list per municipality, about 50 in Lombardy, nearly all still at 2021 | No |
| Parking | [Open Data Hub](https://databrowser.opendatahub.com/dataset/table/mobility/v2/flat/ParkingStation) of South Tyrol (CC0) | 74 areas in 17 municipalities tell their free places, now. Left out: the ones silent for over a week (Trento and Rovereto stopped in 2023), the places for subscribers, a public toilet | **Done**: where to ask, never how many places |
| Charging stations | The same Open Data Hub: Neogy and Route220 (CC0) | 866 stations in 291 municipalities tell their free sockets, now, most of them in Trentino and South Tyrol. Left out: the ones silent for over a week and a list with no state, where every socket is a row | **Done**: a new dataset (C14); where to ask, never how many sockets are free. The national platform (PUN) has every station, but only as a map |

To be in the list of the traffic zones means being allowed to use cameras: a municipality that is not there can have a zone watched by its police. A
municipality outside Lombardy does not have "no market": we do not know. The site says both. We keep how many there are and the link, not the lists.

### Buses in real time: South Tyrol, Tuscany, Rome, Bari and perhaps Turin

Tried on 26 December 2026, in the morning of a holiday. The timetable that goes with each says which municipalities it serves.

| Publisher | What it publishes | Municipalities | Answer | A web page can read it |
|---|---|---|---|---|
| [STA, South Tyrol](https://gtfs.api.opendatahub.com/v1/dataset) | JSON: positions, delays, notices; CC0 | 126, 10 of them outside the province | 223 buses, 90 seconds old | **Yes** |
| [Tuscany Region](https://dati.toscana.it/dataset/rt-oraritr) (Autolinee Toscane) | GTFS-RT: positions, delays, notices; CC BY | 300 | 266 buses, 4 minutes old | No |
| [Roma Servizi per la Mobilità](https://romamobilita.it/sistemi-e-tecnologie/open-data/) | GTFS-RT: positions, delays, notices; no licence found | 11 | 776 buses, 15 seconds old | No |
| [AMTAB Bari](https://www.amtab.it/it/openmobilitydata) | JSON: positions, delays; no licence found | 4 | 42 buses, 26 seconds old | No |
| [GTT Turin](https://aperto.comune.torino.it/dataset/feed-gtfs-real-time-trasporti-gtt) | GTFS-RT; marked non-commercial | 276 | None from here: GitHub's servers will try | ? |

**Done**: 441 municipalities, 717 if Turin answers. The index keeps the address, the licence, the format, whether it answers, how
fresh and how full the last answer was; **never a bus, a trip or a position**: who wants them asks the address
([STORAGE.md](STORAGE.md#live-data-of-the-buses)). No feed was found for Bologna (a service that answers stop by stop), Milan, Genoa,
Palermo and Trento; Cagliari refuses programs. South Tyrol also brought its timetable: from 6 municipalities to all 116.

## Proposed order

*The plan that came out of this, with what has to change first, is milestone 1c of the [roadmap](ROADMAP.md).*

1. **Data with figures, in the sections already open:** anti-corruption report, budget indicators, companies, bonuses, rents,
   cost of services, debts to suppliers. Configuration only.
2. **Audit documents and services:** auditors' reports, findings of the Court of Auditors, service charter, procedures,
   statute and by-laws. Configuration again, but these are the groups with the most links.
3. **Open national sources:** pharmacies, schools, waste, elections, population, staff accounts. One reader per source, then
   all 7,893 municipalities.
4. **Job competitions and traffic fines:** useful, but they need rules to keep names and ranking lists out.
5. **Waste calendar (B03):** the most useful to citizens and the hardest, because it has no single place.
   *Studied on 28 December 2026* ([results](../studies/waste-calendar/README.md)): 37 municipalities of 100 have one on their site, 46 with the
   operators; it is a PDF or an image, never a table, so the site can only link it, with its year.
   *Built the same day* for 17 operators, 728 municipalities: section `calendars` of `catalog/national-sources.yaml`; and on the municipalities' own
   sites, with `iod services` ([STORAGE.md](STORAGE.md#places-and-events)).
   *Studied on 2 January 2027* ([results](../studies/waste-places/README.md)): the recycling centre, for 24 municipalities of 100, and bulky
   waste, 18 of 100, almost always "on request".

Each step joins the update that already runs. The cost to watch is time: more sections mean more pages per municipality, so
steps 1 and 2 are to be added in groups, measuring the round.

## The 95 obligations

The number is ours, in the order of ANAC's list.

- **Already read (20):** Integrated activity and organisation plan (PIAO) (1); Annual staff accounts (16); Cost of permanent staff (17); Absence rates (20); Grants awarded (61); Budget forecast (62); Annual financial statement (63); Real estate (65); Payments data (74); Payment timeliness indicator (75); Town planning (79); Environmental information (80); State of the environment (81); Pollutants (82); Measures affecting the environment (83); Measures protecting the environment (84); Reports on environmental law (85); Human health and safety (86); The Ministry's environment report (87); PIAO, anti-corruption section (89).
- **Next iterations (36):** Statutes and regional laws (5); Organisation chart (11); Non-permanent staff (18); Cost of non-permanent staff (19); Local staff agreements (23); Cost of the local staff agreements (24); Job competitions (26); Performance evaluation system (27); Performance plan (28); Performance report (29); Total amount of staff bonuses (30); Distribution of bonuses (aggregated) (31); Supervised public bodies (32); Companies the municipality has a share in (33); Decisions on those companies (34); Controlled private bodies (35); Diagram of the relations with those bodies (36); Types of administrative procedure (37); Criteria for grants (60); Budget indicators plan (64); Rents paid and received (66); Acts of the evaluation body (transparency check) (67); Auditors' reports (68); Findings of the Court of Auditors (69); Service charter (70); Cost of each service (72); User satisfaction with online services (73); Total debts to suppliers (76); Electronic payments (pagoPA) (77); Time, cost and indicators of public works (78); Extraordinary and emergency measures (88); Yearly report of the anti-corruption officer (91); Register of access requests (96); Catalogue of data and databases (97); Rules on data reuse (98); Accessibility objectives (99).
- **Public contracts (13):** Automation of procurement (42); Calls to complete unfinished works (43); Notice that no programme was written (44); Qualification system (45); Public investment projects (with their CUP code) (47); Public debate on large works (50); Tender documents (51); Equal opportunities, award phase (53); Award of local public services (54); Equal opportunities, execution phase (56); Sponsorship contracts (57); Extreme urgency and civil protection (58); Project financing (59).
- **With names of people (11):** Holders of political office (9); Former holders of political office (10); Consultants (12); Municipal secretary and managers (13); Former managers (14); Middle managers (15); Outside assignments of employees (21); Members of the evaluation body (25); Award committees (with CVs) (52); Technical advisory board (with CVs) (55); Anti-corruption officer (name) (90).
- **Texts, contacts, rare cases (15):** References to the laws that govern the body (2); General administrative acts (3); Strategic planning documents (4); Disciplinary code and code of conduct (6); Calendar of new administrative duties (7); Governing bodies and their powers (8); National collective agreements (a reference) (22); Contacts for self-declarations (38); Decisions of political bodies (agreements) (39); Decisions of managers (agreements) (40); Class actions (71); ANAC decisions on the body (92); Violations found (93); Civic access (contacts) (94); Freedom of information (contacts) (95).

Among the 36, some documents may hold names (job competitions, non-permanent staff, representatives in companies): before
adding them we decide what to keep, as for grants, where only counts remain.
