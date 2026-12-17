# Scoring methodology (v0.1)

> Italian translation: [docs/it/METODOLOGIA.md](it/METODOLOGIA.md).
> The code that implements this document is [`Scorer.cs`](../src/ItalianOpenData.Cli/Scoring/Scorer.cs).
> Any change to the method bumps its version; every published score states the version used.

## Principles

1. **Measure what citizens experience**: can the data be found, opened, reused, and is it up to date?
2. **Only measure what can be verified automatically and repeated by anyone.** Human judgement is
   limited to the census (does the dataset exist, where).
3. **Never reward or punish what cannot be measured.** A component that does not apply is left out
   and the total is rescaled.
4. **Every low score comes with concrete actions** to raise it.

## Status of a dataset

| Status | Meaning | Counts in the indexes? |
|---|---|---|
| `published` | at least one edition has a link | yes |
| `missing` | researched and not found | yes, with 0 points |
| `not_applicable` | does not apply (e.g. no urban buses) | no |
| `to_verify` | not researched yet | no, but lowers the census progress |

If `municipality.yaml` sets a service flag to `false` (e.g. `urban_public_transport: false`), the
datasets that depend on it are `not_applicable` whatever their record says.

## Score of a dataset (0–100)

Only links that **work at the last check** count (`ok` or `not_modified`).

| Component | Max | Rule |
|---|---|---|
| **Availability** | 30 | 30 if the latest listed edition has a working link; 15 if only older editions work; 0 if nothing works |
| **Format** | 25 | best format *actually found* among the working links of the latest available edition: machine-readable (CSV, JSON, XML, GeoJSON, GTFS, GTFS-RT, SHP, KML, ICS, ZIP of data files) 25 · spreadsheet (XLSX, ODS, XLS) 18 · document (PDF with text, web page, Word) 8 · scanned PDF or image 2 |
| **Timeliness** | 25 | periodic datasets only. 25 if the latest available edition is the one that should already be out; 12 if one period behind; 0 if more |
| **Historical completeness** | 10 | periodic datasets only. Share of the last 3 expected periods that are available |
| **License and documentation** | 10 | explicit open license 5 (none stated: 2, because Italian law makes it open by default; non-open license: 0) + landing page describing content and update date 5 |

**Total** = points obtained ÷ maximum of the applicable components × 100. A `missing` dataset scores 0.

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
  with itself over time, or with others of the same size class.
- Scores of different method versions are not compared.

## Rankings

The [rankings page](https://italian-open-data.github.io/italian-open-data/rankings.html) applies the
fairness rules above:

- it ranks the **category A score** only: the datasets every municipality must publish in
  "Amministrazione Trasparente", so every municipality is measured on the same list;
- a municipality enters once **all its category A datasets are researched** (none `to_verify`);
  until then its partial score is shown apart, with the reason;
- one ranking **per size class**, and a class is ranked only from 3 comparable municipalities;
  ties share a position.
- The method, the code and the raw observations are public: anyone can recompute every number.

## Known limits of v0.1

- The PDF check finds fonts, not OCR quality: a scan with an invisible OCR layer counts as text.
- A spreadsheet that is really a picture of a table counts as a spreadsheet.
- Timeliness of `current`, `continuous` and `on_event` datasets is not judged.
- `documented` is set by hand during the census.
