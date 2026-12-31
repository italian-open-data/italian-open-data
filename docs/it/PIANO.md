# Piano d'azione: sperimentazione su Cerignola, Foggia e Stornara

> Nome del progetto: **Italian Open Data** (nome di lavoro, si può cambiare in futuro).
> Versione del piano 0.2, dicembre 2026. È la traduzione di [docs/PLAN.md](../PLAN.md), che fa fede.
> Nomi di cartelle, campi e comandi restano in inglese, come nel repository.

## 1. Obiettivo

Costruire un **archivio indicizzato, aperto e consultabile da chiunque**. Per ogni comune dice:

- **quali dati pubblici esistono** e dove si trovano (link alla fonte ufficiale);
- **in che stato sono**: aggiornati, incompleti, in formato inutilizzabile, irraggiungibili;
- **quali mancano** rispetto a un catalogo di dati attesi;
- **un punteggio trasparente** che riassume tutto questo e ne mostra l'andamento nel tempo.

Principio guida: **indicizzare, non copiare.** I dati restano dove li pubblica l'ente. Noi
conserviamo la descrizione di ogni dato, l'esito di ogni controllo e l'impronta (hash) del contenuto.

### Cosa *non* fa la sperimentazione

- Non copia i dati pubblicati (eccezioni decise caso per caso, vedi §5.3).
- Non usa un database: tutto vive in file nel repository GitHub.
- Non tratta dati personali e non tocca l'albo pretorio.
- Non ripete i controlli formali su "Amministrazione Trasparente" che ANAC fa già con TrasparenzAI.
  Si concentra sulla **qualità sostanziale** e sui **dati mancanti**.

## 2. Perimetro

Tre comuni della provincia di Foggia, scelti perché hanno **dimensioni molto diverse**:

| Comune | Codice ISTAT | Classe |
|---|---|---|
| Foggia | 071024 | grande (> 100.000 abitanti) |
| Cerignola | 071020 | medio (10.000–100.000) |
| Stornara | 071054 | piccolo (< 10.000) |

Durata: **8 settimane di controlli automatici** dopo il primo censimento, poi valutazione (§12, fase 5).

## 3. Cosa salviamo

| # | Entità | Chi la scrive | Dove |
|---|---|---|---|
| 1 | **Catalogo dei dati attesi**: l'elenco di riferimento per tutti i comuni | persone (PR) | git, YAML |
| 2 | **Correzioni**: ciò che una persona ha controllato su un comune o su un suo dato | persone (PR) | git, YAML |
| 3 | **Comuni e schede dei dati**: una scheda per ogni voce del catalogo trovata, per ogni comune | `iod survey`, `iod apply` | database |
| 4 | **Link**: l'ultimo controllo di ogni link, e ogni cambio di esito o di contenuto | `iod check` | database |
| 5 | **Punteggi e la loro storia** | ogni comando | database |
| 6 | **Sito** | `iod site` | GitHub Pages, ricostruito a ogni aggiornamento |

Le entità 1–2 le **scrivono le persone**, le 3–6 le **genera la macchina**. Le persone non modificano mai ciò che è
generato, e lo strumento non modifica mai ciò che hanno scritto le persone: una correzione vince su ciò che trova il
programma.

## 4. Il catalogo dei dati attesi (v0.1)

Trenta voci in tre categorie, in [`catalog/expected.yaml`](../../catalog/expected.yaml), ognuna con
il titolo anche in italiano (`title_it`):

- **A — Trasparenza obbligatoria** (d.lgs. 33/2013): bilancio di previsione, rendiconto, pagamenti,
  tempestività dei pagamenti, sovvenzioni, personale, patrimonio, opere pubbliche, pianificazione
  del territorio, informazioni ambientali, PIAO; dal 2026-12-24 anche indicatori di bilancio, costi dei servizi, debiti verso
  i fornitori, premi al personale, canoni di locazione, società partecipate e relazione anticorruzione.
- **B — Dati di servizio** (non obbligatori, ad alto valore per i cittadini): orari e fermate del
  trasporto pubblico (GTFS) e posizioni in tempo reale (GTFS-RT), raccolta rifiuti, strutture
  comunali, parcheggi e ZTL, defibrillatori, eventi, Wi-Fi pubblico, mercati.
- **C — Dati sul territorio pubblicati da altri enti** (ISTAT, MEF-BDAP, SIOPE, ISPRA, ANAC,
  OpenCoesione, Ministero dell'Interno). Non pesano sull'Indice di Pubblicazione del comune, ma
  dicono al cittadino che il dato **esiste altrove**.

Ogni voce ha un codice stabile, una frequenza, un ritardo di pubblicazione (`due_after_months`),
una priorità, dei formati preferiti e una regola di applicabilità (per esempio, i dati sul trasporto
valgono solo dove esiste un servizio di autobus urbani).

## 5. Come lo salviamo

### 5.1 Struttura del repository

```
italian-open-data/
├── README.md · README.it.md · CONTRIBUTING.md · LICENSE · LICENSE-DATA
├── docs/              PLAN.md · METHODOLOGY.md · it/ (traduzioni italiane)
├── schema/            JSON Schema: validazione e autocompletamento negli editor
├── catalog/
│   └── expected.yaml
├── corrections/071020.yaml …                       ciò che le persone hanno controllato: vince sul programma
├── survey/provinces-to-add.txt                    la coda delle province da aggiungere
├── src/ItalianOpenData.Cli/                       lo strumento `iod` (C#, Native AOT)
├── tests/ItalianOpenData.Tests/
└── .github/workflows/ci.yml · update.yml · site.yml
```

Ciò che raccoglie il programma non sta in git: è in un solo database SQLite, pubblicato su GitHub Releases a ogni
aggiornamento. Le sue tabelle, e il perché, sono in [ARCHIVIAZIONE.md](ARCHIVIAZIONE.md). Un dato senza
scheda è ancora da cercare.

### 5.2 Due tipi di tempo

Ogni informazione ha due date diverse, che teniamo separate:

1. **Periodo di riferimento**: il tempo a cui si riferisce il dato (bilancio 2024, pagamenti del
   terzo trimestre 2026). Sta **dentro** la scheda, come elenco di `editions` (`"2024"`,
   `"2024-S1"`, `"2024-Q3"`, `"2024-11"`, `current`).
2. **Data di rilevazione**: quando abbiamo controllato e cosa abbiamo trovato. Sta nel
   database: l'ultimo controllo di ogni link, e una riga in `change` ogni volta che qualcosa è risultato diverso.

### 5.3 Copiare un dato (eccezione)

Solo se valgono **tutte** queste condizioni, e dopo una decisione registrata in una issue: la fonte
è instabile (sovrascritta senza storico) **oppure** in un formato che convertiamo; non contiene dati
personali; il file pulito pesa meno di 50 MB. Nella sperimentazione puntiamo a **zero o una** copia.

## 6. Come troviamo i dati

1. **Censimento manuale (fase 1).** Per tre comuni è fattibile e necessario: circa 90 schede.
   Diventa la *verità di riferimento* con cui misurare l'automazione.
2. **Censimento delle piattaforme (`iod survey`).** I comuni non costruiscono ognuno il proprio sito:
   pochi fornitori ne servono la maggior parte (in provincia di Foggia Halley e Parsec 3.26 coprono
   50 comuni su 61). Il censimento prende l'elenco dei comuni da IndicePA, visita ogni sito e
   riconosce la piattaforma della sua *Amministrazione trasparente* da `catalog/platforms.yaml`: nomi
   di host, marcatori HTML, l'intestazione `Server`, il robots.txt e, per i siti che ci rifiutano, la
   risposta DNS pubblica. Un **adattatore per piattaforma** legge poi tutti i comuni che la usano; solo
   una piattaforma *sconosciuta* richiede una persona o l'AI, una volta sola, per aggiungerne la firma e
   scriverne l'adattatore. I siti il cui robots.txt vieta l'accesso automatico sono segnalati come
   tali: non proviamo mai ad aggirarlo.
   **`iod discover`** legge poi le sezioni. Trovare una sezione funziona allo stesso modo per ogni
   piattaforma: i nomi fissati dall'Allegato 1 sono collegati al nostro catalogo in
   `catalog/transparency-sections.yaml`, con regole che distinguono le pubblicazioni (bilancio di
   previsione o rendiconto) e ne leggono il periodo dal titolo, o dai nomi dei file quando il titolo
   non lo dice ("Dati sui pagamenti" → "pagamenti I trimestre 2026.pdf"). Un adattatore deve solo
   elencare le pubblicazioni di una sezione e i loro file. Gli adattatori sono sei: **Parsec 3.26**
   (16 comuni in provincia di Foggia, 13 raggiungibili), **APKAPPA Hypersic** (4: Foggia,
   Manfredonia, Troia, Vico del Gargano; legge anche le sottosezioni che i comuni aggiungono sotto una
   sezione), **Maggioli JCityGov** (Monte Sant'Angelo, Stornara; legge la griglia dietro ogni sezione e
   mai l'albo pretorio, e per i contributi legge solo l'anno e la data di ogni atto), **Traspare**
   (Deliceto) e **Siscom** (Accadia, Candela). Il robots.txt di Siscom vieta la cartella che contiene
   i file: l'adattatore li elenca dalle pagine delle sezioni e il metodo li valuta 0, perché nessun
   programma può leggerli. Il sesto legge le sezioni trasparenza costruite come albero di **pagine
   WordPress** con il tema AGID dei comuni (Turi, Cellamare): invece di aprire ogni pagina chiede
   all'API REST pubblica di WordPress (`/wp-json/wp/v2/pages` e `/media`, l'API che ogni pagina
   WordPress annuncia) le pagine sotto una sezione, una richiesta per livello, e i file delle edizioni
   che tiene. Il settimo legge **Asmenet** (i portali AV2 del consorzio ASMEL,
   `trasparenza<nome>.asmenet.it`: 62 comuni di Calabria e Sicilia): ogni sezione è un albero di pagine le cui
   tabelle elencano data, oggetto, note e file, con tutte le righe nella pagina; segue fino a 12 sottosezioni,
   prima quelle senza anno, poi gli anni più recenti. `iod apply` scrive
   solo le proposte degli adattatori segnati `available` in `catalog/platforms.yaml`. Il censimento
   preferisce l'indirizzo della trasparenza già presente in una scheda e non scambia mai l'albo
   pretorio per la sezione trasparenza. Insieme hanno trovato un'edizione per 183 ricerche su 240 (20 comuni)
   senza alcun aiuto umano; su
   Foggia, censita a mano nella sperimentazione, trovano 11 dei 12 dataset trovati dal censimento.
   Il risultato è un elenco di proposte; **`iod apply`** le scrive come schede
   firmate `verified_by: iod-discover`, così chiunque distingue una proposta della macchina da una
   scheda controllata da una persona. Una persona le rivede e ci mette il proprio nome; `iod apply`
   non sovrascrive mai una scheda verificata da una persona. Per i
   dataset le cui pubblicazioni nominano persone (contributi, A05) si conservano solo numeri, periodi
   e formati.
3. **API dei cataloghi (fase 4).** dati.gov.it e dati.puglia.it usano CKAN: `package_search`
   restituisce i dataset di un'organizzazione in JSON.
4. **Esplorazione dei siti comunali (fase 4).** Navigazione di "Amministrazione Trasparente" alla
   ricerca di link a file. Le scoperte automatiche **non diventano mai schede verificate da sole**: lo strumento
   apre una pull request e una persona conferma.

## 7. Cosa verifica `iod check`

| Controllo | Come | Esiti possibili |
|---|---|---|
| Raggiungibilità | richiesta HTTP GET, fino a 5 redirect | `ok`, `broken_link` (4xx), `server_error` (5xx), `timeout`, `network_error` |
| Modifica | richiesta condizionale (`If-None-Match` / `If-Modified-Since`) | `not_modified` (304) o contenuto nuovo |
| Impronta | SHA-256 del contenuto, **mai salvato su disco** | se l'hash cambia, il contenuto è cambiato |
| Formato reale | "magic bytes" e struttura, non l'estensione | CSV, JSON, GEOJSON, XML, XLSX, ODS, PDF-TEXT, PDF-IMAGE, GTFS… |
| Falso "200" | una pagina web ricevuta al posto del file atteso | `corrupted` (`html_instead_of_file`) |
| Integrità | file vuoto, ZIP illeggibile, JSON non valido | `corrupted` |
| PDF scansionato | un PDF senza font (cercati anche negli stream compressi) non contiene testo | `PDF-IMAGE` |
| robots.txt | il sito chiede ai programmi automatici di non scaricare un percorso | `blocked_by_robots` (rispettato) |

Limiti: 100 MB per file, 30 secondi di timeout, 2 nuovi tentativi per timeout ed errori del server.

## 8. Punteggio (metodo v0.2)

Dettagli in [METODOLOGIA.md](METODOLOGIA.md). L'obiettivo sono dati che chiunque possa riusare in
modo automatico, facile e veloce, quindi **ciò che un programma non riesce a leggere conta come non
pubblicato**. Ogni dato censito riceve da 0 a 100 punti: **disponibilità 30, formato 25,
tempestività 25, completezza storica 10, licenza e documentazione 10**. Un dato mancante vale 0, e
così uno di cui nessun link è leggibile da un programma (robots.txt, pagine anti-bot, server che
rifiutano la connessione). Anche un comune il cui sito è chiuso ai client automatici viene
valutato: ciò che lì nessuno ha potuto censire è `unreadable`, 0 punti. Le componenti che non si
applicano (per esempio la tempestività di un orario senza periodo) vengono escluse e il totale viene
riproporzionato.

Per ogni comune, due indici separati:

- **Indice di Pubblicazione**: media pesata (alta ×3, media ×2, bassa ×1) delle categorie A e B.
  *Cosa fa il Comune.*
- **Indice di Copertura**: quota dei dati censiti disponibili *da qualche parte*. *Cosa trova il cittadino.*

In più l'avanzamento del censimento e, per ogni dato, le **azioni concrete** che alzerebbero il punteggio.

## 9. Sito pubblico con le statistiche

A ogni giro viene generata una pagina statica (GitHub Pages) con **statistiche aggregate** di
interesse generale, senza dover leggere le schede una per una:

- quanti comuni riusciamo a leggere, in sei gruppi che insieme li contano tutti: letti per intero, letti in parte,
  quasi nulla, ci bloccano, non rispondono, non ancora letti;
- in quanti comuni si apre ogni dato, tema per tema;
- quanto sono riutilizzabili i dati: i link funzionanti per formato realmente trovato;
- lo stato dei link: esito dell'ultimo controllo;
- i dati che mancano più spesso;
- i dati scaricabili: `aggregates.json` e `survey.json`; punteggi, storia, link e scoperte sono collegati nel
  repository, dove sono divisi per provincia o per giorno (nessun file dell'indice può superare i 100 MB di
  GitHub, né il sito l'1 GB di GitHub Pages) (CC BY 4.0).

Accanto, pagine che rendono leggibile tutto ciò che abbiamo senza aprire JSON o YAML:

- **l'elenco dei comuni**: per ognuno, le stesse caselle per tutti, una per tema (il campo `theme` di ogni dato nel catalogo), con quanti dei suoi dati si aprono; un clic li mostra, ognuno con il link all'ultimo file; com'è finita la lettura, perché non si è letto
  tutto e chi deve agire; ricerca e filtri per regione, esito, dato, motivo e dimensione;
- **una pagina riassuntiva per regione**: i sei gruppi, provincia per provincia, i dati che si aprono e quelli che
  mancano, e perché non si legge il resto;
- **una pagina per comune**: i suoi orari ufficiali degli autobus, gli abitanti, le farmacie, le scuole, i dipendenti, i dati sui rifiuti e i voti dagli elenchi nazionali, e ogni dataset con le sue edizioni, i file e l'esito dell'ultimo controllo
  di ogni link; le schede proposte dagli adattatori e non ancora riviste sono segnate *to review*;
- **le classifiche** (nascoste dal 2026-12-24, vedi traguardo 6 della [roadmap](ROADMAP.md)): il punteggio di categoria A dei comuni letti per intero, una classifica per
  classe dimensionale, dove si perdono i punti, i formati e i buoni esempi (regole in
  [METODOLOGIA.md](METODOLOGIA.md#classifiche));
- **il censimento delle piattaforme**, con un filtro;
- **le scoperte**, una pagina per regione: l'ultimo periodo trovato per ogni dataset; i dettagli sono nella pagina del
  comune;
  i titoli delle pubblicazioni che nominano persone non sono mai mostrati, solo il loro numero;
- **i link non funzionanti**, una pagina per regione: ogni link fallito all'ultimo controllo, con la data da cui
  fallisce; i file vietati dal robots.txt sono solo contati, ed elencati nella pagina del comune.

Le pagine sono solo in italiano dal 24 dicembre 2026: due lingue raddoppiavano lo spazio, e GitHub Pages si ferma a 1 GB.
I testi in inglese restano nel programma (`iod site --language en`) per un sito a parte (traguardo 5b della
[roadmap](ROADMAP.md)). I comuni chiusi agli accessi automatici sono segnalati in ogni pagina,
con il motivo (robots.txt, pagina anti-bot, connessioni rifiutate).

**Un file per comune.** `data/municipalities/<codice ISTAT>.json.gz` contiene tutto quello che sappiamo dei dati di un
comune: JSON compresso con gzip, circa 2 KB l'uno. La pagina del comune lo legge per mostrare i dettagli, e chiunque può
usarlo. Per ogni dato: `id`, `status`, periodo `latest` ed `expected`, `best_format`; `search`, quello che il programma ha
trovato nella sezione del sito; `editions`, ognuna con i suoi `files` (`url`, `outcome` e data dell'ultimo controllo,
`format`, `bytes`, oppure `http_status` e `failing_since` se non si apre); `other_sources`; chi ha verificato la scheda.
Contiene indirizzi, mai documenti; delle pubblicazioni che nominano persone, solo il numero. Dal 26 dicembre 2026 dice
anche perché un dato non c'è (`state`, `reason`, `reading`): ogni campo e ogni parola sono in [FILE-DEL-COMUNE.md](FILE-DEL-COMUNE.md).

Nessuno script o font esterno, tema chiaro e scuro, funziona sui telefoni.

Lo stesso giro riscrive un breve blocco **"Gli ultimi numeri"** in `README.md` e `README.it.md` (tra
i marcatori `iod:stats`), così i numeri principali si vedono sulla pagina principale del repository,
con il link al sito. Dentro GitHub Actions il link si ricava dal nome del repository
(`owner/repo` → `https://owner.github.io/repo/`); `IOD_SITE_URL` lo sostituisce (ad esempio per un
dominio proprio).

## 10. Lo strumento `iod`

C# su **.NET 10 (LTS)**, pubblicato con **Native AOT** come binario unico `linux-x64` (~10 MB).

| Comando | Cosa fa |
|---|---|
| `iod validate` | controlla i cataloghi e le correzioni; errori con file, riga e colonna |
| `iod check` | controlla ogni link |
| `iod score` | calcola i punteggi e il loro storico |
| `iod site` | genera il sito delle statistiche in `site/` |
| `iod run` | controllo, punteggi e sito, in ordine |
| `iod survey` | riconosce le piattaforme dei comuni (`--province 071`, `--istat 071020`), e aggiunge all'indice i comuni che mancano |
| `iod discover` | legge le sezioni di trasparenza dei comuni con un adattatore e tiene ciò che trova come proposte |
| `iod apply` | trasforma le proposte in schede (`verified_by: iod-discover`); non tocca mai ciò che le persone hanno scritto in `corrections/` |
| `iod transit` | apre gli orari ufficiali degli autobus di `catalog/transit-feeds.yaml` e conta fermate e linee in ogni comune; chiede agli indirizzi in tempo reale se rispondono; non conserva nessun orario e nessuna posizione |
| `iod national` | apre gli elenchi nazionali di `catalog/national-sources.yaml` e conta che cosa ha ogni comune, oggi abitanti, farmacie, scuole, dipendenti, progetti digitali, distributori, colonnine, grandi appalti, mercati, punti Wi-Fi, defibrillatori, parcheggi, ZTL con le telecamere, contribuenti, zone sismiche, ospedali, banda larga, dati sui rifiuti e voti; non conserva nessun elenco. Con `--pages yes`, mentre gli altri passi di un aggiornamento lavorano, si legge anche ciò che un ministero ha con una pagina per ogni comune: le relazioni sulle multe |
| `iod services` | trova le pagine di luoghi ed eventi sui siti dei comuni e conta che cosa elencano; trova il calendario dei rifiuti |
| `iod portals` | apre una pagina di ogni portale nazionale di `catalog/portals.yaml` e i file di un comune, e controlla che quello a cui il sito porta ci sia ancora; `iod national cruscotto-italia` legge quanto ha per ogni comune, cosa che un aggiornamento fa da solo mentre lavora |
| `iod extract` · `iod compare` | copia pochi comuni in un database piccolo, per provare qualcosa; confronta due database |

Solo librerie compatibili con AOT: il modello a nodi di YamlDotNet (niente reflection),
`System.Text.Json` con generazione del codice, l'`HttpClient` di .NET. Gli avvisi AOT e di
trimming bloccano la compilazione.

Nota onesta: il tempo di un giro è dominato dalle **attese di rete** (2 secondi tra due richieste
allo stesso sito), quindi AOT non rende i giri sensibilmente più veloci. I vantaggi veri sono il
**binario unico, l'avvio istantaneo e la poca memoria**. Il costo (una compilazione più lenta) si
paga solo quando cambia il codice: il workflow tiene il binario in cache.

## 11. Quando gira e come si comporta

| Workflow | Quando | Cosa fa |
|---|---|---|
| `update.yml` | ogni ora al minuto 17 (GitHub ne fa partire solo alcuni) + avvio manuale (con "province": aggiunge province, censite per intero) | solo ciò che è dovuto (prima il mai letto; poi ciò che è vecchio; gli errori dopo un'attesa che dipende dal motivo): `iod survey --max-age 30 --budget 45 --pages yes`, `iod discover --max-age 30 --budget 60 --slow 60` (le piattaforme lente in sottofondo, durante i passi dopo), `iod apply`, `iod transit --max-age 7 --budget 10`, `iod national --max-age 7 --budget 10`, `iod services --max-age 30 --budget 10`, `iod check --max-age 7 --max-age-stable 30 --budget 40 --slow 15` due volte, `iod run --max-age 7 --max-age-stable 30 --budget 40 --slow 15` in un solo comando che legge il database una volta e lo salva una volta (`.github/scripts/update-index.sh`) → pubblica il database ogni 20 minuti e alla fine, poi il sito, solo se qualcosa è cambiato; un giro che si ferma al suo tempo avvia da sé il successivo (fino a 24 di fila); tiene aggiornata una sola issue, *Records to review*, con le schede fermate o con un'edizione più recente; una sola issue, *Update failed*, con un commento per ogni giro fallito |
| `ci.yml` | a ogni push e pull request | test, compilazione AOT, `iod validate`, e una prova sul database pubblicato |
| `site.yml` | a ogni push su `main` che cambia codice, catalogo o correzioni + avvio manuale | `iod site` → pubblica il sito, dall'ultimo database (nessuna richiesta ai siti dei comuni) |
| `portals.yml` | una volta a settimana + quando cambia `catalog/portals.yaml` | `iod portals`: una pagina e i file di un comune di ogni portale nazionale |

Cortesia verso i server della PA: `User-Agent` che nomina il progetto e il link al repository;
rispetto di `robots.txt`; al massimo **una richiesta ogni 2 secondi per sito**, al massimo **3 insieme
allo stesso fornitore** (stesso dominio, o stesso server: centinaia di siti comunali possono essere una macchina sola);
un fornitore che risponde "troppe richieste" (429) viene lasciato in pace per 30 secondi, poi 2 minuti, o quanto
chiede, e se insiste i suoi siti aspettano il prossimo giro programmato (non ne fanno partire un altro subito); a un server che lascia 10 richieste di
fila senza risposta non si chiede più niente fino al giro dopo; richieste condizionali; file tenuti in memoria solo per
calcolare l'hash.

**Rotazione.** Nessun giro legge tutto l'indice. Ogni passo prende ciò che è stato aggiornato da più tempo (ciò
che non è mai stato letto viene prima), lascia fuori ciò che è stato aggiornato entro il suo `--max-age` (allungato
o accorciato fino al 15%, sempre uguale per ogni elemento, così che quelli letti nello stesso giorno si distanzino), e
non comincia niente di nuovo quando il suo `--budget` è finito; ciò che resta viene per primo nel giro dopo. Ogni
comune viene censito e riletto circa ogni 30 giorni, ogni link controllato circa ogni 7, finché i budget bastano: se non
bastano si allunga il ciclo, mai il giro. **Ciò che resta uguale aspetta di più**, fino a 30 giorni
(`--max-age-stable`): un file che si apre e non è mai cambiato aspetta 30 giorni; una pagina web, o un file che è
cambiato, tanto quanto è rimasto uguale. Ciò che non si apre resta a 7 giorni, per accorgersi presto se viene riparato.
Conta il tipo di link, non l'anno: su 2.815 file riletti dopo almeno cinque giorni ne era cambiato 1, su 55 pagine web
48. Il prezzo: di un file che sparisce ci si accorge fino a un mese dopo. Un comune
letto prima che un dato fosse aggiunto al catalogo si rilegge subito, dopo ciò che è dovuto. Quando restano solo fornitori lenti
(più di 8 secondi in media a risposta) un passo va avanti 5 o 10 minuti e si chiude: vengono per primi nel giro dopo. Il
limite sono i fornitori condivisi, non il numero
dei comuni, quindi c'è una coda per ognuno: si leggono 16 comuni insieme (12 siti per i link), e quando il primo della
fila è di un fornitore che ha già i suoi 3, passa avanti il primo che può partire. Dividere il lavoro in giri paralleli
per regione non aiuterebbe: colpirebbero gli stessi fornitori nello stesso momento, senza sapere l'uno dell'altro.

Se un sito comunale blocca i server di GitHub, conta come chiuso agli accessi automatici (metodo v0.2): non lo
leggiamo da un'altra rete. `iod check --only <istat>` serve a provare un comune in locale, non ad aggirare un
blocco.

## 12. Fasi

| Fase | Contenuto | Stato |
|---|---|---|
| **0 — Fondamenta** | repository, catalogo v0.1, schemi, metodologia, licenze | ✅ fatto in locale |
| **2 — Verificatore** | `validate`, `check`, registro, stato, workflow programmato | ✅ fatto in locale, testato |
| **3 — Punteggio e report** | `score`, `report`, `site` | ✅ fatto in locale, testato |
| **1 — Censimento manuale** | ricerca dei 30 dati attesi in ciascuno dei 3 comuni | ⏳ prossimo passo |
| **4 — Scoperta automatica** | API CKAN, esplorazione dei siti, proposte via pull request | da fare |
| **5 — Valutazione** | dopo circa 8 settimane di osservazioni | da fare |

Le fasi 2 e 3 sono state costruite prima della fase 1, così il censimento viene controllato in
automatico fin dalla prima scheda.

### Domande a cui la fase 5 deve rispondere

1. Quanto del lavoro è automatizzabile e quanto resta manuale?
2. Quanto sono stabili gli URL della PA? (quanti link si rompono in 8 settimane)
3. Il punteggio distingue i comuni e reagisce ai miglioramenti?
4. Quanto crescono i file del repository? Servono un database o un sito più ricco?
5. Lo schema regge quando altri comuni vengono aggiunti da contributori esterni?

### Criteri di successo

- I 3 comuni censiti al 100% rispetto al catalogo v0.1.
- Almeno 8 settimane di giri giornalieri senza interventi manuali.
- Il report di ogni comune comprensibile da una persona non tecnica.
- Almeno una richiesta concreta inviata a un ente partendo dalla lista "cosa manca"
  (per esempio un'istanza di accesso civico generalizzato).

## 13. Aspetti legali, licenze e governance

- **Riuso dei dati della PA**: i dati pubblicati senza licenza si intendono aperti
  (art. 52, comma 2, del CAD). Citiamo sempre la fonte.
- **Privacy**: solo metadati, esiti dei controlli e hash. Nessun file salvato, nessun dato personale.
- **Licenze**: codice sotto MIT (provvisoria, l'alternativa è EUPL-1.2); schede, osservazioni e
  punteggi sotto CC BY 4.0.
- **Non ufficialità**: avviso ben visibile che il progetto è civico e indipendente; nessun logo o
  stemma istituzionale.
- **Un'organizzazione GitHub dedicata** fin da subito, perché il progetto possa avere più manutentori.
- **Contributi**: ogni scheda nuova o modificata passa da una pull request validata dalla CI.

## 14. Punti aperti

Decisioni e lavori messi da parte per più avanti sono raccolti in [PUNTI-APERTI.md](PUNTI-APERTI.md).
