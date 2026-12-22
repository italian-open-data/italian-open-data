# Roadmap

*Scritta il 2026-12-21. Un breve elenco di traguardi, per tenere traccia di dove andiamo. Idee e studi sono in
[VISIONE.md](VISIONE.md); le domande aperte in [PUNTI-APERTI.md](PUNTI-APERTI.md).*
*[English](../ROADMAP.md)*

Ogni livello si costruisce su quello sotto e si limita a leggerlo: l'indice resta indipendente (vedi
*Decisione: l'indice resta indipendente* in [VISIONE.md](VISIONE.md)).

| # | Traguardo | Stato |
|---|---|---|
| 1 | Raccogliere i dati, sempre | quasi fatto |
| 2 | Salvare i dati in modo che sia facile prenderli ed esplorarli | da decidere |
| 3 | La pagina GitHub: ogni dato leggibile subito, a ogni aggiornamento | in parte fatto |
| 4 | Il gioco: il comune come una città da gestire | idea |
| 5 | Il portale: i dati mostrati nel modo consueto | idea |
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

## 2. Salvare i dati

Come tenere le raccolte perché sia facile prenderle ed esplorarle.

- **Oggi:** schede YAML (1,1 GB, 236.790 file) e JSON divisi per provincia (punteggi 188 MB, scoperte
  159 MB, stato dei link 58 MB). La storia git occupa 182 MB compressa e cresce a ogni aggiornamento.
- **Opzione da valutare quando lo costruiremo** (non decisa): i file di testo (YAML/JSON) restano la fonte, perché git mostra ogni modifica, tiene la storia
  e permette a chiunque di correggere una scheda con una pull request. Un **database SQLite** (e forse Parquet)
  viene *costruito* da quei file a ogni aggiornamento e pubblicato da scaricare (release GitHub o Pages), mai
  salvato nel repository: un file binario rifatto ogni 2 ore riempirebbe la storia git.
- **Da decidere:** se le 236.790 schede YAML debbano diventare un file per comune; quanta storia tenere in git;
  uno schema con versione (il contratto pubblico che leggono gli altri livelli).

## 3. La pagina GitHub

La parte più importante e più informativa del progetto: la faccia leggibile della fonte di verità, su cui si
costruiscono tutti gli altri livelli. Rifatta a ogni aggiornamento.

- **Oggi:** sito bilingue con classifiche, statistiche, motivi, censimento e scoperte.
- **Resta:** raggruppare e ordinare tutto con un criterio chiaro (Italia → regione → provincia → comune; per
  dato; per piattaforma; per motivo), pagine leggere (alcune oggi pesano 14 MB: una per regione), una pagina
  per comune che dica a colpo d'occhio cosa c'è e cosa manca, e i download del traguardo 2.
- **Limite:** i siti GitHub Pages arrivano a 1 GB (oggi 279 MB).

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
