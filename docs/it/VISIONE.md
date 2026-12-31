# Visione: cosa fare con l'indice

*Note di studio del 2026-12-20. Niente di questo è da sviluppare ora: è un elenco di idee da verificare.*
*[English](../VISION.md)*

Lo scopo: mettere le nostre competenze al servizio del cittadino, con mezzi nostri e gratuiti, e rendere
l'indice uno strato su cui chiunque possa costruire.

## Cosa abbiamo

Per ognuno dei circa 7.890 comuni italiani:

- sito, piattaforma usata, indirizzo dell'Amministrazione trasparente, se il sito si lascia leggere dai
  programmi (robots.txt, pagine anti-bot);
- 30 dati attesi (bilanci, rifiuti, contratti, defibrillatori, wi-fi, eventi…), ognuno con stato, ultima
  edizione trovata, formato reale del file, link funzionanti;
- un punteggio, il motivo per cui un dato non si aggiorna e chi deve agire, la storia nel tempo.

Ciò che è raro: guardiamo il **contenuto** (c'è l'edizione di quest'anno? è un CSV o una scansione?), non
solo se la pagina esiste, e i risultati sono dati aperti.

## Chi fa già cosa (per non duplicare)

| Chi | Cosa fa | Rispetto a noi |
|---|---|---|
| ANAC, [Piattaforma unica della trasparenza](https://www.italiaoggi.it/enti-locali-e-pa/dati-pubblici-la-nuova-piattaforma-anac-monitora-23663-amministrazioni-xtyl7zq6) con [TrasparenzAI](https://lentepubblica.it/pa-digitale/arriva-la-trasparenza-controllata-dallai-il-nuovo-progetto-anac-cnr/) (CNR) | Dal 19 settembre 2025 controlla in automatico 52 obblighi del d.lgs. 33/2013 su 23.663 PA. Codice aperto su [GitHub](https://github.com/trasparenzai). Non abbiamo trovato i risultati pubblicati come dati aperti. | Complementare: noi guardiamo edizioni, formati, apertura ai programmi, dati non obbligatori, e pubblichiamo tutto. Da studiare insieme, poi proporre un confronto. |
| Funzione Pubblica, [Bussola della Trasparenza](https://www.opengovpartnership.org/es/stories/the-compass-of-transparency-an-italian-instrument-for-open-government/) (2012) | Verificava la struttura dei siti rispetto alle linee guida. | Non sappiamo se sia ancora attiva: da verificare. |
| Banche dati nazionali (BDAP, SIOPE, ANAC contratti, OpenCoesione, ISTAT) | Raccolgono già alcuni dati di tutti i comuni. | Le colleghiamo, non le rifacciamo. Il DL 19/2026 consente di adempiere ad alcuni obblighi con un link a banche dati esterne, e ANAC ha [chiesto correttivi](https://www.lavoripubblici.it/news/trasparenza-pa-banche-dati-anac-correttivi-38509): l'indice dovrà seguire questi link. |
| Comunità civiche (Openpolis, onData, Spaghetti Open Data, Developers Italia) | Riuso, analisi, giornalismo dei dati. | Da contattare: utenti naturali e possibili alleati. |

## Principi dello strato

- **Gratuito** per il cittadino e per noi: niente server da mantenere. Pagine statiche (GitHub Pages),
  calcolo con GitHub Actions, file grandi nelle Release, copie d'archivio su Zenodo (con DOI) e Software
  Heritage.
- **Aperto**: dati CC BY 4.0, codice open source, identificativi stabili (codice ISTAT + codice del dato) e
  indirizzi che non cambiano.
- **Senza dati personali**, e solo un indice: link agli originali, mai copie.
- **Leggero**: deve funzionare su un telefono vecchio e con una connessione lenta.
- **Legale**: l'[art. 7 del d.lgs. 33/2013](https://leggeinchiaro.it/articolo-7-trasparenza-pa-dlgs-33-2013-dati-aperti-e-riutilizzo/)
  rende riutilizzabili i dati a pubblicazione obbligatoria, con il solo obbligo di citare la fonte e
  rispettarne l'integrità. L'[art. 7-bis](https://miolegale.it/testi-unici/trasparenza-amministrativa/art-7-bis/)
  pone limiti ai dati personali. Da verificare sul testo vigente (Normattiva).

## Lo strato, in quattro livelli

```
3  applicazioni di chiunque     mappe, confronti, inchieste, app, assistenti AI
2  accesso aperto               API statica, file completi, feed, catalogo DCAT
1  l'indice (noi)               dove sta ogni dato pubblico, in che stato, leggibile o no
0  le fonti                     siti dei comuni, IndicePA, ISTAT, banche dati nazionali
```

Il nostro lavoro sono i livelli 1 e 2. Il livello 3 lo fanno gli altri, se il 2 è facile da usare.

## Idee, per chi le usa

### Cittadini

1. **Il mio comune**: cerchi per nome o CAP. Una pagina in linguaggio semplice: cosa pubblica il comune, dove
   (link diretti), cosa manca, come va rispetto a comuni simili.
2. **Chiedi al comune**: per un dato che manca, una richiesta di accesso civico (art. 5 d.lgs. 33/2013) già
   scritta, indirizzata alla PEC istituzionale presa da IndicePA. La invia il cittadino; noi non
   conserviamo niente.
3. **Feed RSS/Atom** per comune e per provincia: nuova edizione pubblicata, link rotto. Sono file statici,
   senza iscrizioni né dati di chi li legge.
4. **Mappa d'Italia** colorata per punteggio, regione per regione.

### Giornalisti, ricercatori, sviluppatori

5. **API statica**: un file JSON per comune a un indirizzo stabile, documentato (OpenAPI). File completi
   (CSV e Parquet) nelle Release ogni settimana, con una copia mensile su Zenodo e un DOI per citarla.
6. **SQL nel browser**: interrogare tutto l'indice senza server (DuckDB-WASM su file Parquet).
7. **Catalogo DCAT-AP_IT** dei dati trovati, con i link agli originali, perché dati.gov.it lo raccolga:
   così i dati di un comune si trovano anche se il comune non ha un catalogo suo. Da verificare con AgID se
   accetta la raccolta da terzi.
8. **Assistenti AI**: un `llms.txt` e JSON puliti, così qualsiasi assistente risponde a "dove trovo il
   bilancio di Cerignola?" con il link giusto.

### Comuni e fornitori (la leva per migliorare)

9. **Pagella per comune**: una pagina stampabile con le azioni in ordine di guadagno; un badge da mettere
   sul sito.
10. **Guide pratiche**: un robots.txt che apre la trasparenza ai programmi e si difende dagli abusi; CSV al
    posto dei PDF; come pubblicare meglio con la piattaforma che il comune ha già.
11. **Rapporti per fornitore**: una correzione da Halley migliora centinaia di comuni insieme (Halley serve
    372 dei 1.060 comuni di Lazio, Abruzzo e Sardegna). È la leva più efficace.
12. **Supporto alle verifiche annuali** di OIV e RPCT, e confronto con i controlli di ANAC.

### Istituzioni

13. Offrire l'indice ad ANAC e CNR (TrasparenzAI), AgID, Regioni e ANCI come confronto indipendente.

## Come misurare l'effetto

- Il punteggio nel tempo: quanti comuni salgono, e di quanto.
- I comuni che aprono il robots.txt dopo un contatto; i dati che passano da PDF a CSV.
- L'uso: download e richieste, solo come conteggi aggregati (nessun tracciamento delle persone).

## Rischi e limiti

- **Dipendenza da GitHub**: copie su Codeberg e Software Heritage.
- **Crescita del repository**: ogni giro riscrive file generati. Valutare un ramo o un repository solo per
  i dati, o le Release.
- **Pagine troppo pesanti**: scoperte e link rotti sono divisi per regione dal 24 dicembre 2026.
- **Errori di lettura nostri**: serve un canale di correzione (una issue, un modulo) anche per il comune.
- **Neutralità**: metodo pubblico e con versione, uguale per tutti.
- **Sostenibilità**: più manutentori, documentazione chiara.

## Piano di studio (nessuno sviluppo)

1. Parlare con tre tipi di utenti (un cittadino, un consigliere comunale o un giornalista, un dipendente
   comunale o un RPCT): cosa userebbero davvero.
2. Leggere la documentazione e il codice di TrasparenzAI, confrontare i loro risultati con i nostri su un
   campione, poi contattarli.
3. Verificare i punti legali (art. 7 e 7-bis, DL 19/2026) sul testo vigente.
4. Verificare con AgID le regole per far raccogliere un catalogo DCAT-AP_IT da dati.gov.it.
5. Verificare i limiti gratuiti (dimensione e traffico di Pages, file delle Release, Zenodo).
6. Scegliere 2 o 3 idee per valore e fatica. Proposta di partenza: API e file completi con DOI (5);
   pagella e rapporti per fornitore (9, 11); il mio comune (1).

## Scenario: il comune virtuale

*Aggiunto il 2026-12-20.*

Il cittadino entra nel suo comune e vede subito, per bisogno, se c'è quello che gli serve: per ogni dato
"c'è / non c'è / chiuso ai programmi", il link all'originale, quando è stato aggiornato e in che formato.

| Bisogno | Dati (catalogo) | Chi li tiene davvero | Dove li prendiamo |
|---|---|---|---|
| Muoversi | B01 orari e fermate (GTFS), B02 posizioni in tempo reale, B05 parcheggi e ZTL | Quasi sempre l'azienda di trasporto o la Regione, raramente il comune | [Mobility Database](https://mobilitydatabase.org/feeds/gtfs/mdb-1294) (catalogo aperto di feed GTFS, aggiornato ogni giorno), portali regionali, il punto di accesso nazionale MMTIS del MIT |
| Connettersi | B08 hotspot Wi-Fi | Comune, Regione o progetti nazionali | Siti e portali open data: da censire |
| Servizi | B03 rifiuti, B04 uffici, B06 defibrillatori, B07 eventi, B09 mercati | Comune | Sito del comune |
| Lavoro | Concorsi (nuovo dato) | Nazionale: il portale [inPA](https://lentepubblica.it/pa-digitale/portale-inpa-obbligatorio-enti-locali/) è obbligatorio anche per i comuni dal 2023, oltre al sito del comune | inPA: non abbiamo trovato open data né API, da verificare con la Funzione Pubblica |
| Appalti | C05 contratti pubblici | Nazionale: banca dati ANAC (BDNCP) | [Open data ANAC](https://data.open-contracting.org/en/publication/117) (formato OCDS, JSON e CSV, ogni mese), filtrati per stazione appaltante (codice fiscale del comune, da IndicePA) |
| Contributi e avvisi ai cittadini | A05 (solo conteggi) | Comune, senza uno standard | Sito del comune; mai l'albo pretorio |

Quindi per bandi e concorsi: **in gran parte non sono più nei comuni**. Gare e contratti stanno in ANAC,
come dati aperti; i concorsi su inPA (il comune li ripete sul suo sito). Restano nei comuni gli avvisi
locali (contributi, bonus, sostegni), senza formato comune. Le graduatorie contengono dati personali: si
collega il bando, mai le liste.

**Trasporti**:

- Per gli orari l'indice collega i feed GTFS che hanno fermate nel territorio del comune (confini ISTAT,
  aperti). Leggiamo il feed solo per indicizzarlo e conserviamo indirizzo e numero di fermate, non il feed.
- Il tempo reale (GTFS-Realtime) esiste solo se l'azienda ha la localizzazione dei mezzi e la pubblica.
  - Il [Regolamento delegato (UE) 2024/490](https://eur-lex.europa.eu/eli/reg_del/2024/490/oj) rende
    obbligatori, per gradi, anche i dati dinamici sui punti di accesso nazionali. Una
    [presentazione della Commissione](https://tp-info.ch/sites/default/files/2024-11/Presentation_MOVE_B4_Soderqvist_MMTIS_12092024_0.pdf)
    indica il 1° dicembre 2028 per alcuni di essi: da verificare.
  - Dove l'azienda localizza i mezzi ma non pubblica, l'esperienza di Cerignola Bus Live può diventare un
    pubblicatore GTFS-Realtime libero da offrire alle aziende.
  - Dove i mezzi non sono localizzati, si mostra l'orario programmato dichiarandolo tale: mai una posizione
    stimata spacciata per reale.

**API**:

- un file per comune a un indirizzo stabile (per esempio `api/v1/comuni/071020.json`), con i dati divisi per
  bisogno, lo stato e i link;
- indici trasversali: per esempio tutti i feed GTFS di una provincia, o tutti i comuni senza orari pubblicati;
- tutto statico, documentato con OpenAPI.

**Da studiare**: l'API del Mobility Database e la sua copertura dell'Italia (tempo reale compreso); il punto
di accesso nazionale MMTIS e il profilo italiano NeTEx; se inPA espone dati riutilizzabili; come collegare
gli open data ANAC a ciascun comune; se aggiungere "concorsi" al catalogo come dato tenuto a livello
nazionale.

## Il comune su mappa

*Aggiunto il 2026-12-20.*

Il comune virtuale navigabile anche su mappa, a strati che si accendono e spengono:

- **Statici**: defibrillatori, hotspot Wi-Fi, uffici e impianti, mercati, parcheggi e ZTL, zone della
  raccolta rifiuti, fermate.
- **Che cambiano nel giorno**: defibrillatori e uffici **aperti ora** (dagli orari), eventi di oggi, giorno di
  raccolta.
- **In tempo reale**: posizioni degli autobus e posti liberi nei parcheggi, dove sono pubblicati: quali, dove e come leggerli è in [TEMPO-REALE.md](TEMPO-REALE.md).
- **Della trasparenza**: cosa manca e perché, cosa è chiuso ai programmi.

**Defibrillatori (B06), un buon primo strato**:

- La [legge 116/2021](https://www.normattiva.it/eli/id/2021/08/13/21G00126/ORIGINAL) obbliga a registrare
  ogni DAE presso la centrale operativa del 118 e prevede un'app per trovare il più vicino. Non abbiamo
  trovato quei registri come dati aperti: da verificare, regione per regione.
- OpenStreetMap li mappa già (tag
  [`emergency=defibrillator`](https://wiki.openstreetmap.org/wiki/IT:Tag:emergency%3Ddefibrillator), con
  orari e posizione esatta). La comunità italiana li ha scelti come
  [progetto del mese di dicembre 2025](https://community.openstreetmap.org/t/progetto-del-mese-dicembre-2025-defibrillatori-e-idranti/138745),
  e OpenAEDMap li mostra. Qualche regione ha già dati aperti: per esempio l'Emilia-Romagna, con un
  [catalogo CC BY 4.0](https://wiki.openstreetmap.org/wiki/Import/Catalogue/DAE_Emilia-Romagna).
- Cosa aggiungiamo noi: per ogni comune, se pubblica i suoi DAE e dove. Accanto, la mappa della comunità,
  dichiarata come tale. Il dato più utile è "aperto ora": un DAE chiuso di notte non salva nessuno.

**Come, senza server** (da studiare):

- MapLibre GL (libero) per la mappa;
- una base gratuita: tile vettoriali di OpenFreeMap, oppure file PMTiles di Protomaps per regione,
  serviti come file statici;
- gli strati come GeoJSON per comune, generati dal giro;
- licenze: i dati OSM sono ODbL (condividi allo stesso modo). Vanno mostrati come strato a parte, con
  l'attribuzione, senza fonderli nel nostro indice CC BY: da verificare.

## Elenco ordinato delle idee

*Ordine proposto: prima le fondamenta che servono a tutto, poi ciò che vale molto e costa poco.
Fatica: P piccola, M media, G grande.*

| # | Idea | Per chi | Fatica | Note |
|---|---|---|---|---|
| 1 | API statica e file completi con DOI | sviluppatori, tutti | M | fondamenta di tutto il resto |
| 2 | Pagella per comune e rapporti per fornitore | comuni, fornitori | M | la leva per migliorare |
| 3 | Il mio comune, per bisogno (versione a elenco) | cittadini | M | usa la 1 |
| 4 | Gare (ANAC) e concorsi (inPA) per comune | cittadini, giornalisti | P–M | dati nazionali, da collegare |
| 5 | Indice dei feed GTFS per comune | cittadini, sviluppatori | M | Mobility Database, confini ISTAT |
| 6 | Mappa del comune: DAE "aperti ora", Wi-Fi, servizi | cittadini | G | inizia dai DAE |
| 7 | Feed RSS/Atom per comune | cittadini, giornalisti | P | statici |
| 8 | Chiedi al comune (accesso civico già scritto) | cittadini | P | non conserviamo niente |
| 9 | Guide pratiche (robots.txt, CSV) | comuni | P | |
| 10 | Autobus in tempo reale dove pubblicati | cittadini | M | GTFS-Realtime |
| 11 | Pubblicatore GTFS-Realtime libero per le aziende | aziende, cittadini | G | dall'esperienza di Cerignola Bus Live |
| 12 | Mappa d'Italia dei punteggi | tutti | P | |
| 13 | SQL nel browser | ricercatori, giornalisti | P | DuckDB-WASM, dopo la 1 |
| 14 | llms.txt per gli assistenti AI | tutti | P | dopo la 1 |
| 15 | Catalogo DCAT-AP_IT per dati.gov.it | tutti | M | dipende da AgID |
| 16 | Supporto a OIV e RPCT, confronto con ANAC | comuni, istituzioni | M | dopo lo studio di TrasparenzAI |
| 17 | Offerta dell'indice alle istituzioni | istituzioni | P | quando l'indice è maturo |
| 18 | Il comune come videogioco (strato di consultazione) | cittadini, scuole | G | dopo la 1, la 3 e la 6 |
| 18b | Variante: il paese come città da gestire | cittadini, scuole | G | da esplorare per gradi, dopo la 18 |

## Il comune come videogioco

*Aggiunto il 2026-12-20. Uno strato di consultazione: i dati restano quelli dell'indice, cambia solo il modo
di guardarli.*

L'Italia è la mappa di un mondo da esplorare. Ogni comune è un paese, e ogni dato atteso è un edificio:

- il municipio per i bilanci, la stazione per gli orari dei bus, l'antenna per il Wi-Fi;
- la postazione con il cuore per il defibrillatore, la piazza per il mercato, l'isola ecologica per i
  rifiuti.

**Lo stato del dato diventa lo stato dell'edificio**, preso dai motivi e dai rimedi che l'indice calcola già:

| Stato nell'indice | Nel gioco | Tono, per esempio |
|---|---|---|
| pubblicato, aggiornato, leggibile | edificio illuminato | "Dati freschi, leggibili da tutti." |
| edizione vecchia | ragnatele | "Ragnatele! L'ultimo aggiornamento è del 2021." |
| solo PDF scansionato | pergamena | "Una pergamena antica: si legge a occhio, nessun programma la decifra." |
| mancante | cantiere vuoto | "Qui dovrebbe esserci la fermata dell'autobus, ma i costruttori non sono ancora arrivati." |
| chiuso ai programmi (rimedio: chiedere l'accesso) | portone sbarrato | "Il portone è sbarrato: il comune non lascia entrare i robot esploratori." |
| link rotto (rimedio: il comune corregge il sito) | ponte crollato | "Il ponte è crollato: il link non porta più da nessuna parte." |
| server che non risponde (rimedio: attendere) | nebbia | "C'è nebbia: il server dorme, riproveremo più tardi." |
| non ancora censito (rimedio: lavoro nostro) | terra inesplorata | "Terra inesplorata: i nostri esploratori non sono ancora passati." |

**Meccaniche**:

- **Esplorazione**: la nebbia copre i comuni non ancora censiti, quindi l'avanzamento del censimento si
  vede. Il livello del paese viene dall'indice di pubblicazione, non dalla grandezza del comune.
- **Missioni per il cittadino**, che portano ad azioni vere:
  - "trova il bilancio 2026 di…";
  - "chiedi al comune di costruire la fermata", che apre l'accesso civico già scritto (idea 8);
  - "mappa un defibrillatore", che porta agli strumenti di OpenStreetMap (OpenAEDMap, EveryDoor).
- **Traguardi per i comuni**: "primo CSV", "tutto aggiornato", "porte aperte ai robot". Solo rinforzi
  positivi, da mostrare anche nella pagella e nel badge (idea 2). Le regole e un primo elenco sono [più sotto](#i-traguardi-dei-comuni).
- **Viaggio nel tempo**: con la storia dell'indice si vede il paese crescere.
- **Un mondo vivo**: gli autobus si muovono e i parcheggi si riempiono dove il tempo reale è pubblicato ([quali dati, e come recuperarli](TEMPO-REALE.md#nel-gioco)).
- **Classifiche** solo tra comuni della stessa dimensione.
- **Nessun account e nessun dato personale**: i progressi del giocatore restano nel suo browser.

**Regole**:

- **Il gioco non nasconde i fatti**: ogni edificio si apre su una scheda semplice con il link all'originale,
  la data e il formato. C'è sempre una "modalità sobria", a elenco.
- **Il tono scherza sulla situazione, mai sulle persone**: niente derisione di comuni o dipendenti, e lo
  stesso metodo per tutti.
- **Accessibile**: forme e icone, non solo colori (anche per i daltonici), da tastiera e con lettore di
  schermo. Testi alternativi a tutto.
- **Leggero**: 2D, funziona su telefoni vecchi; i dati di un comune si caricano solo quando ci entri (dai
  file dell'API, idea 1).
- **Stile grafico nostro e originale**, con risorse a licenza libera (per esempio grafica CC0), senza
  imitare giochi esistenti.

**Come, senza server** (da studiare):

- vista d'Italia e di regione: una mappa vera con uno stile da gioco (MapLibre con icone nostre);
- vista del paese: una scena 2D con gli edifici (Phaser o PixiJS, librerie libere);
- vista mappa del paese: per ciò che ha un posto preciso (defibrillatori, Wi-Fi, fermate).

**Dipende da**: idea 1 (API), 3 (il mio comune), 6 (mappa). Come idea 18 nell'elenco: fatica G.

### I traguardi dei comuni

*Aggiunti il 2026-12-28.* Accanto alle classifiche, che confrontano i comuni fra loro, i traguardi (*achievement*) che un comune sblocca con ciò che
pubblica. Una classifica ha un solo primo posto; un traguardo lo può raggiungere chiunque, anche un comune di 200 abitanti, e dice
qual è il prossimo passo. Un primo elenco, da rivedere quando si costruisce il gioco:

| Traguardo | Si sblocca quando |
|---|---|
| Prima pietra | il primo dato obbligatorio è pubblicato e si apre |
| Porte aperte | il sito lascia entrare i programmi |
| Parla con le macchine | il primo dato è in un formato aperto (CSV, JSON, XML) |
| Fatto per essere riusato | il primo dato ha una licenza aperta dichiarata |
| Nessun ponte crollato | all'ultimo controllo tutti i link del comune si aprono |
| Sempre fresco | tutti i dati annuali sono all'ultima edizione attesa |
| Buona memoria | uno stesso dato c'è per cinque anni di fila |
| Pronti per l'anno nuovo | il calendario dei rifiuti dell'anno dopo è sul sito prima del 1° gennaio |
| In diretta | almeno un servizio del territorio ha dati in tempo reale |
| Casa di vetro | ci sono tutti i dati obbligatori che cerchiamo |
| Provincia illuminata | di gruppo: tutti i comuni di una provincia hanno «Porte aperte» |

**Regole**:

- **Conta ciò che pubblica il comune.** Un dato che troviamo solo da un ente nazionale o attraverso Cruscotto Italia è utile al cittadino, ma non sblocca un
  traguardo del comune. Fanno eccezione i servizi del territorio, come gli autobus, che spesso pubblica il gestore: lì lo si dice.
- **Mai un traguardo negativo**, e nessun elenco di chi non ce l'ha. Quello che non siamo riusciti a leggere è «non ancora esplorato», non «mancato».
- **Ognuno si può verificare**: mostra il dato che lo ha sbloccato, con il link e la data in cui lo abbiamo visto, che può essere successiva al giorno in cui il
  comune lo ha pubblicato.
- **I «primi» restano per sempre**; quelli che descrivono uno stato («Sempre fresco», «Nessun ponte crollato») valgono finché è vero, e si vede in che periodo lo sono
  stati. Un nostro errore di lettura non ne toglie nessuno: prima si ricontrolla.
- **Ciò che non può esserci non pesa**: una sezione vuota per un dato che esiste solo se il caso si presenta non impedisce «Casa di vetro».
- **Niente punteggio**: si calcolano da ciò che l'indice sa già, quindi non aspettano il nuovo metodo dei punteggi, come invece fanno le classifiche.

**Da decidere**: nomi e soglie; se alcuni hanno gradi (bronzo, argento, oro); se li calcola il gioco o se l'indice li pubblica in un file, così
che li usino anche la pagina del comune e il badge.

### Le caratteristiche dei comuni

*Aggiunte il 2026-12-31, da un'idea dell'utente.* Ogni comune ha una scheda come quella dei personaggi nei giochi di ruolo giapponesi (JRPG), con le sue
caratteristiche mostrate da icone: al posto dei personaggi ci sono i comuni. Dai giochi si prende il genere, non i nomi né la grafica.

I [traguardi](#i-traguardi-dei-comuni) dicono che cosa il comune ha fatto; le caratteristiche dicono **com'è il suo territorio**. Un primo elenco, da rivedere:

| Caratteristica | Da quale dato |
|---|---|
| Terra che trema: zona sismica da 1 (la più pericolosa) a 4 | C18, Protezione Civile: già nell'indice per tutti i comuni. Cerignola è in zona 2 |
| Grandezza: borgo, paese, città | C01, popolazione ISTAT: già nell'indice |
| Che cosa c'è: ospedale, scuole, farmacie, colonnine | C19, C11, C10, C14: già nell'indice, dove l'elenco nazionale li ha |
| Quanto differenzia i rifiuti | C04, ISPRA: la percentuale è nel file di origine, da estrarre |
| Frane e alluvioni | C18, ISPRA: il robots.txt vieta i dati, quindi per ora niente icona |
| Mare, montagna, pianura, isola | Non nel catalogo: da cercare una fonte ufficiale, per esempio ISTAT |

**Regole**:

- **Una caratteristica non è un merito né una colpa**: niente punti, e nessuna classifica dei territori. Stare in zona sismica 1 non è una debolezza del comune.
- **Sui rischi non si scherza**: icona e testo sobri, con la spiegazione ufficiale. La zona sismica dice quanto è pericoloso il territorio, non quanto sono sicuri gli edifici.
- **Ogni icona si apre** sul dato, con la fonte, la data e il link. Ha sempre anche un nome scritto: mai solo il colore o il disegno.
- **Se il dato non c'è, l'icona non c'è**, e la scheda dice che non lo sappiamo: l'assenza dell'icona non deve sembrare «nessun rischio».

**Da decidere**: quali caratteristiche tenere, quante mostrarne insieme, e se sceglierne alcune per cercare comuni simili.

### La pagina del comune: una scheda sola, in pixel art

*Aggiunta il 2026-12-31, da appunti dell'utente.* **I giocatori sono i comuni**: mettendo a disposizione i dati sbloccano elementi e crescono. Il riferimento non è più tanto
il costruttore di città, dove i paesi finirebbero per somigliarsi tutti, quanto il gestionale con mappa e schede dei personaggi (il genere di Crusader Kings 3). Come sempre
si prende il genere, non i nomi né la grafica.

Chi apre un comune vede **una pagina sola**, tutta in pixel art, che si capisce a colpo d'occhio:

- **In alto, la scheda**: abitanti, estensione, [caratteristiche](#le-caratteristiche-dei-comuni) (per esempio la zona sismica), punteggio, [traguardi](#i-traguardi-dei-comuni).
- **Al centro, il riquadro di gioco**: ogni informazione che c'è sblocca qualcosa che si vede. I defibrillatori compaiono al loro posto; con gli orari pubblici (GTFS) girano gli autobus.
- **Dove il dato non c'è, una nebulosa.**
- **Tutto si consulta**: ogni elemento si apre sul dato, con la fonte, la data e il link. È un gioco, ma anche un sito da consultare.

**Proposte da valutare** (non ancora decise):

- **Il riquadro è il territorio vero**, stilizzato: la forma del comune dai confini ISTAT. Così ogni comune è diverso dagli altri, e le posizioni hanno un senso. Ciò che non ha una
  posizione, come il bilancio, sta in un edificio simbolico, dichiarato tale.
- **La nebulosa dice sempre perché**: manca, il sito è chiuso ai programmi, non risponde, non ancora cercato. Solo il primo caso è una mancanza del comune.
- **Autobus**: posizione vera dove c'è il tempo reale; dove c'è solo l'orario girano con la scritta «secondo l'orario».
- **Chi sblocca che cosa**: gli elementi che vengono da un ente nazionale si vedono, ma non sono merito del comune.
- **Il punteggio** resta messo da parte fino al traguardo 6 della [roadmap](ROADMAP.md). Fino ad allora il suo posto nella scheda lo tengono i traguardi.
- **Leggibile**: pixel art per i disegni, caratteri normali per i testi lunghi, e una vista a elenco con gli stessi dati.

### Variante da esplorare: il paese come città da gestire

*Aggiunta il 2026-12-20.* Ispirazione: il genere dei giochi di costruzione di città (quello di SimCity).
Prendiamo le meccaniche del genere, non il gioco: nome, grafica e aspetto restano nostri e originali.

La differenza di fondo: in un city-builder il giocatore costruisce. Qui **la città la costruiscono i dati
del comune**, e il giocatore la esplora, la capisce e spinge perché cresca.

| Meccanica del genere | Da noi |
|---|---|
| La città cresce con gli abitanti | Le case vengono dalla popolazione ISTAT vera; i servizi accesi vengono dai dati pubblicati |
| Quartieri e zone | Tre quartieri: trasparenza (categoria A), servizi (B), dati nazionali (C) |
| Consiglieri che segnalano i problemi | "Il consigliere ai trasporti: mancano gli orari dei bus". Ogni segnalazione porta a un rimedio vero (chi deve agire, cosa chiedere) |
| Viste dei dati sulla città (traffico, inquinamento) | Viste sull'indice: freschezza, leggibilità dai programmi, porte chiuse ai robot, link rotti |
| Il bilancio della città | Il bilancio vero, se pubblicato in CSV; se c'è solo un PDF, "il tesoro è chiuso in una pergamena" |
| Il piano di crescita | Le azioni che lo scorer calcola già: "pubblica X e il paese sale di N punti" |
| La vita in città | Autobus che si muovono (dove c'è il tempo reale), il camion nel giorno di raccolta, gli eventi di oggi |
| La città accanto | I comuni vicini sulla mappa della regione, con lo stesso metodo |
| Modalità libera | "Cosa succederebbe se": il giocatore accende i servizi mancanti e vede il punteggio che il comune avrebbe. Utile anche a scuola, per l'educazione civica |

**Quanto è fattibile**:

- La pianta del paese non è quella vera: è generata in modo stabile dal codice ISTAT (sempre uguale per lo
  stesso comune). La mappa vera resta per ciò che ha un posto preciso.
- 2D isometrico nel browser (Phaser o PixiJS), grafica libera CC0 o nostra, nessun server.
- Fatica grande; il rischio principale è che diventi pesante o che l'aspetto suggerisca più di quanto dicono
  i dati. Regola: ogni cosa visibile deriva da un dato, con la legenda sempre a portata.

**Come esplorarla, per gradi**:

1. Un disegno su carta di un paese (per esempio Cerignola) con i suoi 30 edifici e i loro stati.
2. La tabella "dato → aspetto", completa, per tutti gli stati.
3. Un prototipo cliccabile per un solo comune, con grafica provvisoria.
4. Una prova con cinque persone (un insegnante, un ragazzo, un anziano, un dipendente comunale, uno
   sviluppatore).
5. Decidere se proseguire, e in che misura.

## Decisione: l'indice resta indipendente

*Decisa il 2026-12-20.*

- **Questo repository è la sorgente**: raccoglie, controlla, dà i punteggi e pubblica l'indice. Non dipende
  da niente di ciò che ci verrà costruito sopra.
- **Tutto il resto vive in repository separati**: il comune virtuale, la mappa, il videogioco e le altre
  applicazioni. Consultano l'indice, oppure ne copiano i dati in un loro database, ma non lo modificano mai.
- **Il collegamento è un contratto pubblico**:
  - formati con versione (`schema_version`) e indirizzi stabili;
  - ogni cambiamento che rompe qualcosa viene annunciato, con una nuova versione;
  - le applicazioni scelgono la versione che leggono.
- **Come le applicazioni ricevono i dati** (da decidere in ciascuna):
  - leggono i file pubblicati a ogni aggiornamento, con un loro giro su GitHub Actions;
  - oppure l'indice le avvisa a ogni aggiornamento (un evento `repository_dispatch`).
- **Il loro database**: il file SQLite che l'indice pubblicherà ([ARCHIVIAZIONE.md](ARCHIVIAZIONE.md), deciso il
  2026-12-22), o uno costruito da quello, senza bisogno di un server; un database su server solo se
  un'applicazione ne avrà davvero bisogno.
- **La licenza** (CC BY 4.0) segue i dati: le applicazioni citano l'indice e le fonti originali.

Conseguenza per l'elenco: l'idea 1 (API e file completi) è il contratto tra l'indice e tutto il resto, per
questo viene prima.
