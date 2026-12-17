# Italian Open Data

**Un indice indipendente, costruito da cittadini, dei dati pubblici pubblicati dai comuni italiani:
cosa esiste, dove si trova, in che stato è e cosa manca.**

🇬🇧 [Read in English](README.md)

Gli enti pubblici pubblicano molti dati, ma sono sparsi su centinaia di siti, spesso in formati
che nessuno può riutilizzare, e nessuno tiene traccia di ciò che manca. Questo progetto tiene
quella traccia, in modo aperto:

- un **catalogo** dei dati che ogni comune dovrebbe pubblicare;
- per ogni comune, **una scheda per ogni dato**: dove si trova, quali edizioni esistono, in che formato;
- un **controllo automatico** di ogni link, almeno una volta a settimana: funziona? il contenuto è cambiato? che
  formato ha davvero il file? è un PDF scansionato, o una pagina web al posto del file?
- un **punteggio trasparente** per ogni comune, con le azioni concrete per migliorarlo;
- una **pagina pubblica di statistiche** con i dati aggregati, e tutti i dati grezzi come open data.

**Indicizziamo, non copiamo**: i dati restano alla loro fonte ufficiale. Conserviamo le
descrizioni, l'esito dei controlli e l'impronta digitale (hash) dei file.

<!-- iod:stats:start -->
## Gli ultimi numeri

*Aggiornati automaticamente dal giro giornaliero del 2026-12-17 · metodo di punteggio v0.2*

| | |
|---|---:|
| Comuni indicizzati | **112** |
| Dataset censiti | **1766** su 3360 (52,6 %) |
| Pubblicati · Mancanti · Non applicabili · Chiusi ai robot | 334 · 78 · 2 · 1352 |
| Link controllati | 1541, funzionanti **95 %** |
| File leggibili da una macchina | **1,6 %** dei link funzionanti (CSV, JSON, XML, GTFS…) |
| Chiusi ai robot | **73** su 112: il sito o l'Amministrazione trasparente non è leggibile da un programma: i loro dati valgono 0 |

| Comune | Indice di pubblicazione | Indice di copertura | Censimento |
|---|---:|---:|---:|
| Accadia | 2,9 | 9,1 | 36,7 % |
| Acquaviva delle Fonti 🔒 | 0 | 0 | 70 % |
| Adelfia 🔒 | 0 | 0 | 70 % |
| Alberobello 🔒 | 0 | 0 | 70 % |
| Alberona 🔒 | 0 | 0 | 70 % |
| Altamura | 64 | 100 | 33,3 % |
| Andria | 68,1 | 100 | 33,3 % |
| Anzano di Puglia 🔒 | 0 | 0 | 70 % |
| Apricena 🔒 | 0 | 0 | 70 % |
| Ascoli Satriano 🔒 | 0 | 0 | 70 % |
| Bari 🔒 | 0 | 0 | 70 % |
| Barletta | – | – | 0 % |
| Biccari | 57,5 | 91,7 | 40 % |
| Binetto 🔒 | 0 | 0 | 40 % |
| Bisceglie | 73,3 | 100 | 36,7 % |
| Bitetto 🔒 | 0 | 0 | 40 % |
| Bitonto | 65,4 | 100 | 40 % |
| Bitritto 🔒 | 0 | 0 | 40 % |
| Bovino 🔒 | 0 | 0 | 40 % |
| Cagnano Varano | 44,7 | 70 | 33,3 % |
| Candela | 6,5 | 8,3 | 40 % |
| Canosa di Puglia | 70,9 | 100 | 36,7 % |
| Capurso | – | – | 0 % |
| Carapelle | 40,1 | 66,7 | 30 % |
| Carlantino 🔒 | 0 | 0 | 70 % |
| Carpino 🔒 | 0 | 0 | 70 % |
| Casalnuovo Monterotaro 🔒 | 0 | 0 | 70 % |
| Casalvecchio di Puglia | 66,5 | 100 | 36,7 % |
| Casamassima 🔒 | 0 | 0 | 70 % |
| Cassano delle Murge 🔒 | 0 | 0 | 40 % |
| Castellana Grotte 🔒 | 0 | 0 | 40 % |
| Castelluccio Valmaggiore 🔒 | 0 | 0 | 70 % |
| Castelluccio dei Sauri | 44,2 | 54,5 | 36,7 % |
| Castelnuovo della Daunia | 53,9 | 91,7 | 40 % |
| Celenza Valfortore | 32,9 | 50 | 33,3 % |
| Cellamare 🔒 | 0 | 0 | 70 % |
| Celle di San Vito | 36,6 | 54,5 | 36,7 % |
| Cerignola 🔒 | 11,6 | 15 | 66,7 % |
| Chieuti 🔒 | 0 | 0 | 70 % |
| Conversano | – | – | 0 % |
| Corato | 65,1 | 100 | 36,7 % |
| Deliceto 🔒 | 0 | 0 | 70 % |
| Faeto | 44,8 | 63,6 | 36,7 % |
| Foggia | 61,5 | 75 | 66,7 % |
| Gioia del Colle 🔒 | 0 | 0 | 70 % |
| Giovinazzo | – | – | 0 % |
| Gravina In Puglia | 68,4 | 100 | 33,3 % |
| Grumo Appula 🔒 | 0 | 0 | 70 % |
| Ischitella 🔒 | 0 | 0 | 70 % |
| Isole Tremiti 🔒 | 0 | 0 | 70 % |
| Lesina 🔒 | 0 | 0 | 40 % |
| Locorotondo | – | – | 0 % |
| Lucera 🔒 | 0 | 0 | 70 % |
| Manfredonia | 63,6 | 100 | 36,7 % |
| Margherita di Savoia 🔒 | 0 | 0 | 70 % |
| Mattinata 🔒 | 0 | 0 | 70 % |
| Minervino Murge 🔒 | 0 | 0 | 70 % |
| Modugno 🔒 | 0 | 0 | 70 % |
| Mola di Bari 🔒 | 0 | 0 | 40 % |
| Molfetta 🔒 | 0 | 0 | 70 % |
| Monopoli | 72 | 100 | 40 % |
| Monte Sant'Angelo | 63,6 | 91,7 | 40 % |
| Monteleone di Puglia 🔒 | 0 | 0 | 70 % |
| Motta Montecorvino | 56,7 | 91,7 | 40 % |
| Noci 🔒 | 0 | 0 | 70 % |
| Noicattaro | 69,6 | 100 | 40 % |
| Ordona | 47,9 | 63,6 | 36,7 % |
| Orsara di Puglia | 57,9 | 90,9 | 36,7 % |
| Orta Nova 🔒 | 0 | 0 | 70 % |
| Palo del Colle 🔒 | 0 | 0 | 70 % |
| Panni 🔒 | 0 | 0 | 70 % |
| Peschici 🔒 | 0 | 0 | 70 % |
| Pietramontecorvino | 47,3 | 75 | 40 % |
| Poggio Imperiale 🔒 | 0 | 0 | 70 % |
| Poggiorsini 🔒 | 0 | 0 | 70 % |
| Polignano a Mare 🔒 | 0 | 0 | 40 % |
| Putignano 🔒 | 0 | 0 | 70 % |
| Rignano Garganico 🔒 | 0 | 0 | 70 % |
| Rocchetta Sant'Antonio 🔒 | 0 | 0 | 40 % |
| Rodi Garganico 🔒 | 0 | 0 | 70 % |
| Roseto Valfortore 🔒 | 0 | 0 | 70 % |
| Rutigliano 🔒 | 0 | 0 | 40 % |
| Ruvo di Puglia 🔒 | 0 | 0 | 40 % |
| Sammichele di Bari 🔒 | 0 | 0 | 40 % |
| San Ferdinando di Puglia 🔒 | 0 | 0 | 70 % |
| San Giovanni Rotondo 🔒 | 0 | 0 | 40 % |
| San Marco In Lamis 🔒 | 0 | 0 | 70 % |
| San Marco La Catola 🔒 | 0 | 0 | 70 % |
| San Nicandro Garganico 🔒 | 0 | 0 | 70 % |
| San Paolo di Civitate 🔒 | 0 | 0 | 70 % |
| San Severo 🔒 | 0 | 0 | 70 % |
| Sannicandro di Bari 🔒 | 0 | 0 | 40 % |
| Sant'Agata di Puglia 🔒 | 0 | 0 | 70 % |
| Santeramo in Colle | 61,3 | 91,7 | 40 % |
| Serracapriola 🔒 | 0 | 0 | 70 % |
| Spinazzola 🔒 | 0 | 0 | 70 % |
| Stornara | 22,7 | 47,4 | 70 % |
| Stornarella 🔒 | 0 | 0 | 40 % |
| Terlizzi 🔒 | 0 | 0 | 70 % |
| Toritto 🔒 | 0 | 0 | 70 % |
| Torremaggiore 🔒 | 0 | 0 | 40 % |
| Trani | 70,9 | 100 | 40 % |
| Triggiano | 58,9 | 88,9 | 30 % |
| Trinitapoli 🔒 | 0 | 0 | 70 % |
| Troia | 62,6 | 100 | 36,7 % |
| Turi 🔒 | 0 | 0 | 70 % |
| Valenzano 🔒 | 0 | 0 | 70 % |
| Vico del Gargano | 58 | 83,3 | 40 % |
| Vieste 🔒 | 0 | 0 | 70 % |
| Volturara Appula | 32,7 | 45,5 | 36,7 % |
| Volturino 🔒 | 0 | 0 | 70 % |
| Zapponeta 🔒 | 0 | 0 | 40 % |

🔒 chiuso ai robot: ciò che lì nessuno ha potuto censire vale 0 (metodo v0.2).

In ordine alfabetico: comuni di dimensione diversa, e censiti in misura diversa, non sono confrontabili. 🏆 **[Classifiche](https://italian-open-data.github.io/italian-open-data/it/rankings.html)**: solo categoria A, stessa dimensione, solo comuni censiti per intero.

**Censimento delle piattaforme** (112 comuni): piattaforma riconosciuta per 93, il robots.txt vieta l'accesso automatico per 29, sito irraggiungibile dal cloud per 27 → [dettagli](survey/README.md)

📊 **[Apri la pagina delle statistiche](https://italian-open-data.github.io/italian-open-data/it/)**: grafici, storico e tutti i dati in formato aperto.
<!-- iod:stats:end -->

## La sperimentazione

La provincia di Foggia, tutti i 61 comuni; **Foggia** (grande), **Cerignola** (medio) e
**Stornara** (piccolo) sono stati censiti prima a mano.
→ [Sfoglia i territori](territories/)

## Come funziona

Un giro automatico ogni notte su GitHub Actions, più una persona dove un programma non arriva:

```
OGNI NOTTE, una quota dell'indice: ciò che è aggiornato da più tempo (prima ciò che non è mai stato letto)
  iod survey     ogni comune almeno ogni 30 giorni: che piattaforma, un programma può leggere il sito?
  iod discover   ogni comune con un adattatore almeno ogni 30 giorni: la sua "Amministrazione trasparente"
  iod apply      le nuove edizioni nelle schede; una lettura che trova meno viene fermata per una persona
        │
        ▼
territories/…/datasets/*.yaml         una scheda per dato (trovata da un programma o da una persona)
        │
        ▼
  iod check      ogni link almeno ogni 7 giorni: funziona? è cambiato? che formato ha davvero?
  iod score · iod report · iod site
        │
        ▼
scores/ · territories/…/README.md · GitHub Pages (inglese e italiano)
```

Una persona serve solo dove il programma si ferma: una piattaforma senza adattatore (scritto una
volta, legge tutti i comuni che la usano), un dato che l'adattatore non ha riconosciuto, e la
revisione delle schede proposte dal programma. Le schede riviste da una persona non vengono mai
riscritte da un programma.

Ogni passo ha un tempo massimo: finito quello non comincia niente di nuovo, e ciò che resta viene per primo la
notte dopo. Così nessun giro si avvicina al limite di tempo di GitHub, per quanti comuni ci siano; se i tempi
non bastano si allunga il ciclo, non il giro.

Per aggiungere province: su GitHub, *Actions → Daily update → Run workflow*, con i loro codici ISTAT in
"province" (ad esempio `072` per Bari, oppure `073 074 075` per tre insieme). Quel giro censisce le province intere
e crea i loro comuni (provincia e regione dall'elenco ISTAT); da lì in poi ogni notte li legge per primi, perché non
sono mai stati letti. Molti comuni insieme richiedono qualche notte per essere letti tutti: ogni passo si ferma al
suo limite di tempo e il resto passa per primo la notte dopo.

## Perché in inglese?

Il repository, i file YAML e il codice sono in inglese, per dare al progetto un'impronta
internazionale e permettere a chiunque di riusarlo o di contribuire. La documentazione principale è
tradotta in italiano nella cartella [`docs/it/`](docs/it/):

- [Piano d'azione](docs/it/PIANO.md)
- [Metodologia del punteggio](docs/it/METODOLOGIA.md)
- [Punti aperti](docs/it/PUNTI-APERTI.md): questioni messe da parte per più avanti
- [Come contribuire](docs/it/CONTRIBUIRE.md): per censire un dato bastano un browser e un file YAML

I report dei comuni sono in inglese, ma usano termini semplici e codici stabili (A01, B03…)
che si ritrovano nel catalogo, dove ogni voce ha anche il titolo italiano (`title_it`).

## Licenze

- Codice: [MIT](LICENSE)
- Catalogo, schede, osservazioni e punteggi: [CC BY 4.0](LICENSE-DATA)

I dati collegati da questo archivio appartengono a chi li pubblica e mantengono le loro licenze.

---

*Italian Open Data è un progetto civico e indipendente. Non è affiliato ad alcuna pubblica
amministrazione.*
