# Roadmap

*Scritta il 2026-12-21. Un breve elenco di traguardi, per tenere traccia di dove andiamo. Idee e studi sono in
[VISIONE.md](VISIONE.md); le domande aperte in [PUNTI-APERTI.md](PUNTI-APERTI.md).*
*[English](../ROADMAP.md)*

Ogni livello si costruisce su quello sotto e si limita a leggerlo: l'indice resta indipendente (vedi
*Decisione: l'indice resta indipendente* in [VISIONE.md](VISIONE.md)).

| # | Traguardo | Stato |
|---|---|---|
| 1 | Raccogliere i dati, sempre | quasi fatto |
| 1b | I dati pubblici oltre *Amministrazione trasparente*, a partire dagli orari degli autobus | iniziato: orari degli autobus indicizzati |
| 2 | Salvare i dati in modo che sia facile prenderli ed esplorarli | deciso, da costruire |
| 3 | La pagina GitHub: ogni dato leggibile subito, a ogni aggiornamento | in parte fatto |
| 4 | Il gioco: il comune come una città da gestire | idea |
| 5 | Il portale: i dati mostrati nel modo consueto | idea |
| 6 | Il punteggio: un metodo nuovo, quando ci saranno i dati | messo da parte |
| — | Chiedere a fornitori e comuni di aprire quello che è chiuso | dopo 1 e 3 |
| — | Trasversale: API REST e infrastruttura | da decidere |

## 1. Raccogliere i dati, sempre

Una GitHub Action che non si ferma mai: censisce ogni comune, scopre i dati, controlla i link e salva quello
che è cambiato. Vanno bene dati con errori e mancanze, purché ogni mancanza dica perché.

- **Fatto:** tutta Italia (7.893 comuni), workflow ogni 2 ore che si rilancia da solo, un motivo per ogni dato
  non aggiornato, file divisi sotto i limiti di GitHub.
- **Resta:** adattatori per le piattaforme non ancora lette (ComuneWeb,
  Municipium, le ultime sconosciute) e i punti di qualità in PUNTI-APERTI.md (sezioni vuote).
- **Fatto quando:** il workflow gira un mese senza fallimenti e ogni comune ha una lettura, o un motivo per
  cui non ce l'ha.

## 1b. I dati pubblici oltre *Amministrazione trasparente*

*Aggiunto il 2026-12-23.* Oggi gli adattatori cercano solo i 12 dati della categoria A. Gli altri 18 del catalogo
(servizi, B; dati tenuti da altri enti, C) sono stati cercati al massimo a mano, nei tre comuni pilota. Molti non
stanno affatto nel sito del comune: sono in fonti regionali o nazionali, dove una sola lettura copre molti comuni e
non serve un adattatore per ogni piattaforma.

**La regola non cambia: indicizzare, non copiare.** Conserviamo l'indirizzo da cui recuperare ogni dato, chi lo
pubblica, il formato, la licenza e la data. Un file si può aprire per capire che cosa copre, poi si butta.

**Prima: gli orari degli autobus (GTFS)**, B01 e B02.

1. **Misurato il 2026-12-23**, sui feed di due cataloghi aperti (Mobility Database, Transitous) che un programma può
   aprire. Comuni con almeno una fermata di autobus di un feed ancora valido: **1.954 (25%, 38% della popolazione)**
   dalle fonti ufficiali; 5.331 (68%, 78% della popolazione) aggiungendo due servizi che rielaborano dati altrui
   (BusOne, gratuito solo per usi non commerciali, e uno per la Sicilia). Quasi complete con le sole fonti ufficiali:
   Sardegna, Calabria, Toscana.
2. **Costruito il 2026-12-24**: `iod transit`, parte dell'aggiornamento normale, ogni 7 giorni per ogni fonte. Alla prima
   prova si sono letti 27 dei 31 feed di [`catalog/transit-feeds.yaml`](../../catalog/transit-feeds.yaml): **2.224 comuni
   (28%, 42% della popolazione)**, Bologna e Ferrara comprese. Per ognuno: il link, chi lo pubblica, le fermate, le linee
   e l'ultimo giorno coperto; mai il feed ([ARCHIVIAZIONE.md](ARCHIVIAZIONE.md#orari-degli-autobus)).
3. Le linee con tutte le fermate in un solo comune sono distinte da quelle di passaggio: ne hanno 236 comuni.
4. **Sul sito dal 2026-12-24**: nella pagina di ogni comune chi pubblica l'orario, le fermate, le linee, fino a quando vale
   e il link ufficiale; l'icona dell'autobus nell'elenco dei comuni apre il file.
5. Poi il tempo reale (GTFS-Realtime), dove l'azienda lo pubblica.

**Deciso il 2026-12-23: per ora solo fonti ufficiali**, cioè feed pubblicati dall'azienda, dal comune o dalla
regione. Un feed rielaborato da altri non si indicizza, nemmeno dove è l'unico.

**Ancora da chiarire:** se un programma può leggere il catalogo pubblico del punto di accesso nazionale (cciss.it),
dove stanno molti feed ufficiali: il suo robots.txt rimanda a una pagina di accesso, quindi non l'abbiamo aperto. E i
feed ufficiali chiusi ai programmi o rotti: Napoli (il file di ANM sta su un server il cui robots.txt lo vieta), Milano e
Lecce (accesso negato), Nuoro e Sassari (l'indirizzo porta alla pagina iniziale di Google).

**Poi: che cos'altro si può raccogliere.** Uno studio, non un elenco di promesse. Per ogni candidato: chi lo tiene,
se è aperto e con quale licenza, se un programma può leggerlo, quanti comuni copre, ogni quanto cambia, a chi serve
e se contiene dati personali (in quel caso resta fuori).

- *Già nel catalogo:* raccolta rifiuti, strutture comunali, parcheggi e ZTL, defibrillatori, eventi, Wi-Fi, mercati
  (B03–B09); popolazione, bilanci, pagamenti SIOPE, rifiuti urbani, contratti pubblici, progetti finanziati,
  risultati elettorali, consumo di suolo (C01–C09).
- *Candidati nuovi, da verificare:* concorsi pubblici, scuole, farmacie e servizi sanitari, qualità dell'aria,
  rischio di frane e alluvioni, luoghi della cultura, punti di ricarica per veicoli elettrici.

**Studio fatto il 2026-12-24:** [Quanti dati pubblici può dare un comune?](STUDIO-DATI.md) In breve: 95 obblighi per i
piccoli comuni, di cui i nostri 12 dati ne coprono 20; altri 36 stanno nelle sezioni che i lettori aprono già, e una prova
su 120 comuni ne ha trovato la maggior parte; i facoltativi migliori vengono da fonti nazionali aperte. Lo studio propone
un ordine; la scelta è ancora da fare.

**Un solo ciclo per tutto.** Un nuovo tipo di dato entra nell'aggiornamento che gira già, con le stesse regole su che
cosa è scaduto. Cambia solo il punto di partenza: una fonte regionale o nazionale si apre una volta e i suoi dati si
assegnano a tutti i comuni che copre, invece di una volta per comune. Per ora questi dati non entrano nel punteggio
(traguardo 6).

- **Fatto quando:** di ogni comune si sa se un feed GTFS lo copre, e ogni candidato ha un sì, un no o un "non ora"
  con il suo motivo.

Da dove viene l'idea: *Scenario: il comune virtuale* in [VISIONE.md](VISIONE.md).

## 2. Salvare i dati

Come tenere le raccolte perché sia facile prenderle ed esplorarle.

- **Prima:** schede YAML (236.790 file, circa 200 MB di contenuto che occupano 1,1 GB su disco) e JSON divisi per
  provincia. La storia git cresceva a ogni aggiornamento.
- **Deciso il 2026-12-22:** un solo **database SQLite** è la fonte dei dati raccolti. L'aggiornamento lo scrive e lo
  pubblica su GitHub Releases, mai in git. Codice, catalogo e correzioni delle persone restano in git come testo. Il
  sito e un JSON per comune si costruiscono dal database. Il disegno, lo schema e i passi sono in
  [ARCHIVIAZIONE.md](ARCHIVIAZIONE.md).
- **Fatto:** dal 2026-12-23 l'aggiornamento lavora sul database e lo pubblica; i vecchi file sono usciti da git.
- **Resta:** un JSON per comune, per le pagine e per il gioco.
- **Fatto quando:** l'aggiornamento non salva più dati in git, e sito, punteggi e download vengono dal database.

## 3. La pagina GitHub

La parte più importante e più informativa del progetto: la faccia leggibile della fonte di verità, su cui si
costruiscono tutti gli altri livelli. Rifatta a ogni aggiornamento.

- **Oggi:** sito bilingue. La pagina principale dice a colpo d'occhio quanti comuni riusciamo a leggere, e quali dati
  hanno; l'elenco dei comuni ha un'icona per ogni dato, l'esito della lettura e il motivo, con
  ricerca e filtri; ogni regione ha un riassunto, provincia per provincia. Poi motivi, censimento e scoperte.
- **Resta:** i download del traguardo 2. Gli autobus vengono dagli orari ufficiali; gli altri servizi locali (rifiuti, parcheggi…) hanno l'icona, ma
  nessuno li cerca ancora in automatico.
- **Limite:** i siti GitHub Pages arrivano a 1 GB (610 MB il 24 dicembre).

## 4. Il gioco

La vista "città da gestire": ogni comune come una città i cui edifici sono i suoi dati, aggiornata
periodicamente e, per gli autobus, in tempo reale.

- Legge i file del traguardo 2, mai le fonti direttamente.
- **Da decidere:** dati in memoria o da database. Un comune pesa poche centinaia di KB: un file per comune
  basta al gioco, e SQLite nel browser (sql.js, DuckDB-Wasm) per le ricerche tra più comuni.
- Il tempo reale (GTFS-RT) non può venire dalle GitHub Actions (al massimo ogni 2 ore): serve un server (vedi
  sotto).
- **Extra, da valutare per ultimo:** il meteo, mostrato nello stesso stile di gioco (pioggia, sole, neve sulla
  città). Verrebbe da una fonte meteo aperta, ancora da scegliere, letta dal gioco in diretta e non salvata
  nell'indice.

## 5. Il portale

La vista consueta dei dati, per chi non vuole un gioco: cercare un comune, vederne i dati e il punteggio. Per
ultimo o in parallelo al traguardo 4. Costa meno del gioco e può condividerne file e componenti.

## 6. Il punteggio

*Messo da parte il 2026-12-24.* Un punteggio ha senso quando ci sono i dati che misura. Oggi ci sono i 12 dati di
*Amministrazione trasparente*, nemmeno completi, e ogni nuovo tipo di dato cambierebbe i punteggi. Ci torniamo quando il
traguardo 1b avrà portato i dati che servono. Fino ad allora il metodo attuale (v0.2) non cambia.

Quello che sappiamo già, da cui ripartire:

- **Più dati non devono mai abbassare un punteggio.** L'indice attuale è una media: un comune a 78 che pubblica un dato
  in più che vale 40 scende. Una via d'uscita: una base da 0 a 100 per i dati obbligatori per legge, più punti extra
  per gli altri.
- **Un dato che manca non è sempre una colpa:** un piccolo paese può non avere autobus, e spesso non possiamo saperlo.
- **Chi pubblica:** se il dato lo pubblica l'azienda o la Regione, i punti vanno al comune?
- **I dati nazionali uguali per tutti** (la popolazione, per esempio) non dicono nulla sul comune.
- **Chiuso non è uguale a mancante:** oggi valgono 0 tutti e due.
- **Comuni di dimensione diversa:** confrontati insieme o separati.

- **Fatto quando:** il metodo nuovo è scritto, concordato e applicato a dati che coprono gran parte d'Italia.

## Chiedere i dati che sono chiusi

Alcuni fornitori chiudono i dati di tutti i loro comuni con una riga (L190, trasparenzaPA.it, Diaphanum, URBI, OpenCity
dietro Bunny Shield): basterebbe una modifica ciascuno per aprirli. Scriveremo a loro e ai comuni **dopo** aver finito i
censimenti e reso presentabile la pagina GitHub (traguardo 3), così che la richiesta mostri a che cosa servono i dati.
Non prima, e non durante le feste.

- **Già pronto:** l'elenco di chi deve agire e perché (i motivi sul sito; il punto 23 e altri in PUNTI-APERTI.md).

## Trasversale: API REST e infrastruttura

- **Prima un'API statica:** file JSON con versione su GitHub Pages (`api/v1/comuni/071020.json`) coprono quasi
  tutte le letture, senza costi e senza chiavi.
- **API privata con API key**, per ora: solo per quello che i file non possono fare (ricerche, tempo reale).
  Serve un server, quindi una scelta di hosting e del suo costo: da decidere quando il traguardo 4 o 5 ne avrà
  bisogno.
- **Licenze da decidere prima di pubblicare altro:** il codice (MIT o EUPL-1.2, punto aperto 9) e i dati
  (CC BY 4.0 è la scelta consueta per i dati pubblici aperti).
