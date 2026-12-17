# Italian Open Data

**An independent, citizen-built index of the public data published by Italian municipalities:
what exists, where it is, in what state, and what is missing.**

🇮🇹 [Leggi in italiano](README.it.md)

Public bodies publish a lot of data, but it is scattered across hundreds of websites, often in
formats nobody can reuse, and nobody keeps track of what is missing. This project keeps that
track, in the open:

- a **catalog** of the datasets every municipality is expected to publish;
- for each municipality, a **record per dataset**: where it is, which editions exist, in which format;
- a weekly **automatic check** of every link: does it work, did the content change, what format
  is the file really, is it a scanned PDF or a page served in place of the file;
- a **transparent score** per municipality, with the concrete actions that would raise it;
- a **public statistics page** with aggregate figures, and all the raw data as open data.

We **index, we don't copy**: data stays at its official source. We store descriptions, check results
and file fingerprints.

<!-- iod:stats:start -->
## Latest figures

*Updated automatically by the weekly run on 2026-12-17 · scoring method v0.2*

| | |
|---|---:|
| Municipalities indexed | **61** |
| Datasets researched | **1019** of 1830 (55.7 %) |
| Published · Missing · Not applicable · Closed to robots | 197 · 73 · 2 · 747 |
| Links checked | 889, working **94.2 %** |
| Machine-readable files | **0.8 %** of working links (CSV, JSON, XML, GTFS…) |
| Closed to robots | **39** of 61: their website or Amministrazione trasparente cannot be read by a program: their data score 0 |

| Municipality | Publication index | Coverage index | Census |
|---|---:|---:|---:|
| Accadia | 2.9 | 9.1 | 36.7 % |
| Alberona 🔒 | 0 | 0 | 70 % |
| Anzano di Puglia 🔒 | 0 | 0 | 70 % |
| Apricena 🔒 | 0 | 0 | 70 % |
| Ascoli Satriano 🔒 | 0 | 0 | 70 % |
| Biccari | 57.5 | 91.7 | 40 % |
| Bovino 🔒 | 0 | 0 | 40 % |
| Cagnano Varano 🔒 | 0 | 0 | 70 % |
| Candela | 6.5 | 8.3 | 40 % |
| Carapelle | 40.1 | 66.7 | 30 % |
| Carlantino 🔒 | 0 | 0 | 70 % |
| Carpino 🔒 | 0 | 0 | 70 % |
| Casalnuovo Monterotaro 🔒 | 0 | 0 | 70 % |
| Casalvecchio di Puglia | 66.5 | 100 | 36.7 % |
| Castelluccio Valmaggiore 🔒 | 0 | 0 | 70 % |
| Castelluccio dei Sauri | 44.2 | 54.5 | 36.7 % |
| Castelnuovo della Daunia | 53.9 | 91.7 | 40 % |
| Celenza Valfortore | 32.9 | 50 | 33.3 % |
| Celle di San Vito | 36.6 | 54.5 | 36.7 % |
| Cerignola 🔒 | 11.6 | 15 | 66.7 % |
| Chieuti 🔒 | 0 | 0 | 70 % |
| Deliceto | 58 | 90 | 33.3 % |
| Faeto | 44.8 | 63.6 | 36.7 % |
| Foggia | 61.5 | 75 | 66.7 % |
| Ischitella 🔒 | 0 | 0 | 70 % |
| Isole Tremiti 🔒 | 0 | 0 | 70 % |
| Lesina 🔒 | 0 | 0 | 40 % |
| Lucera 🔒 | 0 | 0 | 70 % |
| Manfredonia | 63.6 | 100 | 36.7 % |
| Mattinata 🔒 | 0 | 0 | 70 % |
| Monte Sant'Angelo | 63.6 | 91.7 | 40 % |
| Monteleone di Puglia 🔒 | 0 | 0 | 70 % |
| Motta Montecorvino | 56.7 | 91.7 | 40 % |
| Ordona | 47.9 | 63.6 | 36.7 % |
| Orsara di Puglia | 57.9 | 90.9 | 36.7 % |
| Orta Nova 🔒 | 0 | 0 | 70 % |
| Panni 🔒 | 0 | 0 | 70 % |
| Peschici 🔒 | 0 | 0 | 70 % |
| Pietramontecorvino | 47.3 | 75 | 40 % |
| Poggio Imperiale 🔒 | 0 | 0 | 70 % |
| Rignano Garganico 🔒 | 0 | 0 | 70 % |
| Rocchetta Sant'Antonio 🔒 | 0 | 0 | 40 % |
| Rodi Garganico 🔒 | 0 | 0 | 70 % |
| Roseto Valfortore 🔒 | 0 | 0 | 70 % |
| San Giovanni Rotondo 🔒 | 0 | 0 | 40 % |
| San Marco In Lamis 🔒 | 0 | 0 | 70 % |
| San Marco La Catola 🔒 | 0 | 0 | 70 % |
| San Nicandro Garganico 🔒 | 0 | 0 | 70 % |
| San Paolo di Civitate 🔒 | 0 | 0 | 70 % |
| San Severo 🔒 | 0 | 0 | 70 % |
| Sant'Agata di Puglia 🔒 | 0 | 0 | 70 % |
| Serracapriola 🔒 | 0 | 0 | 70 % |
| Stornara | 22.7 | 47.4 | 70 % |
| Stornarella 🔒 | 0 | 0 | 40 % |
| Torremaggiore 🔒 | 0 | 0 | 40 % |
| Troia | 62.6 | 100 | 36.7 % |
| Vico del Gargano | 58 | 83.3 | 40 % |
| Vieste 🔒 | 0 | 0 | 70 % |
| Volturara Appula | 32.7 | 45.5 | 36.7 % |
| Volturino 🔒 | 0 | 0 | 70 % |
| Zapponeta 🔒 | 0 | 0 | 40 % |

🔒 closed to robots: what nobody could research there scores 0 (method v0.2).

In alphabetical order: municipalities of different size, and with different shares researched, are not comparable. 🏆 **[Rankings](https://italian-open-data.github.io/italian-open-data/rankings.html)**: category A only, same size, full research only.

**Platform survey** (61 municipalities): platform recognised for 60, robots.txt forbids automated access for 21, website unreachable from the cloud for 12 → [details](survey/README.md)

📊 **[Open the statistics page](https://italian-open-data.github.io/italian-open-data/)**: charts, history and all the data as open data.
<!-- iod:stats:end -->

## Pilot

Three municipalities of different size in the province of Foggia (Puglia):
**Foggia** (large), **Cerignola** (medium) and **Stornara** (small).
→ [Browse the territories](territories/)

## How it works

```
catalog/expected.yaml           what should exist (30 datasets in 3 categories)
territories/…/datasets/*.yaml   what we found, researched by people
        │
        ▼  iod check  (weekly, GitHub Actions)
observations/YYYY/MM.csv        every check, forever (append-only)
state/latest.json               the last known state of every link
        │
        ▼  iod score · iod report · iod site
scores/                         indexes and their history
territories/…/README.md         a readable report per municipality
GitHub Pages                    aggregate statistics
```

- [Action plan](docs/PLAN.md)
- [Scoring methodology](docs/METHODOLOGY.md)
- [Open points](docs/OPEN-POINTS.md): questions put aside for later
- [How to contribute](CONTRIBUTING.md): researching a dataset only takes a browser and a YAML file

## The `iod` tool

A single binary written in C# (.NET 10, Native AOT):

| Command | |
|---|---|
| `iod validate` | check the catalog and every record (errors with file, line and column) |
| `iod scaffold <istat>` | create the records to research for a municipality |
| `iod check` | check every link politely (robots.txt, 2 s between requests to the same host) |
| `iod score` · `iod report` · `iod site` | compute scores, write reports, build the statistics site |
| `iod run` | all of the above |
| `iod discover --province <code>` | for municipalities on a platform with an adapter, find the editions of each dataset in their *Amministrazione trasparente* ([results](discoveries/README.md)) |
| `iod apply` | turn the discoveries into records marked `verified_by: iod-discover`, to be reviewed by a person; records a person has verified are never touched |
| `iod survey --province <code>` | recognise the software platform of every municipality's website and *Amministrazione trasparente* ([results](survey/README.md)) |

## Licenses

- Code: [MIT](LICENSE)
- Catalog, records, observations and scores: [CC BY 4.0](LICENSE-DATA)

Data linked from this archive belongs to its publishers and keeps their licenses.

---

*Italian Open Data is a civic, independent project. It is not affiliated with any public
administration.*
