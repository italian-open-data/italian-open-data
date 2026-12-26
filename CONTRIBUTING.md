# Contributing

> In italiano: [docs/it/CONTRIBUIRE.md](docs/it/CONTRIBUIRE.md).

The most useful contribution is **researching datasets**: finding out whether a municipality
publishes what the catalog expects, and where. No programming needed: only editing small YAML files.

## Research a dataset

What people check goes in one file per municipality, `corrections/<ISTAT code>.yaml`. The program never writes these
files, and what they say wins over what it finds.

1. Open the page of the municipality on the [site](https://italian-open-data.github.io/italian-open-data/municipalities/):
   it says what was found, what is missing and what nobody has looked for yet.
2. Pick a dataset and search the municipality website (start from *Amministrazione Trasparente*), the regional portal and
   dati.gov.it.
3. Write it in the municipality's file, creating it if there is none
   ([an example](corrections/071054.yaml)), and open a pull request. CI validates it automatically.

A dataset written here replaces the **whole** record the program had: list all the editions that matter, not only the one
that was wrong. When the program finds a newer period, the record stays yours and goes into the list of the records to
review. Take it out of the file, and the program takes care of it again.

### Found it

```yaml
istat_code: "071020"
datasets:
  A02:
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
    curation:                   # who checked it and when: required
      verified_by: "@your-github-handle"
      verified_on: 2026-12-20
      notes: null
```

### Not found

```yaml
  A05:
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

Set `status: not_applicable` and explain why in `curation.notes`. For public transport, say it of the municipality instead.

### The municipality itself

Only the fields to correct: `name`, `size_class`, `population`, `website`, `transparency_section`, `open_data_portal`,
`federated_catalogs`, `services`.

```yaml
istat_code: "071054"
municipality:
  website: https://www.comune.stornara.fg.it
  services:
    urban_public_transport: false
```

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
- Do not edit `survey/README.md`, `discoveries/README.md` and the figures of the main page: the update writes them.

## Teach the survey a new platform

When `iod survey` reports a municipality as *unknown platform*, open its transparency page and look
for what only that vendor writes: the host name of its portal, a CSS or script path, a footer credit.
Add an entry to [`catalog/platforms.yaml`](catalog/platforms.yaml) (the file explains every field),
run `iod survey --istat <code>` to check that it is now recognised, and `iod validate`. One entry
usually covers many municipalities at once. Never add a marker that would help to get around a
robots.txt refusal or an anti-bot page.

## Add a bus timetable

Does the operator, the municipality or the region publish its timetables in GTFS? Add the address to
[`catalog/transit-feeds.yaml`](catalog/transit-feeds.yaml) (the file explains every field), run `iod validate` and
`iod transit <id>` to see which municipalities it covers. Official sources only: never a file reworked by others.
If the publisher also has live data (GTFS-Realtime), add their addresses under `realtime` of the same entry.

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

The data are in a database that is not in git ([docs/STORAGE.md](docs/STORAGE.md)). Download the latest version:

```bash
mkdir -p database && curl -L https://github.com/italian-open-data/italian-open-data/releases/latest/download/italian-open-data.sqlite.gz | gunzip > database/italian-open-data.sqlite
```

To try a municipality, copy it to a small database: every command then takes a moment. `--istat` also takes the first
digits of a code, for several municipalities.

```bash
./out/iod extract --istat 071020 --out database/trial.sqlite
```

```bash
./out/iod survey --istat 071020 --database database/trial.sqlite
```

```bash
./out/iod discover --istat 071020 --database database/trial.sqlite
```

```bash
./out/iod apply --istat 071020 --database database/trial.sqlite
```

```bash
./out/iod run --only 071020 --database database/trial.sqlite
```

The site is then in `site/`, with that municipality alone. Nothing you do locally changes the published data: only the
update publishes them.

`iod --help` lists every command and option.
