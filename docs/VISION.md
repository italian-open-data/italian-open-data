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
- **Pages too heavy** (`discoveries.html` is already 14 MB): split by region.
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
