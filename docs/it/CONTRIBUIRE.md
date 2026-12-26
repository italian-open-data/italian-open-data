# Come contribuire

> Traduzione di [CONTRIBUTING.md](../../CONTRIBUTING.md), che fa fede.

Il contributo più utile è **censire i dati**: scoprire se un comune pubblica ciò che il catalogo
si aspetta, e dove. Non serve saper programmare: basta modificare piccoli file YAML.

## Censire un dato

Ciò che le persone controllano va in un file per comune, `corrections/<codice ISTAT>.yaml`. Il programma non scrive mai
questi file, e ciò che dicono vince su ciò che trova lui.

1. Apri la pagina del comune sul [sito](https://italian-open-data.github.io/italian-open-data/municipalities/): dice
   che cosa è stato trovato, che cosa manca e che cosa nessuno ha ancora cercato.
2. Scegli un dato e cercalo sul sito del comune (parti da "Amministrazione Trasparente"), sul portale regionale e su
   dati.gov.it.
3. Scrivilo nel file del comune, creandolo se non c'è ([un esempio](../../corrections/071054.yaml)), e apri una pull
   request. La CI lo valida in automatico.

Un dato scritto qui sostituisce **tutta** la scheda che aveva il programma: elenca tutte le edizioni che contano, non
solo quella sbagliata. Se il programma trova un periodo più recente, la scheda resta la tua e finisce nell'elenco di
quelle da rivedere. Se togli il dato dal file, torna a occuparsene il programma.

### Trovato

```yaml
istat_code: "071020"
datasets:
  A02:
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
    curation:                   # chi l'ha controllato e quando: obbligatorio
      verified_by: "@tuo-utente-github"
      verified_on: 2026-12-20
      notes: null
```

### Non trovato

```yaml
  A05:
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
pubblico, scrivilo invece del comune.

### Il comune stesso

Solo i campi da correggere: `name`, `size_class`, `population`, `website`, `transparency_section`, `open_data_portal`,
`federated_catalogs`, `services`.

```yaml
istat_code: "071054"
municipality:
  website: https://www.comune.stornara.fg.it
  services:
    urban_public_transport: false
```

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
- Non modificare `survey/README.md`, `discoveries/README.md` e i numeri della pagina principale: li scrive l'aggiornamento.

## Insegnare al censimento una nuova piattaforma

Quando `iod survey` segnala un comune come *piattaforma sconosciuta*, apri la sua pagina di
trasparenza e cerca ciò che scrive solo quel fornitore: il nome di host del portale, un percorso CSS o
di script, un credito a piè di pagina. Aggiungi una voce a
[`catalog/platforms.yaml`](../../catalog/platforms.yaml) (il file spiega ogni campo), lancia
`iod survey --istat <codice>` per verificare che ora sia riconosciuto, e `iod validate`. Una voce di
solito copre molti comuni insieme. Non aggiungere mai un marcatore che serva ad aggirare un rifiuto del
robots.txt o una pagina anti-bot.

## Aggiungere un orario degli autobus

L'azienda, il comune o la regione pubblica i suoi orari in GTFS? Aggiungi l'indirizzo a
[`catalog/transit-feeds.yaml`](../../catalog/transit-feeds.yaml) (il file spiega ogni campo), lancia `iod validate` e
`iod transit <id>` per vedere quali comuni copre. Solo fonti ufficiali: mai un file rielaborato da altri.
Se chi pubblica ha anche i dati in tempo reale (GTFS-Realtime), aggiungi i loro indirizzi sotto `realtime` della stessa voce.

## Usare lo strumento in locale

Serve l'SDK di .NET 10 (per la compilazione AOT su Linux anche `clang` e `zlib1g-dev`). I dati sono in un database che
non sta in git ([ARCHIVIAZIONE.md](ARCHIVIAZIONE.md)): si scarica l'ultima versione e, per provare un comune, lo si
copia in un database piccolo con `iod extract`. Ciò che si fa in locale non cambia i dati pubblicati. I comandi
sono nella [versione inglese](../../CONTRIBUTING.md#run-the-tool-locally); `iod --help` li elenca tutti.
