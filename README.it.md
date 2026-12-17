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

*Aggiornati automaticamente dal giro di aggiornamento del 2026-12-17 · metodo di punteggio v0.2*

| | |
|---|---:|
| Comuni indicizzati | **256** |
| Dataset censiti | **3621** su 7680 (47,1 %) |
| Pubblicati · Mancanti · Non applicabili · Chiusi ai robot | 598 · 121 · 2 · 2900 |
| Link controllati | 2644, funzionanti **93,3 %** |
| File leggibili da una macchina | **1,2 %** dei link funzionanti (CSV, JSON, XML, GTFS…) |
| Chiusi ai robot | **163** su 256: il sito o l'Amministrazione trasparente non è leggibile da un programma: i loro dati valgono 0 |

| Comune | Indice di pubblicazione | Indice di copertura | Censimento |
|---|---:|---:|---:|
| Accadia | 2,9 | 9,1 | 36,7 % |
| Acquaviva delle Fonti 🔒 | 0 | 0 | 70 % |
| Adelfia 🔒 | 0 | 0 | 70 % |
| Alberobello 🔒 | 0 | 0 | 70 % |
| Alberona 🔒 | 0 | 0 | 70 % |
| Alessano 🔒 | 0 | 0 | 70 % |
| Alezio 🔒 | 0 | 0 | 40 % |
| Alliste | – | – | 0 % |
| Altamura | 64 | 100 | 33,3 % |
| Andrano 🔒 | 0 | 0 | 70 % |
| Andria | 68,1 | 100 | 33,3 % |
| Anzano di Puglia 🔒 | 0 | 0 | 70 % |
| Apricena 🔒 | 0 | 0 | 70 % |
| Aradeo 🔒 | 0 | 0 | 70 % |
| Arnesano | 68,3 | 100 | 30 % |
| Ascoli Satriano 🔒 | 0 | 0 | 70 % |
| Avetrana 🔒 | 0 | 0 | 40 % |
| Bagnolo del Salento 🔒 | 0 | 0 | 40 % |
| Bari 🔒 | 0 | 0 | 70 % |
| Barletta | – | – | 0 % |
| Biccari | 57,5 | 91,7 | 40 % |
| Binetto 🔒 | 0 | 0 | 40 % |
| Bisceglie | 73,3 | 100 | 36,7 % |
| Bitetto 🔒 | 0 | 0 | 40 % |
| Bitonto | 65,4 | 100 | 40 % |
| Bitritto 🔒 | 0 | 0 | 40 % |
| Botrugno 🔒 | 0 | 0 | 70 % |
| Bovino 🔒 | 0 | 0 | 40 % |
| Brindisi | – | – | 0 % |
| Cagnano Varano | 44,7 | 70 | 33,3 % |
| Calimera 🔒 | 0 | 0 | 70 % |
| Campi Salentina 🔒 | 0 | 0 | 70 % |
| Candela | 6,5 | 8,3 | 40 % |
| Cannole 🔒 | 0 | 0 | 70 % |
| Canosa di Puglia | 70,9 | 100 | 36,7 % |
| Caprarica di Lecce | – | – | 0 % |
| Capurso | – | – | 0 % |
| Carapelle | 40,1 | 66,7 | 30 % |
| Carlantino 🔒 | 0 | 0 | 70 % |
| Carmiano | 69 | 100 | 33,3 % |
| Carosino 🔒 | 0 | 0 | 40 % |
| Carovigno | 65,6 | 100 | 33,3 % |
| Carpignano Salentino | 45,5 | 81,8 | 36,7 % |
| Carpino 🔒 | 0 | 0 | 70 % |
| Casalnuovo Monterotaro 🔒 | 0 | 0 | 70 % |
| Casalvecchio di Puglia | 66,5 | 100 | 36,7 % |
| Casamassima 🔒 | 0 | 0 | 70 % |
| Casarano 🔒 | 0 | 0 | 70 % |
| Cassano delle Murge 🔒 | 0 | 0 | 40 % |
| Castellana Grotte 🔒 | 0 | 0 | 40 % |
| Castellaneta | – | – | 0 % |
| Castelluccio Valmaggiore 🔒 | 0 | 0 | 70 % |
| Castelluccio dei Sauri | 44,2 | 54,5 | 36,7 % |
| Castelnuovo della Daunia | 53,9 | 91,7 | 40 % |
| Castri di Lecce 🔒 | 0 | 0 | 40 % |
| Castrignano Del Capo 🔒 | 0 | 0 | 70 % |
| Castrignano de' Greci 🔒 | 0 | 0 | 40 % |
| Castro | – | – | 0 % |
| Cavallino | 61,6 | 90 | 33,3 % |
| Ceglie Messapica 🔒 | 0 | 0 | 70 % |
| Celenza Valfortore | 32,9 | 50 | 33,3 % |
| Cellamare 🔒 | 0 | 0 | 70 % |
| Celle di San Vito | 36,6 | 54,5 | 36,7 % |
| Cellino San Marco | 65,2 | 100 | 36,7 % |
| Cerignola 🔒 | 11,6 | 15 | 66,7 % |
| Chieuti 🔒 | 0 | 0 | 70 % |
| Cisternino | – | – | 0 % |
| Collepasso 🔒 | 0 | 0 | 70 % |
| Conversano | – | – | 0 % |
| Copertino 🔒 | 0 | 0 | 70 % |
| Corato | 65,1 | 100 | 36,7 % |
| Corigliano d'otranto 🔒 | 0 | 0 | 70 % |
| Corsano 🔒 | 0 | 0 | 70 % |
| Crispiano 🔒 | 0 | 0 | 70 % |
| Cursi | 42,3 | 72,7 | 36,7 % |
| Cutrofiano | – | – | 0 % |
| Deliceto 🔒 | 0 | 0 | 70 % |
| Diso 🔒 | 0 | 0 | 70 % |
| Erchie 🔒 | 0 | 0 | 40 % |
| Faeto | 44,8 | 63,6 | 36,7 % |
| Faggiano 🔒 | 0 | 0 | 40 % |
| Fasano 🔒 | 0 | 0 | 70 % |
| Foggia | 61,5 | 75 | 66,7 % |
| Fragagnano 🔒 | 0 | 0 | 70 % |
| Francavilla Fontana 🔒 | 0 | 0 | 70 % |
| Gagliano del Capo | – | – | 0 % |
| Galatina 🔒 | 0 | 0 | 40 % |
| Galatone 🔒 | 0 | 0 | 70 % |
| Gallipoli | – | – | 0 % |
| Ginosa 🔒 | 0 | 0 | 70 % |
| Gioia del Colle 🔒 | 0 | 0 | 70 % |
| Giovinazzo | – | – | 0 % |
| Giuggianello 🔒 | 0 | 0 | 70 % |
| Giurdignano | – | – | 0 % |
| Gravina In Puglia | 68,4 | 100 | 33,3 % |
| Grottaglie | 70,1 | 100 | 23,3 % |
| Grumo Appula 🔒 | 0 | 0 | 70 % |
| Guagnano | 66 | 91,7 | 40 % |
| Ischitella 🔒 | 0 | 0 | 70 % |
| Isole Tremiti 🔒 | 0 | 0 | 70 % |
| Laterza 🔒 | 0 | 0 | 70 % |
| Latiano 🔒 | 0 | 0 | 40 % |
| Lecce | – | – | 0 % |
| Leporano 🔒 | 0 | 0 | 40 % |
| Lequile | 4,6 | 9,1 | 36,7 % |
| Lesina 🔒 | 0 | 0 | 40 % |
| Leverano | – | – | 0 % |
| Lizzanello 🔒 | 0 | 0 | 70 % |
| Lizzano 🔒 | 0 | 0 | 40 % |
| Locorotondo | – | – | 0 % |
| Lucera 🔒 | 0 | 0 | 70 % |
| Maglie 🔒 | 0 | 0 | 70 % |
| Manduria 🔒 | 0 | 0 | 40 % |
| Manfredonia | 63,6 | 100 | 36,7 % |
| Margherita di Savoia 🔒 | 0 | 0 | 70 % |
| Martano | 59,6 | 100 | 36,7 % |
| Martignano | 56 | 81,8 | 36,7 % |
| Martina Franca 🔒 | 0 | 0 | 40 % |
| Maruggio 🔒 | 0 | 0 | 40 % |
| Massafra 🔒 | 0 | 0 | 40 % |
| Matino 🔒 | 0 | 0 | 70 % |
| Mattinata 🔒 | 0 | 0 | 70 % |
| Melendugno 🔒 | 0 | 0 | 40 % |
| Melissano 🔒 | 0 | 0 | 70 % |
| Melpignano 🔒 | 0 | 0 | 70 % |
| Mesagne | 70,2 | 100 | 30 % |
| Miggiano 🔒 | 0 | 0 | 70 % |
| Minervino Murge 🔒 | 0 | 0 | 70 % |
| Minervino di Lecce 🔒 | 0 | 0 | 70 % |
| Modugno 🔒 | 0 | 0 | 70 % |
| Mola di Bari 🔒 | 0 | 0 | 40 % |
| Molfetta 🔒 | 0 | 0 | 70 % |
| Monopoli | 72 | 100 | 40 % |
| Monte Sant'Angelo | 63,6 | 91,7 | 40 % |
| Monteiasi 🔒 | 0 | 0 | 40 % |
| Monteleone di Puglia 🔒 | 0 | 0 | 70 % |
| Montemesola 🔒 | 0 | 0 | 40 % |
| Monteparano 🔒 | 0 | 0 | 70 % |
| Monteroni di Lecce 🔒 | 0 | 0 | 40 % |
| Montesano Salentino 🔒 | 0 | 0 | 70 % |
| Morciano di Leuca | 37,6 | 60 | 33,3 % |
| Motta Montecorvino | 56,7 | 91,7 | 40 % |
| Mottola 🔒 | 0 | 0 | 40 % |
| Muro Leccese 🔒 | 0 | 0 | 70 % |
| Nardo' | 56,3 | 91,7 | 40 % |
| Neviano | – | – | 0 % |
| Noci 🔒 | 0 | 0 | 70 % |
| Nociglia 🔒 | 0 | 0 | 40 % |
| Noicattaro | 69,6 | 100 | 40 % |
| Novoli | – | – | 0 % |
| Ordona | 47,9 | 63,6 | 36,7 % |
| Oria | 63,8 | 100 | 36,7 % |
| Orsara di Puglia | 57,9 | 90,9 | 36,7 % |
| Orta Nova 🔒 | 0 | 0 | 70 % |
| Ortelle | – | – | 0 % |
| Ostuni | – | – | 0 % |
| Otranto 🔒 | 0 | 0 | 40 % |
| Palagianello 🔒 | 0 | 0 | 40 % |
| Palagiano 🔒 | 0 | 0 | 70 % |
| Palmariggi 🔒 | 0 | 0 | 70 % |
| Palo del Colle 🔒 | 0 | 0 | 70 % |
| Panni 🔒 | 0 | 0 | 70 % |
| Parabita | 55,6 | 90,9 | 36,7 % |
| Patu' | – | – | 0 % |
| Peschici 🔒 | 0 | 0 | 70 % |
| Pietramontecorvino | 47,3 | 75 | 40 % |
| Poggiardo 🔒 | 0 | 0 | 70 % |
| Poggio Imperiale 🔒 | 0 | 0 | 70 % |
| Poggiorsini 🔒 | 0 | 0 | 70 % |
| Polignano a Mare 🔒 | 0 | 0 | 40 % |
| Porto Cesareo 🔒 | 0 | 0 | 70 % |
| Pulsano 🔒 | 0 | 0 | 40 % |
| Putignano 🔒 | 0 | 0 | 70 % |
| Racale | 0 | 0 | 40 % |
| Rignano Garganico 🔒 | 0 | 0 | 70 % |
| Roccaforzata 🔒 | 0 | 0 | 40 % |
| Rocchetta Sant'Antonio 🔒 | 0 | 0 | 40 % |
| Rodi Garganico 🔒 | 0 | 0 | 70 % |
| Roseto Valfortore 🔒 | 0 | 0 | 70 % |
| Ruffano 🔒 | 0 | 0 | 40 % |
| Rutigliano 🔒 | 0 | 0 | 40 % |
| Ruvo di Puglia 🔒 | 0 | 0 | 40 % |
| Salice Salentino | 63,5 | 100 | 30 % |
| Salve 🔒 | 0 | 0 | 40 % |
| Sammichele di Bari 🔒 | 0 | 0 | 40 % |
| San Cassiano 🔒 | 0 | 0 | 70 % |
| San Cesario di Lecce 🔒 | 0 | 0 | 40 % |
| San Donaci 🔒 | 0 | 0 | 70 % |
| San Donato di Lecce | 4,4 | 8,3 | 40 % |
| San Ferdinando di Puglia 🔒 | 0 | 0 | 70 % |
| San Giorgio Ionico 🔒 | 0 | 0 | 70 % |
| San Giovanni Rotondo 🔒 | 0 | 0 | 40 % |
| San Marco In Lamis 🔒 | 0 | 0 | 70 % |
| San Marco La Catola 🔒 | 0 | 0 | 70 % |
| San Marzano di San Giuseppe 🔒 | 0 | 0 | 70 % |
| San Michele Salentino 🔒 | 0 | 0 | 70 % |
| San Nicandro Garganico 🔒 | 0 | 0 | 70 % |
| San Pancrazio Salentino | 69,9 | 100 | 33,3 % |
| San Paolo di Civitate 🔒 | 0 | 0 | 70 % |
| San Pietro In Lama | 62,6 | 100 | 36,7 % |
| San Pietro Vernotico | – | – | 0 % |
| San Severo 🔒 | 0 | 0 | 70 % |
| San Vito dei Normanni 🔒 | 0 | 0 | 70 % |
| Sanarica 🔒 | 0 | 0 | 70 % |
| Sannicandro di Bari 🔒 | 0 | 0 | 40 % |
| Sannicola 🔒 | 0 | 0 | 70 % |
| Sant'Agata di Puglia 🔒 | 0 | 0 | 70 % |
| Santa Cesarea Terme | – | – | 0 % |
| Santeramo in Colle | 61,3 | 91,7 | 40 % |
| Sava 🔒 | 0 | 0 | 40 % |
| Scorrano 🔒 | 0 | 0 | 40 % |
| Secli' 🔒 | 0 | 0 | 70 % |
| Serracapriola 🔒 | 0 | 0 | 70 % |
| Sogliano Cavour | – | – | 0 % |
| Soleto 🔒 | 0 | 0 | 40 % |
| Specchia 🔒 | 0 | 0 | 70 % |
| Spinazzola 🔒 | 0 | 0 | 70 % |
| Spongano 🔒 | 0 | 0 | 70 % |
| Squinzano | 53,8 | 100 | 36,7 % |
| Statte 🔒 | 0 | 0 | 40 % |
| Sternatia | 0 | 0 | 33,3 % |
| Stornara | 22,7 | 47,4 | 70 % |
| Stornarella 🔒 | 0 | 0 | 40 % |
| Supersano 🔒 | 0 | 0 | 70 % |
| Surano | – | – | 0 % |
| Surbo | – | – | 0 % |
| Taranto | 64,6 | 100 | 40 % |
| Taurisano 🔒 | 0 | 0 | 40 % |
| Taviano 🔒 | 0 | 0 | 70 % |
| Terlizzi 🔒 | 0 | 0 | 70 % |
| Tiggiano 🔒 | 0 | 0 | 40 % |
| Torchiarolo 🔒 | 0 | 0 | 70 % |
| Toritto 🔒 | 0 | 0 | 70 % |
| Torre Santa Susanna 🔒 | 0 | 0 | 40 % |
| Torremaggiore 🔒 | 0 | 0 | 40 % |
| Torricella | – | – | 0 % |
| Trani | 70,9 | 100 | 40 % |
| Trepuzzi | 33,8 | 50 | 33,3 % |
| Tricase 🔒 | 0 | 0 | 40 % |
| Triggiano | 58,9 | 88,9 | 30 % |
| Trinitapoli 🔒 | 0 | 0 | 70 % |
| Troia | 62,6 | 100 | 36,7 % |
| Tuglie 🔒 | 0 | 0 | 70 % |
| Turi 🔒 | 0 | 0 | 70 % |
| Ugento | 68,3 | 100 | 36,7 % |
| Uggiano la Chiesa | 69,9 | 100 | 36,7 % |
| Valenzano 🔒 | 0 | 0 | 70 % |
| Veglie | – | – | 0 % |
| Vernole | – | – | 0 % |
| Vico del Gargano | 58 | 83,3 | 40 % |
| Vieste 🔒 | 0 | 0 | 70 % |
| Villa Castelli | 48,9 | 72,7 | 36,7 % |
| Volturara Appula | 32,7 | 45,5 | 36,7 % |
| Volturino 🔒 | 0 | 0 | 70 % |
| Zapponeta 🔒 | 0 | 0 | 40 % |
| Zollino 🔒 | 0 | 0 | 40 % |

🔒 chiuso ai robot: ciò che lì nessuno ha potuto censire vale 0 (metodo v0.2).

In ordine alfabetico: comuni di dimensione diversa, e censiti in misura diversa, non sono confrontabili. 🏆 **[Classifiche](https://italian-open-data.github.io/italian-open-data/it/rankings.html)**: solo categoria A, stessa dimensione, solo comuni censiti per intero.

**Censimento delle piattaforme** (256 comuni): piattaforma riconosciuta per 174, il robots.txt vieta l'accesso automatico per 39, sito irraggiungibile dal cloud per 78 → [dettagli](survey/README.md)

📊 **[Apri la pagina delle statistiche](https://italian-open-data.github.io/italian-open-data/it/)**: grafici, storico e tutti i dati in formato aperto.
<!-- iod:stats:end -->

## La sperimentazione

La provincia di Foggia, tutti i 61 comuni; **Foggia** (grande), **Cerignola** (medio) e
**Stornara** (piccolo) sono stati censiti prima a mano.
→ [Sfoglia i territori](territories/)

## Come funziona

Un aggiornamento automatico sempre attivo su GitHub Actions, più una persona dove un programma non arriva:

```
OGNI 2 ORE, solo ciò che è dovuto: prima il mai letto, poi ciò che è vecchio, poi gli errori dopo la loro attesa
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

Ogni passo ha un tempo massimo: finito quello non comincia niente di nuovo, e il giro successivo, che GitHub
tiene in attesa, continua subito. Un giro che non trova niente di dovuto finisce in un paio di minuti e non fa
commit. Così nessun giro si avvicina al limite di tempo di GitHub, per quanti comuni ci siano: ciò che è dovuto
viene letto appena lo è.

Un errore viene riprovato dopo un'attesa che dipende dal motivo: 1 ora per un server che non ha risposto
(raddoppia a ogni nuovo errore), 6 ore per una pagina anti-bot o un accesso negato, 1 giorno per un indirizzo
inesistente; il robots.txt viene riletto quando la voce invecchia. La pagina *Perché non si aggiorna*
(`it/reasons.html`) elenca ogni comune o file che non si è potuto leggere, raggruppati per chi deve agire: il
comune deve aprire ai programmi (da contattare), il comune deve correggere i link rotti, noi dobbiamo scrivere un
adattatore, oppure nessuno (un errore temporaneo).

Per aggiungere province: su GitHub, *Actions → Update → Run workflow*, con i loro codici ISTAT in
"province" (ad esempio `072` per Bari, oppure `073 074 075` per tre insieme). Quel giro censisce le province intere
e crea i loro comuni (provincia e regione dall'elenco ISTAT); da lì in poi l'aggiornamento li legge per primi,
perché non sono mai stati letti, giro dopo giro finché non sono letti tutti.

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
