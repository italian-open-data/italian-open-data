# Italian Open Data

**Un indice indipendente, costruito da cittadini, dei dati pubblici pubblicati dai comuni italiani:
cosa esiste, dove si trova, in che stato è e cosa manca.**

🇬🇧 [Read in English](README.md)

Gli enti pubblici pubblicano molti dati, ma sono sparsi su centinaia di siti, spesso in formati
che nessuno può riutilizzare, e nessuno tiene traccia di ciò che manca. Questo progetto tiene
quella traccia, in modo aperto:

- un **catalogo** dei dati che ogni comune dovrebbe pubblicare;
- per ogni comune, **una scheda per ogni dato**: dove si trova, quali edizioni esistono, in che formato;
- un **controllo automatico** di ogni link, ogni settimana (fino a un mese per ciò che resta uguale): funziona? il contenuto è cambiato? che
  formato ha davvero il file? è un PDF scansionato, o una pagina web al posto del file?
- per ogni comune, **che cosa manca e perché**, con le azioni concrete per rimediare;
- una **pagina pubblica di statistiche** con i dati aggregati, e tutti i dati grezzi come open data.

**Indicizziamo, non copiamo**: i dati restano alla loro fonte ufficiale. Conserviamo le
descrizioni, l'esito dei controlli e l'impronta digitale (hash) dei file.

<!-- iod:stats:start -->
## Gli ultimi numeri

*Aggiornati automaticamente dal giro di aggiornamento del 2026-12-28*

| | |
|---|---:|
| Comuni indicizzati | **7894** |
| Dataset censiti | **241669** su 505216 (47,8 %) |
| Pubblicati · Mancanti · Non applicabili · Chiusi ai robot | 78723 · 26027 · 2 · 136917 |
| Link controllati | 303307, funzionanti **79,9 %** |
| File leggibili da una macchina | **1,4 %** dei link funzionanti (CSV, JSON, XML, GTFS…) |
| Chiusi ai robot | **3243** su 7894: il sito o l'Amministrazione trasparente non è leggibile da un programma |

**Censimento delle piattaforme** (7894 comuni): piattaforma riconosciuta per 6403, il robots.txt vieta l'accesso automatico per 1591, sito irraggiungibile dal cloud per 1052 → [dettagli](survey/README.md)

📊 **[Apri la pagina delle statistiche](https://italian-open-data.github.io/italian-open-data/)**: grafici, storico e tutti i dati in formato aperto.

🏛️ **[Tutti i comuni](https://italian-open-data.github.io/italian-open-data/municipalities/)**, ognuno con la sua pagina: che cosa pubblica, che cosa manca e come rimediare.
<!-- iod:stats:end -->

## La sperimentazione

La provincia di Foggia, tutti i 61 comuni; **Foggia** (grande), **Cerignola** (medio) e
**Stornara** (piccolo) sono stati censiti prima a mano.
→ [Sfoglia i comuni](https://italian-open-data.github.io/italian-open-data/municipalities/)

## Come funziona

Un aggiornamento automatico sempre attivo su GitHub Actions, più una persona dove un programma non arriva:

```
OGNI ORA, solo ciò che è dovuto: prima il mai letto, poi ciò che è vecchio, poi gli errori dopo la loro attesa
  iod survey     ogni comune almeno ogni 30 giorni: che piattaforma, un programma può leggere il sito?
  iod discover   ogni comune con un adattatore almeno ogni 30 giorni: la sua "Amministrazione trasparente"
  iod apply      le nuove edizioni nelle schede; una lettura che trova meno viene fermata per una persona
  iod transit    ogni orario ufficiale degli autobus almeno ogni 7 giorni: quali comuni copre; gli indirizzi in tempo reale a ogni giro: se rispondono
  iod national   ogni elenco nazionale almeno ogni 7 giorni: abitanti, farmacie, scuole, dipendenti, rifiuti, voti, multe, progetti digitali, distributori, colonnine, grandi appalti, ZTL, mercati, Wi-Fi, defibrillatori, parcheggi, contribuenti, zona sismica, ospedali e banda larga di ogni comune, calendari dei rifiuti dei gestori
  iod services   le pagine di luoghi ed eventi e il calendario dei rifiuti di ogni comune almeno ogni 30 giorni: dove sono, quanto elencano
        │
        ▼
il database                           una scheda per dato, trovata dal programma; ciò che controllano le persone è in corrections/ e vince
        │
        ▼
  iod check      ogni link ogni 7 giorni, fino a 30 se resta uguale: funziona? è cambiato? che formato ha davvero?
  iod score · iod site
        │
        ▼
GitHub Releases (il database) · GitHub Pages (in italiano)
```

Una persona serve solo dove il programma si ferma: una piattaforma senza adattatore (scritto una
volta, legge tutti i comuni che la usano), un dato che l'adattatore non ha riconosciuto, e la
revisione delle schede proposte dal programma. Le schede riviste da una persona non vengono mai
riscritte da un programma.

Ogni passo ha un tempo massimo: finito quello non comincia niente di nuovo, e il giro avvia da sé il successivo,
che continua subito (la pianificazione, ogni ora, è la riserva: GitHub avvia in ritardo i giri pianificati, o li salta, quando è
carico). Un giro che non trova niente di dovuto finisce in un paio di minuti e non
pubblica niente. Così nessun giro si avvicina al limite di tempo di GitHub, per quanti comuni ci siano: ciò che è dovuto
viene letto appena lo è.

Un errore viene riprovato dopo un'attesa che dipende dal motivo: 1 ora per un server che non ha risposto
(raddoppia a ogni nuovo errore), 6 ore per una pagina anti-bot o un accesso negato, 1 giorno per un indirizzo
inesistente; il robots.txt viene riletto quando la voce invecchia. La pagina *Perché non si aggiorna*
(`reasons.html`) elenca ogni comune o file che non si è potuto leggere, raggruppati per chi deve agire: il
comune deve aprire ai programmi (da contattare), il comune deve correggere i link rotti, noi dobbiamo scrivere un
adattatore, oppure nessuno (un errore temporaneo).

Per aggiungere province: scrivere i loro codici ISTAT in [`survey/provinces-to-add.txt`](survey/provinces-to-add.txt),
uno per riga (il giro successivo li prende e toglie ciascuno una volta censito); oppure su GitHub, *Actions → Update →
Run workflow*, con i codici in
"province" (ad esempio `072` per Bari, oppure `073 074 075` per tre insieme). Quel giro censisce le province intere
e crea i loro comuni (provincia e regione dall'elenco ISTAT); da lì in poi l'aggiornamento li legge per primi,
perché non sono mai stati letti, giro dopo giro finché non sono letti tutti.

## Perché in inglese?

Il repository, i file YAML e il codice sono in inglese, per dare al progetto un'impronta
internazionale e permettere a chiunque di riusarlo o di contribuire. La documentazione principale è
tradotta in italiano nella cartella [`docs/it/`](docs/it/):

- [Roadmap](docs/it/ROADMAP.md): i traguardi, dalla raccolta dei dati al gioco e al portale
- [Dati in tempo reale](docs/it/TEMPO-REALE.md): autobus e parcheggi, quali ci sono e come recuperarli, per app, mappe e per il gioco
- [Quanti dati pubblici può dare un comune?](docs/it/STUDIO-DATI.md): i dati obbligatori e facoltativi, e quali possiamo aggiungere
- [Il file di un comune](docs/it/FILE-DEL-COMUNE.md): che cosa sappiamo di ogni dato, e perché non c'è quando non c'è
- [Archiviazione](docs/it/ARCHIVIAZIONE.md): come sono conservati i dati, un solo database SQLite per tutti. L'ultima versione [si può scaricare](https://github.com/italian-open-data/italian-open-data/releases/latest)
- [Piano d'azione](docs/it/PIANO.md)
- [Metodologia del punteggio](docs/it/METODOLOGIA.md)
- [Punti aperti](docs/it/PUNTI-APERTI.md): questioni messe da parte per più avanti
- [Come contribuire](docs/it/CONTRIBUIRE.md): per censire un dato bastano un browser e un file YAML

## Licenze

- Codice: [MIT](LICENSE)
- Catalogo, schede, osservazioni e punteggi: [CC BY 4.0](LICENSE-DATA)

I dati collegati da questo archivio appartengono a chi li pubblica e mantengono le loro licenze.

---

*Italian Open Data è un progetto civico e indipendente. Non è affiliato ad alcuna pubblica
amministrazione.*
