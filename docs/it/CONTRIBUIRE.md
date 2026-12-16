# Come contribuire

> Traduzione di [CONTRIBUTING.md](../../CONTRIBUTING.md), che fa fede.

Il contributo più utile è **censire i dati**: scoprire se un comune pubblica ciò che il catalogo
si aspetta, e dove. Non serve saper programmare: basta modificare piccoli file YAML.

## Censire un dato

1. Apri la cartella del comune, per esempio `territories/16-puglia/071-foggia/071020-cerignola/datasets/`.
2. Scegli un file con `status: to_verify`. Il commento in cima dice cosa cercare (con il titolo
   italiano tra parentesi).
3. Cerca sul sito del comune (parti da "Amministrazione Trasparente"), sul portale regionale e su
   dati.gov.it.
4. Compila la scheda e apri una pull request. La CI la valida in automatico.

### Trovato

```yaml
expected: A02
status: published
holder: Comune di Cerignola
landing_page: https://www.comune.cerignola.fg.it/...   # la pagina che presenta il dato
license: CC-BY-4.0          # codice SPDX; null se non è indicata alcuna licenza
documented: true            # la pagina dice cos'è il dato e quando è stato aggiornato
editions:
  - period: "2024"          # tra virgolette
    distributions:
      - url: https://.../rendiconto-2024.pdf
        declared_format: PDF
      - url: https://.../rendiconto-2024.xlsx
        declared_format: XLSX
  - period: "2025"
    status: missing         # atteso ma non trovato
curation:
  verified_by: "@tuo-utente-github"
  verified_on: 2026-12-20
  notes: null
```

### Non trovato

```yaml
expected: A05
status: missing
other_sources:              # facoltativo: lo pubblica qualcun altro
  - publisher: MEF - BDAP
    url: https://...
    declared_format: CSV
curation:
  verified_by: "@tuo-utente-github"
  verified_on: 2026-12-20
  notes: "Cercato in Amministrazione Trasparente > Sovvenzioni: sezione vuota."
```

### Non si applica

Imposta `status: not_applicable` e spiega il motivo in `curation.notes`. Per il trasporto
pubblico, imposta invece `urban_public_transport: false` in `municipality.yaml`.

## Riferimento dei campi

| Campo | Valori |
|---|---|
| `status` | `published` (pubblicato), `missing` (mancante), `not_applicable` (non applicabile), `to_verify` (da verificare) |
| `period` | `"2024"`, `"2024-S1"` (semestre), `"2024-Q3"` (trimestre), `"2024-11"` (mese), `current` (in vigore). Deve corrispondere alla frequenza del dato |
| `declared_format` | CSV, JSON, GEOJSON, XML, RDF, ICS, GTFS, GTFS-RT, SHP, KML, API, XLSX, XLS, ODS, PDF, HTML, DOCX, DOC, ODT, ZIP |
| `license` | codice SPDX: CC-BY-4.0, CC-BY-SA-4.0, CC0-1.0, IODL-2.0, ODbL-1.0… |

Gli editor con l'estensione YAML (per esempio VS Code + Red Hat YAML) validano e completano i file
usando gli schemi nella cartella `schema/`.

## Regole

- **Mai** collegare o copiare file con dati personali oltre a quanto il comune pubblica per legge;
  mai toccare l'albo pretorio.
- Collega la fonte ufficiale, non una copia su un altro sito.
- Non modificare i file generati (`README.md` dei territori, `observations/`, `state/`, `scores/`).

## Aggiungere un comune

1. Crea `territories/<regione>/<provincia>/<istat>-<nome>/municipality.yaml` (copia uno esistente).
2. Lancia `iod scaffold <codice-istat>` per creare le sue 30 schede.

## Insegnare al censimento una nuova piattaforma

Quando `iod survey` segnala un comune come *piattaforma sconosciuta*, apri la sua pagina di
trasparenza e cerca ciò che scrive solo quel fornitore: il nome di host del portale, un percorso CSS o
di script, un credito a piè di pagina. Aggiungi una voce a
[`catalog/platforms.yaml`](../../catalog/platforms.yaml) (il file spiega ogni campo), lancia
`iod survey --istat <codice>` per verificare che ora sia riconosciuto, e `iod validate`. Una voce di
solito copre molti comuni insieme. Non aggiungere mai un marcatore che serva ad aggirare un rifiuto del
robots.txt o una pagina anti-bot.

## Usare lo strumento in locale

Serve l'SDK di .NET 10 (per la compilazione AOT su Linux anche `clang` e `zlib1g-dev`). I comandi
sono nella [versione inglese](../../CONTRIBUTING.md#run-the-tool-locally); `iod --help` li elenca tutti.
