# Contributing

> In italiano: [docs/it/CONTRIBUIRE.md](docs/it/CONTRIBUIRE.md).

The most useful contribution is **researching datasets**: finding out whether a municipality
publishes what the catalog expects, and where. No programming needed: only editing small YAML files.

## Research a dataset

1. Open the municipality folder, e.g. `territories/16-puglia/071-foggia/071020-cerignola/datasets/`.
2. Pick a file whose `status` is `to_verify`. The comment at the top says what to look for.
3. Search the municipality website (start from *Amministrazione Trasparente*), the regional
   portal and dati.gov.it.
4. Fill in the record and open a pull request. CI validates it automatically.

### Found it

```yaml
expected: A02
status: published
holder: Comune di Cerignola
landing_page: https://www.comune.cerignola.fg.it/...   # the page that presents the data
license: CC-BY-4.0          # SPDX id; null if no license is stated
documented: true            # the page says what the data is and when it was last updated
editions:
  - period: "2024"          # in quotes
    distributions:
      - url: https://.../rendiconto-2024.pdf
        declared_format: PDF
      - url: https://.../rendiconto-2024.xlsx
        declared_format: XLSX
  - period: "2025"
    status: missing         # expected but not found
curation:
  verified_by: "@your-github-handle"
  verified_on: 2026-12-20
  notes: null
```

### Not found

```yaml
expected: A05
status: missing
other_sources:              # optional: someone else publishes it
  - publisher: MEF - BDAP
    url: https://...
    declared_format: CSV
curation:
  verified_by: "@your-github-handle"
  verified_on: 2026-12-20
  notes: "Searched Amministrazione Trasparente > Sovvenzioni: section empty."
```

### Does not apply

Set `status: not_applicable` and explain why in `curation.notes`. For public transport, set
`urban_public_transport: false` in `municipality.yaml` instead.

## Field reference

| Field | Values |
|---|---|
| `status` | `published`, `missing`, `not_applicable`, `to_verify` |
| `period` | `"2024"`, `"2024-S1"` (half), `"2024-Q3"` (quarter), `"2024-11"` (month), `current`. Must match the dataset frequency |
| `declared_format` | CSV, JSON, GEOJSON, XML, RDF, ICS, GTFS, GTFS-RT, SHP, KML, API, XLSX, XLS, ODS, PDF, HTML, DOCX, DOC, ODT, ZIP |
| `license` | SPDX id: CC-BY-4.0, CC-BY-SA-4.0, CC0-1.0, IODL-2.0, ODbL-1.0… |

Editors with the YAML extension (e.g. VS Code + Red Hat YAML) validate and autocomplete the files
using the schemas in `schema/`.

## Rules

- **Never** link or copy files with personal data beyond what the municipality itself publishes
  by law; never touch the *albo pretorio*.
- Link the official source, not a copy on another website.
- Do not edit generated files (`README.md` in the territories, `observations/`, `state/`, `scores/`).

## Add a municipality

1. Create `territories/<region>/<province>/<istat>-<name>/municipality.yaml` (copy an existing one).
2. Run `iod scaffold <istat-code>` to create its 30 records.

## Teach the survey a new platform

When `iod survey` reports a municipality as *unknown platform*, open its transparency page and look
for what only that vendor writes: the host name of its portal, a CSS or script path, a footer credit.
Add an entry to [`catalog/platforms.yaml`](catalog/platforms.yaml) (the file explains every field),
run `iod survey --istat <code>` to check that it is now recognised, and `iod validate`. One entry
usually covers many municipalities at once. Never add a marker that would help to get around a
robots.txt refusal or an anti-bot page.

## Run the tool locally

Requires the .NET 10 SDK (for the AOT build on Linux also `clang` and `zlib1g-dev`).

```bash
dotnet test
```

```bash
dotnet publish src/ItalianOpenData.Cli -c Release -r linux-x64 -o out
```

```bash
./out/iod validate
```

```bash
./out/iod run --only 071020
```

`iod --help` lists every command and option.
