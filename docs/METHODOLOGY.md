# Scoring methodology (v0.2)

> Italian translation: [docs/it/METODOLOGIA.md](it/METODOLOGIA.md).
> The code that implements this document is [`Scorer.cs`](../src/ItalianOpenData.Cli/Scoring/Scorer.cs).
> Any change to the method bumps its version; every published score states the version used.

> **Set aside since 2026-12-24.** There are not enough data yet for a score that makes sense: the site shows no scores and
> no rankings until there is a new method (milestone 6 of the [roadmap](ROADMAP.md)). The program still computes the
> scores described here, and they are in the database.

## Principles

1. **Measure what citizens experience**: can the data be found, opened, reused, and is it up to date?
2. **Only measure what can be verified automatically and repeated by anyone.** Human judgement is
   limited to the census (does the dataset exist, where).
3. **Open data are data a program can read.** The goal is data that anyone can reuse automatically,
   easily and quickly. What an automated client cannot read (robots.txt forbids it, an anti-bot page
   stands in the way, the server refuses the connection) counts as not published: 0 points.
4. **A component that does not apply is left out** and the total is rescaled (e.g. timeliness of a
   dataset that has no periods).
5. **Every low score comes with concrete actions** to raise it.

### What changed in v0.2 (December 2026)

- A dataset none of whose links a program can read scores **0**, license and documentation included
  (in v0.1 it kept up to 10 points).
- A municipality whose site, or whose "Amministrazione trasparente", is closed to automated clients is
  no longer left out: every dataset nobody could research there is `unreadable` and scores 0.
- Links forbidden by robots.txt count as not working, as broken links already did.

## Status of a dataset

| Status | Meaning | Counts in the indexes? |
|---|---|---|
| `published` | at least one edition has a link | yes |
| `missing` | researched and not found | yes, with 0 points |
| `not_applicable` | does not apply (e.g. no urban buses) | no |
| `to_verify` | not researched yet | no, but lowers the census progress |
| `unreadable` | not researched because the site is closed to automated clients (see below) | yes, with 0 points |

If the municipality has a service flag set to `false` (e.g. `urban_public_transport: false`), the
datasets that depend on it are `not_applicable` whatever their record says.

### Sites closed to automated clients

The [survey](../survey/README.md) opens the home page and the "Amministrazione trasparente" section of
every municipality, as a polite program would: it reads robots.txt first and never gets around it.
If the connection fails while asking for robots.txt, nothing of the site is read until a later try; a page that
sends to another site is read only if that site's robots.txt allows it too.
When it finds the **website** closed (robots.txt forbids it, an anti-bot page, a server that refuses or
drops the connection), every category A and B dataset nobody has researched is `unreadable`; when only
the **transparency section** is closed, the category A ones are. Records a person researched keep
their own score, link by link. The survey states what it saw and when; a municipality that opens its
site is read, and scored, at its next survey: the update (`update.yml`) surveys every municipality at least every 30 days, and a closed site sooner: after 6 hours for an anti-bot page or an access denied, doubling at every new failure.

## Score of a dataset (0–100)

Only links that **work at the last check** count (`ok` or `not_modified`). A link that robots.txt
forbids is not opened, and counts as not working. **If no link of the dataset works, it scores 0**,
whatever the other components would give.

| Component | Max | Rule |
|---|---|---|
| **Availability** | 30 | 30 if the latest listed edition has a working link; 15 if only older editions work; 0 if nothing works |
| **Format** | 25 | best format *actually found* among the working links of the latest available edition: machine-readable (CSV, JSON, XML, GeoJSON, GTFS, GTFS-RT, SHP, KML, ICS, ZIP of data files) 25 · spreadsheet (XLSX, ODS, XLS) 18 · document (PDF with text, web page, Word) 8 · scanned PDF or image 2 |
| **Timeliness** | 25 | periodic datasets only. 25 if the latest available edition is the one that should already be out; 12 if one period behind; 0 if more |
| **Historical completeness** | 10 | periodic datasets only. Share of the last 3 expected periods that are available |
| **License and documentation** | 10 | explicit open license 5 (none stated: 2, because Italian law makes it open by default; non-open license: 0) + landing page describing content and update date 5 |

**Total** = points obtained ÷ maximum of the applicable components × 100. A `missing` or `unreadable`
dataset, and one none of whose links works, scores 0.

### Which edition should already be out?

Each periodic catalog entry has `due_after_months`: how many months after the **start** of a period
its edition is due, grace included. Example: the annual financial statement (A02) is due 17 months
after 1 January of its year, i.e. from June of the following year. On 16 December 2026 the
expected edition is therefore 2025; on 31 May 2026 it was still 2024.

## Indexes of a municipality

- **Publication Index (0–100)**: weighted average of the scores of the researched datasets of
  categories A and B held by the municipality. Weights: high priority 3, medium 2, low 1.
- **Coverage Index (%)**: share of researched datasets (A, B and C) available somewhere: a working
  link from the municipality or from another body (`other_sources`).
- **Category scores**: the same weighted average, per category (C measures other bodies).
- **Census progress (%)**: share of catalog entries that are no longer `to_verify`.

## Fairness rules

- Municipalities of different size are **not ranked against each other**: compare a municipality
  with itself over time, or with others of the same size class. One exception, since 2026-12-23: the main page
  names the three highest and the three lowest of all sizes together, each with its size beside.
- Scores of different method versions are not compared.

## Rankings

The [rankings page](https://italian-open-data.github.io/italian-open-data/rankings.html) applies the
fairness rules above:

- it ranks the **category A score** only: the datasets every municipality must publish in
  "Amministrazione Trasparente", so every municipality is measured on the same list. A dataset added to the catalog after
  the last reading of a municipality says nothing of it, for or against, until the next one, within 30 days;
- a municipality enters when its low or high score speaks of what it publishes, and not of our reading or of a
  closed door: **a sure answer for every category A dataset** (`published` or `missing`), **every file checked** and
  **at least half of them open**. The others keep their score, and the
  [list of the municipalities](https://italian-open-data.github.io/italian-open-data/municipalities/) says why they are out;
- one ranking **per size class**, and a class is ranked only from 3 comparable municipalities;
  ties share a position;
- **regions** (main page): the average of their municipalities in the rankings, only from 20 of them, with how many
  they are beside;
- **the three lowest** are named only when a person has checked that the missing datasets are really missing:
  their codes are in [`catalog/lowest-checked.txt`](../catalog/lowest-checked.txt).
- The method, the code and the raw observations are public: anyone can recompute every number.

## Known limits of v0.2

- The PDF check finds fonts, not OCR quality: a scan with an invisible OCR layer counts as text.
- A spreadsheet that is really a picture of a table counts as a spreadsheet.
- Timeliness of `current`, `continuous` and `on_event` datasets is not judged.
- `documented` is set by hand during the census.
- A server that drops connections from data-centre addresses only (as the update runs in the
  cloud) is closed to automated clients for this method, even if it opens from a home connection.
