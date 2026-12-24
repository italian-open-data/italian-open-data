# Metodologia del punteggio (v0.2)

> Traduzione di [docs/METHODOLOGY.md](../METHODOLOGY.md), che fa fede.
> Il codice che la applica è [`Scorer.cs`](../../src/ItalianOpenData.Cli/Scoring/Scorer.cs).
> Ogni modifica al metodo ne cambia la versione, e ogni punteggio pubblicato indica la versione usata.

> **Messo da parte dal 2026-12-24.** Non ci sono ancora abbastanza dati per un punteggio che abbia senso: il sito non
> mostra punteggi né classifiche finché non ci sarà un metodo nuovo (traguardo 6 della [roadmap](ROADMAP.md)). Il
> programma calcola ancora i punteggi descritti qui, che restano nel database.

## Principi

1. **Misurare ciò che vive il cittadino**: il dato si trova, si apre, si riusa, è aggiornato?
2. **Misurare solo ciò che si può verificare in automatico e che chiunque può ripetere.** Il
   giudizio umano si limita al censimento (il dato esiste? dove?).
3. **Un dato aperto è un dato che un programma può leggere.** L'obiettivo sono dati che chiunque
   possa riusare in modo automatico, facile e veloce. Ciò che un client automatico non riesce a
   leggere (lo vieta il robots.txt, c'è una pagina anti-bot, il server rifiuta la connessione) conta
   come non pubblicato: 0 punti.
4. **Una componente che non si applica viene esclusa** e il totale viene riproporzionato (es. la
   tempestività di un dato che non ha periodi).
5. **Ogni punteggio basso è accompagnato da azioni concrete** per migliorarlo.

### Cosa cambia nella v0.2 (dicembre 2026)

- Un dato di cui nessun link è leggibile da un programma vale **0**, compresi licenza e
  documentazione (nella v0.1 conservava fino a 10 punti).
- Un comune il cui sito, o la cui "Amministrazione trasparente", è chiuso ai client automatici non
  resta più fuori: ogni dato che lì nessuno ha potuto censire è `unreadable` e vale 0.
- I link vietati dal robots.txt contano come non funzionanti, come già i link rotti.

## Stato di un dato

| Stato | Significato | Conta negli indici? |
|---|---|---|
| `published` | almeno un'edizione ha un link | sì |
| `missing` | cercato e non trovato | sì, con 0 punti |
| `not_applicable` | non si applica (es. niente autobus urbani) | no |
| `to_verify` | non ancora cercato | no, ma abbassa l'avanzamento del censimento |
| `unreadable` | non censito perché il sito è chiuso ai client automatici (vedi sotto) | sì, con 0 punti |

Se il comune ha un servizio impostato a `false` (es. `urban_public_transport: false`), i dati
che ne dipendono sono `not_applicable` qualunque cosa dica la scheda.

### Siti chiusi ai client automatici

Il [censimento](../../survey/README.md) apre la home page e la sezione "Amministrazione trasparente"
di ogni comune come farebbe un programma educato: legge prima il robots.txt e non lo aggira mai.
Se la connessione cade mentre chiede il robots.txt, del sito non si legge nulla fino a un nuovo tentativo; una
pagina che rimanda a un altro sito si legge solo se lo permette anche il robots.txt di quel sito.
Quando trova chiuso il **sito** (lo vieta il robots.txt, una pagina anti-bot, un server che rifiuta o
interrompe la connessione), ogni dato delle categorie A e B che nessuno ha censito è `unreadable`;
quando è chiusa solo la **sezione trasparenza**, lo sono quelli della categoria A. Le schede censite
da una persona mantengono il proprio punteggio, link per link. Il censimento registra cosa ha visto e
quando; un comune che apre il proprio sito viene letto, e valutato, al suo censimento successivo: l'aggiornamento (`update.yml`) censisce ogni comune almeno ogni 30 giorni, e un sito chiuso prima: dopo 6 ore per una pagina anti-bot o un accesso negato, raddoppiando a ogni nuovo errore.

## Punteggio di un dato (0–100)

Contano solo i link **funzionanti all'ultimo controllo** (`ok` o `not_modified`). Un link vietato
dal robots.txt non viene aperto e conta come non funzionante. **Se nessun link del dato funziona,
vale 0**, qualunque cosa diano le altre componenti.

| Componente | Max | Regola |
|---|---|---|
| **Disponibilità** | 30 | 30 se l'ultima edizione elencata ha un link funzionante; 15 se funzionano solo edizioni precedenti; 0 se non funziona niente |
| **Formato** | 25 | il miglior formato *realmente trovato* tra i link funzionanti dell'ultima edizione disponibile: leggibile da macchina (CSV, JSON, XML, GeoJSON, GTFS, GTFS-RT, SHP, KML, ICS, ZIP di file di dati) 25 · foglio di calcolo (XLSX, ODS, XLS) 18 · documento (PDF con testo, pagina web, Word) 8 · PDF scansionato o immagine 2 |
| **Tempestività** | 25 | solo dati periodici. 25 se l'ultima edizione disponibile è quella che dovrebbe già esserci; 12 se è indietro di un periodo; 0 se di più |
| **Completezza storica** | 10 | solo dati periodici. Quota degli ultimi 3 periodi attesi disponibili |
| **Licenza e documentazione** | 10 | licenza aperta esplicita 5 (nessuna licenza: 2, perché per legge il dato è aperto per default; licenza non aperta: 0) + pagina che descrive contenuto e data di aggiornamento 5 |

**Totale** = punti ottenuti ÷ massimo delle componenti applicabili × 100. Un dato `missing` o
`unreadable`, o di cui nessun link funziona, vale 0.

### Quale edizione dovrebbe già esserci?

Ogni voce periodica del catalogo ha `due_after_months`: quanti mesi dopo l'**inizio** del periodo
l'edizione deve essere pubblicata, margine compreso. Esempio: il rendiconto (A02) è atteso 17 mesi
dopo il 1° gennaio del suo anno, cioè da giugno dell'anno successivo. Al 16 dicembre 2026
l'edizione attesa è quindi il 2025; al 31 maggio 2026 era ancora il 2024.

## Indici di un comune

- **Indice di Pubblicazione (0–100)**: media pesata dei punteggi dei dati censiti delle categorie
  A e B di cui il comune è titolare. Pesi: priorità alta 3, media 2, bassa 1.
- **Indice di Copertura (%)**: quota dei dati censiti (A, B e C) disponibili da qualche parte, cioè
  con un link funzionante del comune o di un altro ente (`other_sources`).
- **Punteggi per categoria**: la stessa media pesata, per categoria (la C misura gli altri enti).
- **Avanzamento del censimento (%)**: quota delle voci del catalogo non più `to_verify`.

## Regole di correttezza

- I comuni di dimensioni diverse **non vengono messi in classifica tra loro**: si confronta un
  comune con se stesso nel tempo, o con altri della stessa classe dimensionale. Un'eccezione, dal 2026-12-23: la
  pagina principale nomina i tre più alti e i tre più bassi di tutte le dimensioni insieme, ognuno con la sua accanto.
- Non si confrontano punteggi calcolati con versioni diverse del metodo.

## Classifiche

La [pagina delle classifiche](https://italian-open-data.github.io/italian-open-data/rankings.html)
applica le regole qui sopra:

- mette in classifica solo il **punteggio della categoria A**: i dati che ogni comune deve
  pubblicare in "Amministrazione Trasparente", così tutti sono misurati sulla stessa lista. Un dato aggiunto al catalogo
  dopo l'ultima lettura di un comune non dice niente di lui, né a favore né contro, fino alla successiva, entro 30 giorni;
- un comune entra quando il suo punteggio parla di ciò che pubblica, e non della nostra lettura o di una porta
  chiusa: **una risposta certa per ogni dato di categoria A** (`published` o `missing`), **ogni file controllato** e
  **almeno metà apribili**. Gli altri mantengono il loro punteggio, e
  l'[elenco dei comuni](https://italian-open-data.github.io/italian-open-data/municipalities/) dice perché sono fuori;
- una classifica **per classe dimensionale**, e una classe va in classifica solo da 3 comuni
  confrontabili; a pari punteggio, pari posizione;
- le **regioni** (pagina principale): la media dei loro comuni in classifica, solo se sono almeno 20, con accanto
  quanti sono;
- i **tre più bassi** si nominano solo quando una persona ha controllato che i dati mancanti manchino davvero: i loro
  codici sono in [`catalog/lowest-checked.txt`](../../catalog/lowest-checked.txt).
- Il metodo, il codice e le osservazioni grezze sono pubblici: chiunque può ricalcolare ogni numero.

## Limiti noti della v0.2

- Il controllo dei PDF trova i font, non valuta la qualità dell'OCR: una scansione con un livello
  di testo OCR invisibile conta come PDF con testo.
- Un foglio di calcolo che contiene solo l'immagine di una tabella conta come foglio di calcolo.
- La tempestività dei dati `current`, `continuous` e `on_event` non viene valutata.
- Il campo `documented` si compila a mano durante il censimento.
- Un server che interrompe solo le connessioni dai data center (l'aggiornamento gira nel
  cloud) è chiuso ai client automatici per questo metodo, anche se da una connessione di casa si apre.
