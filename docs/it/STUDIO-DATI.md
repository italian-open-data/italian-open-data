# Quanti dati pubblici può dare un comune?

*Studio del 24 dicembre 2026, tappa 1b della [roadmap](ROADMAP.md). [English](../DATA-STUDY.md)*

## In breve

- **Obbligatori: 95, non 12.** Tanti sono gli obblighi distinti che contiamo nell'elenco ufficiale dell'ANAC per i piccoli
  comuni, quelli sotto i 15.000 abitanti: 9 su 10. I nostri 12 dati (A01–A12) sono una scelta fatta all'inizio, e ne
  coprono **20**.
- **Altri 36 sono la prossima tappa.** Stanno nelle stesse pagine che i lettori aprono già: per aggiungerli bastano poche
  righe di configurazione ciascuno, non un lettore nuovo.
- **13 riguardano gli appalti**: il posto giusto è la banca dati nazionale dell'ANAC, una per tutti i comuni, che però da
  qui oggi rifiuta i programmi.
- **26 restano fuori**: 11 contengono nomi di persone, 15 sono testi o contatti che non sono dati da riusare.
- **I facoltativi non hanno un numero.** La legge non ne fa un elenco: un comune può pubblicare tutto ciò che
  possiede e che non è riservato. Qui sotto ci sono quelli utili a un cittadino, con chi li tiene davvero.

| Gruppo | Obblighi | Che cosa ne facciamo |
|---|---|---|
| Già letti (A01–A12) | 20 | Nell'indice oggi |
| Nelle stesse pagine, non ancora letti | 36 | Prossime iterazioni |
| Appalti | 13 | Dalla banca dati nazionale, se si riesce a leggerla |
| Con nomi di persone | 11 | Fuori |
| Testi, contatti, casi rari | 15 | Fuori, per ora |
| **Totale** | **95** | |

## Da dove viene il numero 95

L'ANAC ha allegato all'aggiornamento 2024 del Piano nazionale anticorruzione un
[foglio Excel](https://www.anticorruzione.it/documents/91439/db5c2677-0603-61d2-d658-8b06ed3e0ff8) con "tutti gli obblighi
di pubblicazione applicabili ai comuni con meno di 5000 e 15.000 abitanti". Abbiamo contato le voci della colonna
"Denominazione del singolo obbligo", togliendo i titoli, una voce che riguarda solo le imprese pubbliche e "Dati ulteriori",
che è facoltativa. Il PIAO compare due volte, come nell'originale.

- È **un nostro conteggio**: chi contasse i singoli contenuti (curriculum, compenso, durata…) arriverebbe a circa 200.
- Molti obblighi valgono **solo se il caso esiste**: un comune senza società partecipate non ha niente da pubblicare.
- Per i comuni più grandi vale l'elenco generale del 2016
  ([delibera 1310, allegato 1](https://www.anticorruzione.it/en/-/determinazione-n.-1310-del-28/12/2016-rif.-1)), più
  lungo; le voci sui contratti sono state sostituite dalla delibera 264/2023.

## Che cosa recuperiamo oggi

Database del 23 dicembre: 7.893 comuni nell'indice, 3.072 con la sezione "Amministrazione trasparente" aperta da un nostro
lettore. Le percentuali sono su questi 3.072. Dato per dato e comune per comune, il risultato è già sul
[sito](https://italian-open-data.github.io/italian-open-data/).

| Dato | | Obblighi | Comuni in cui lo troviamo |
|---|---|---|---|
| A01 | Bilancio di previsione | 62 | 2.564 (83%) |
| A02 | Rendiconto di gestione | 63 | 2.505 (82%) |
| A03 | Dati sui pagamenti | 74 | 2.573 (84%) |
| A04 | Indicatore di tempestività dei pagamenti | 75 | 2.690 (88%) |
| A05 | Sovvenzioni e contributi (solo conteggi) | 61 | 2.424 (79%) |
| A06 | Dotazione organica e costo del personale | 16, 17 | 2.688 (88%) |
| A07 | Tassi di assenza | 20 | 2.324 (76%) |
| A08 | Beni immobili | 65 | 2.417 (79%) |
| A09 | Opere pubbliche (programma triennale) | * | 2.365 (77%) |
| A10 | Pianificazione del territorio | 79 | 2.368 (77%) |
| A11 | Informazioni ambientali | 80–87 | 1.797 (58%) |
| A12 | PIAO | 1, 89 | 2.214 (72%) |

\* Il programma triennale non è una voce dell'elenco per i piccoli comuni; era in quello generale del 2016.

755 comuni li hanno tutti e 12; 1.912 ne hanno almeno 10. **Il limite più grande non è quali dati cercare, ma quanti siti
si lasciano leggere:** gli altri 4.821 comuni hanno il sito chiuso ai programmi, irraggiungibile, o non ancora letto.

## Che cosa possiamo aggiungere: la prova

Abbiamo aggiunto 24 sezioni alla configurazione, in una copia di prova, e letto 120 comuni estratti a caso tra quelli in cui
oggi troviamo almeno 6 dati su 12 (escluse Halley e Volto, che da qui non interroghiamo). In 117 abbiamo trovato qualcosa: le percentuali sono su questi. Non è una stima per
tutta l'Italia: vale per i comuni che già leggiamo, con un margine di circa 9 punti in più o in meno.

| Dato | Obblighi | Trovato | con un file | con una tabella (Excel, CSV…) | Sezione vuota | Non trovata o non letta |
|---|---|---|---|---|---|---|
| Atti generali (statuto, regolamenti) | 1 | **97%** | 89% | 9% | 1% | 4% |
| Piano degli indicatori di bilancio | 1 | **92%** | 90% | 7% | 8% | 2% |
| Relazione annuale del responsabile anticorruzione | 1 | **89%** | 85% | 70% | 0% | 13% |
| Società partecipate ed enti controllati | 5 | **88%** | 83% | 14% | 6% | 8% |
| Criteri e modalità dei contributi | 1 | **86%** | 56% | 3% | 14% | 2% |
| Atti dell'OIV (attestazione degli obblighi) | 1 | **85%** | 83% | 10% | 3% | 14% |
| Contratti integrativi e loro costi | 2 | **85%** | 84% | 2% | 14% | 3% |
| Catalogo di dati e banche dati, accessibilità | 3 | **83%** | 64% | 9% | 16% | 3% |
| Relazioni dei revisori | 1 | **79%** | 77% | 1% | 14% | 9% |
| Rilievi della Corte dei conti | 1 | **78%** | 67% | 0% | 20% | 4% |
| Ammontare complessivo dei premi | 1 | **77%** | 70% | 15% | 23% | 2% |
| Relazione sulla performance | 1 | **73%** | 67% | 0% | 25% | 4% |
| Tipologie di procedimento | 1 | **72%** | 26% | 8% | 27% | 3% |
| Organigramma | 1 | **71%** | 26% | 1% | 13% | 18% |
| Canoni di locazione o affitto | 1 | **70%** | 56% | 11% | 26% | 5% |
| Interventi straordinari e di emergenza | 1 | **61%** | 41% | 3% | 38% | 3% |
| Costi contabilizzati dei servizi | 1 | **60%** | 53% | 6% | 39% | 3% |
| Registro degli accessi | 1 | **58%** | 43% | 10% | 21% | 23% |
| Carta dei servizi | 1 | **55%** | 29% | 0% | 40% | 7% |
| Bandi di concorso | 1 | **52%** | – | – | 32% | 17% |
| Personale non a tempo indeterminato | 2 | **52%** | 42% | 4% | 45% | 4% |
| Tempi, costi e indicatori delle opere | 1 | **23%** | 7% | 0% | 69% | 9% |
| Ammontare complessivo dei debiti | 1 | **16%** | 14% | 3% | 3% | 82% |

- **21 su 23 si trovano in almeno metà dei comuni.** Insieme queste 23 voci coprono 31 dei 36 obblighi.
- "Sezione vuota" non vuol dire per forza inadempienza: spesso il caso non esiste, o il dato è scritto nel testo della pagina.
- "Dati ulteriori", facoltativa, ha qualcosa nel 79% dei comuni: lì finiscono cose diverse (proventi delle multe, auto di
  servizio, PNRR), da distinguere con parole chiave.
- "Trovato" vuol dire che nella sezione c'è almeno una pubblicazione, non che sia aggiornata, completa o proprio quella
  giusta: non abbiamo aperto i file. Dei bandi di concorso, che possono contenere nomi, si sono tenuti solo i conteggi.
- **Il dato migliore è la relazione anticorruzione:** il 70% dei comuni la pubblica come tabella, quasi sempre in Excel.
- **I debiti verso i fornitori** hanno una sezione propria solo nel 16% dei comuni: per l'ANAC il loro posto è la
  sezione dell'indicatore di tempestività (A04), dove oggi li scartiamo. Va cambiata quella regola, non aggiunta una sezione.
- **Tempi e costi delle opere** (23%) è vuota in 7 comuni su 10: conviene provare prima la banca dati nazionale.
- **Quanto costa:** 24 sezioni in 120 comuni hanno chiesto 58 minuti e portato circa 90 link nuovi per comune. Su tutti i
  comuni che leggiamo sarebbero circa 280.000 link in più, oltre ai 450.000 di oggi. Il tempo dipende dai server condivisi
  dei fornitori, che leggiamo un comune alla volta.

### Un'altra strada: una fonte sola per tutti i comuni

Per diversi obblighi l'[articolo 9-bis](https://www.normattiva.it/uri-res/N2Ls?urn:nir:stato:decreto.legislativo:2013-03-14;33~art9bis)
e l'allegato B del d.lgs. 33/2013 dicono che i dati stanno in banche dati nazionali. Dove si aprono, coprono anche i
comuni che ci bloccano.

| Banca dati | Obblighi | Un programma può leggerla? (24 dicembre) |
|---|---|---|
| Conto annuale (SICO), Ragioneria dello Stato | Personale, costi, contratti integrativi | **Fatto** (C12): i dipendenti 2024 di 7.698 comuni. Un file ZIP di tabelle CSV l'anno; costi, assenze e contratti integrativi sono nello stesso file |
| BDAP / OpenBDAP, Ragioneria dello Stato | Bilanci, opere pubbliche | Pagina aperta; i dati sono da provare |
| Patrimonio della PA, Ministero dell'economia | Società partecipate, immobili | No, risponde 403 da qui |
| BDNCP, ANAC | Appalti | No, "Request Rejected" da qui |
| PerlaPA, Funzione pubblica | Consulenti, incarichi | Contiene nomi: fuori |

### Cruscotto Italia

[Cruscotto Italia](https://cruscotto-italia.dati.gov.it/), di AgID, ha una pagina per ogni comune che mette insieme i dati di una
ventina di enti nazionali (CC BY 4.0). Provato il 26 dicembre su due comuni il cui sito per noi è chiuso, Cerignola e Portici: ha
sette cose a cui non arrivavamo, e altre che non raccogliamo. **Ha esattamente i nostri 7.894 comuni, con gli stessi codici.**

Dal codice ISTAT ricaviamo l'indirizzo della pagina ([`catalog/portals.yaml`](../../catalog/portals.yaml)). **Una volta al mese apriamo
anche il file di ogni comune**, uno ogni due secondi, e teniamo solo quante cose ci sono e di quando
([ARCHIVIAZIONE.md](ARCHIVIAZIONE.md#portali-nazionali)). Il suo robots.txt e le sue regole d'uso lo permettono: il loro limite è molto
più alto, e per molti comuni chiedono di usare proprio questi file.

| Dato | Chi lo produce | Che cosa c'è |
|---|---|---|
| Pagamenti (A03), incassi e pagamenti (C03) | MEF, SIOPE | I totali per voce, senza i beneficiari |
| Immobili (A08) | MEF | Edifici e terreni degli enti pubblici |
| Opere pubbliche (A09) | MEF, BDAP | Costi e avanzamento |
| Contratti (C05) | ANAC | Anche i piccoli: i nostri sono solo sopra le soglie europee |
| Progetti PNRR (C06) | Italia Domani | Tutti: i nostri sono solo quelli digitali |
| Consumo di suolo (C09) | ISPRA | Quanto suolo è costruito |
| Farmacie (C10), scuole statali (C11), distributori (C13) | Ministeri della Salute, dell'Istruzione, delle Imprese | Dal 31 dicembre 2026. Abbiamo gli elenchi originali, ma sono file di tutta Italia: qui una persona trova quelli di un comune, sulla mappa |
| Colonnine di ricarica (C14) | GSE | Tutte le reti: le nostre sono due |
| Redditi (C15), incidenti stradali (C16), banda larga (C17), terremoti, frane e alluvioni (C18), ospedali (C19) | MEF; ACI e ISTAT; AGCOM; Protezione Civile e ISPRA; Ministero della Salute | Nuovi nel catalogo. Dal 26 dicembre redditi, zone sismiche, ospedali e banda larga vengono anche dalla fonte originale (più sotto) |

**La fonte è un dettaglio.** *Deciso il 27 dicembre 2026.* A chi usa il sito interessa che il dato ci sia e si legga. Quindi i riquadri, i
filtri, la pagina principale e le regioni li contano allo stesso modo chiunque li pubblichi, e non nominano mai la fonte; una fonte aggiunta
domani, o a mano, entra nei conti da sola (`Reading.Seen`). Quali siano le fonti lo dice solo la pagina del comune.

**Le regole.** Un dato può avere più fonti: ognuna ha la sua etichetta, e prima vengono quelle che apriamo noi. Quelle di Cruscotto Italia
sono viola, con il nome di chi produce i dati ("SIOPE 2026", "ANAC 130"). Contano fra i dati consultabili, non fra quelli che il comune
pubblica: non diciamo mai che lo faccia, e i punteggi non le vedono. Finché il suo file non è letto, ospedali e colonnine mostrano "?",
perché non sono dappertutto; farmacie, scuole e distributori no, perché i nostri elenchi dicono già se ce ne sono. Alcuni argomenti hanno un file loro, che una pagina o un gioco possono leggere direttamente (`json`); contratti
e opere sono solo nel file generale. A quello il sito non porta, perché nomina persone (il registro del terzo settore), e di quella parte
non teniamo niente. Una volta a settimana `iod portals` controlla che la pagina e i file ci siano ancora.

## Obbligatori, ma fuori da "Amministrazione trasparente"

| Dato | Chi è obbligato | Nel catalogo |
|---|---|---|
| Calendario e orari della raccolta rifiuti, centri di raccolta, percentuale di differenziata, regole della TARI | Il gestore del servizio; il comune, quando gestisce in proprio il servizio o la tariffa ([ARERA, delibera 444/2019, art. 3](https://www.arera.it/allegati/docs/19/444-19titr.pdf)) | B03 |
| Relazione annuale sui proventi delle multe | Ogni ente locale: sul proprio sito entro 30 giorni dall'invio ai ministeri ([Codice della strada, art. 142 c. 12-quater](https://www.normattiva.it/uri-res/N2Ls?urn:nir:stato:decreto.legislativo:1992-04-30;285~art142)) | Nuovo |
| Strade e numeri civici (ANNCSU) | Il comune aggiorna l'archivio nazionale, non il proprio sito | Nuovo |

Quindi B03 non è facoltativo, come il catalogo lascia pensare: è un obbligo, ma non sta nello stesso posto in ogni comune.

## Facoltativi: quelli utili, e chi li tiene

Quasi sempre conviene la fonte nazionale: si apre una volta e copre tutti i comuni, anche chi ha il sito chiuso.

| Dato | Chi lo tiene | Un programma può leggerlo? (24 dicembre) |
|---|---|---|
| Orari degli autobus (B01) | Aziende, regioni | **Fatto**: 2.224 comuni |
| Farmacie (C10) | Ministero della salute | **Fatto**: 7.148 comuni |
| Scuole (C11) | Ministero dell'istruzione | **Fatto**: 6.885 comuni |
| Rifiuti urbani e differenziata (C04) | ISPRA | **Fatto**: tutti i 7.893 comuni, e i costi in 6.876 |
| Risultati elettorali (C08) | Ministero dell'interno | **Fatto**: i voti nazionali di tutti i comuni, le ultime comunali di 6.932 |
| Popolazione (C01) | ISTAT | **Fatto**: abitanti, nati, morti e trasferimenti di tutti i 7.894 comuni |
| Dipendenti del comune (C12) | Ragioneria dello Stato | **Fatto**: 7.698 comuni |
| Colonnine di ricarica (C14) | Piattaforma unica nazionale (PUN) | No: una mappa e una lista per le persone, niente da scaricare. **Fatto il 26 dicembre** per le reti che le pubblicano, vedi sotto |
| Consumo di suolo (C09) | ISPRA | Una [tabella ufficiale](https://www.isprambiente.gov.it/it/attivita/suolo-e-territorio/suolo/il-consumo-di-suolo/i-dati-sul-consumo-di-suolo) di tutti i comuni, ma il sito che la ospita (snpambiente.it) chiude la nostra connessione |
| Bilanci (C02), incassi e pagamenti (C03) | Ragioneria generale dello Stato (OpenBDAP) | In manutenzione: da riprovare a gennaio, con tempi e costi delle opere. siope.it risponde 503 |
| Frane e alluvioni | ISPRA (IdroGEO) | No: il robots.txt vieta i dati |
| Luoghi della cultura | Ministero della cultura | No: il robots.txt vieta quasi tutto |
| Distributori di carburante e prezzi (C13) | Ministero delle imprese, [dati aperti](https://www.mimit.gov.it/it/open-data/elenco-dataset/carburanti-prezzi-praticati-e-anagrafica-degli-impianti) | **Fatto**: 24.029 distributori in 5.338 comuni, aggiornati ogni giorno |
| Redditi (C15) | MEF, [Dipartimento delle Finanze](https://www1.finanze.gov.it/finanze/analisi_stat/public/index.php?opendata=yes) (CC BY 3.0) | **Fatto**: tutti i 7.894 comuni, redditi del 2024. Un file di 1 MB l'anno |
| Zone sismiche (C18) | [Protezione Civile](https://rischi.protezionecivile.gov.it/it/sismico/attivita/classificazione-sismica/) (CC BY 4.0) | **Fatto**: tutti i 7.894 comuni, a maggio 2025. Frane e alluvioni restano dietro Cruscotto Italia: il sito di ISPRA che le ha non risponde ai nostri programmi |
| Ospedali (C19) | Ministero della Salute, posti letto per stabilimento (IODL 2.0) | **Fatto**: 1.272 sedi in 736 comuni, al 1° gennaio 2023, l'ultimo anno pubblicato |
| Banda larga (C17) | AGCOM, [reportistica della copertura](https://geo.agcom.it/reportistica/) (dati aperti, licenza non indicata) | **Letto in una prova fuori da GitHub** (tutti i 7.894 comuni, al 30 settembre 2026; un file di 1 MB a trimestre), **non ancora dall'aggiornamento**: il 26, 27 e 29 dicembre GitHub ha ricevuto una pagina web di 7.058 byte al posto del file, probabilmente perché i suoi server sono trattati in modo diverso. Non lo aggiriamo: l'aggiornamento riprova da solo, e intanto il dato si raggiunge tramite Cruscotto Italia |
| Incidenti stradali (C16) | ISTAT, il suo [servizio dati](https://esploradati.istat.it/databrowser/) | Solo attraverso Cruscotto Italia: il servizio di ISTAT ci chiude la connessione, la pagina di ACI rifiuta i programmi e il portale del Ministero dei Trasporti è fuori servizio (26 dicembre) |
| Progetti digitali del PNRR (C06) | Dipartimento per la trasformazione digitale, [PA digitale 2026](https://padigitale2026.gov.it/open-data) | **Fatto**: 59.020 progetti in 7.891 comuni, aggiornati ogni giorno |
| Altri progetti finanziati (C06) | OpenCoesione, Italia Domani; OpenCUP | No: rispondono 403 da qui; OpenCUP chiude la connessione |
| Contratti pubblici (C05) | ANAC; per i più grandi, la [gazzetta europea degli appalti](https://docs.ted.europa.eu/api/latest/search.html) (TED) | ANAC no. **TED fatto**, senza chiavi: 6.228 bandi ed esiti in un anno, in 1.189 comuni. Solo i contratti sopra le soglie europee |
| Strade e numeri civici | Agenzia delle entrate (ANNCSU) | No, risponde 403 da qui |
| Strutture (B04), eventi (B07) | Ogni comune | **Costruito il 25 dicembre** (`iod services`): li indica la pagina iniziale, vedi sotto |
| ZTL (B05) e mercati (B09) | Ministero dei trasporti; Regione Lombardia | **Fatti il 25 dicembre**: 571 comuni con le telecamere in tutta Italia; 1.425 mercati in 1.000 comuni della Lombardia. Vedi sotto |
| Wi-Fi (B08) | Regione Friuli-Venezia Giulia | **Fatto il 25 dicembre** per quella regione: 749 punti in 179 comuni su 215, di cui 332 funzionanti. Nessuna fonte nazionale che risponda, vedi sotto |
| Parcheggi (B05) | Ogni comune, a modo suo | **Fatto il 26 dicembre** per 17 comuni della provincia di Bolzano, con i posti liberi in tempo reale; altrove nessuna fonte, vedi sotto |
| Defibrillatori (B06) | Il 118 di ogni regione | **Fatto il 25 dicembre** per la provincia di Bolzano, in 102 comuni su 116; aperti in pochi altri posti, vedi sotto |
| Autobus in tempo reale (B02) | Aziende di trasporto | **Fatto il 26 dicembre**: dove chiederli, in 441 comuni, vedi sotto |

"403 da qui" vuol dire che il sito rifiuta questo ambiente: i server di GitHub potrebbero avere un'altra risposta. Non
aggiriamo nessun rifiuto.

### Defibrillatori: le regioni li hanno tutti, quasi nessuna li apre

Chi ha un defibrillatore deve comunicarlo al 118 della zona
([legge 116/2021, art. 6](https://www.normattiva.it/uri-res/N2Ls?urn:nir:stato:legge:2021-08-04;116)), quindi ogni regione dovrebbe avere l'elenco.
La legge non dice che va pubblicato. Che cosa trova un programma (25 dicembre 2026, primo sguardo):

| Dove | Che cosa c'è | Un programma può leggerlo? |
|---|---|---|
| Provincia di Bolzano | [Dati aperti](https://data.civis.bz.it/dataset/collocazione-defibrillatori) della protezione civile: 381, di cui 284 raggiungibili a ogni ora | **Fatto**: 102 comuni su 116 |
| Emilia-Romagna | [Registro regionale](https://opendata.comune.bologna.it/explore/dataset/progetto-dae/), CC BY 4.0, sul portale di Bologna | No: il robots.txt vieta l'API e i download. Solo la parte di [Ferrara](https://dati.comune.fe.it/dataset/dae) è aperta altrove: 280 |
| Trento e 5 comuni pugliesi (Lecce, Martina Franca, Crispiano, Palagianello, Specchia) | Un elenco ciascuno | **Sì** |
| Lombardia | [Una mappa per le persone](https://www.areu.lombardia.it/web/home/mappa-dae-lombardia); come dati solo Desio (2017) e Lissone (2018) | Non come dati |
| Sardegna | [Una ricerca per le persone](https://registrodae.areus.sardegna.it/) | Non come dati |
| Lazio | Il registro è dietro un accesso riservato | No |
| Friuli-Venezia Giulia | Nulla nel portale dei dati aperti | No |
| Calabria, Liguria, Basilicata, Piemonte, Umbria, Marche, Abruzzo, Sicilia | Portale in manutenzione, in errore o che non risponde da qui | Da riprovare |
| Valle d'Aosta, Veneto, Toscana, Campania, Molise | Non ancora trovato | Da cercare |

Il lettore di Bolzano è fatto; gli altri elenchi aperti coprono pochi comuni. La strada è una lettera, non il codice: chiedere a Emilia-Romagna e
Bologna di far entrare i programmi (i dati sono già aperti) e alle altre regioni di pubblicare l'elenco che la legge fa loro tenere.
Terremmo solo quanti ce ne sono in ogni comune e il link: negli elenchi ci sono anche numeri di telefono.

### Strutture ed eventi: la pagina iniziale dice già dove sono

I siti rifatti con i fondi del PNRR seguono un solo modello, con *Vivere il Comune*, *Luoghi* ed *Eventi*. Il 25 dicembre abbiamo aperto la pagina
iniziale di 60 comuni presi a caso tra quelli che si aprono (senza Halley e pochi altri): hanno risposto in 47.

| Link nella pagina iniziale | Comuni su 47 | Che cosa c'è dietro |
|---|---|---|
| Uffici | 43 | non aperto |
| Eventi | 41 | 26 aperti: qualcosa in circa metà; gli altri sono vuoti, o riempiti da uno script che un programma non esegue |
| Luoghi | 38 | 25 aperti: qualcosa in 24 |
| Argomenti «Parcheggi», «Mercato», «ZTL» | da 2 a 5 | troppo pochi |

Le pagine iniziali che si aprono sono circa 5.800, quindi *Luoghi* dovrebbe arrivare a oltre 4.000 comuni. **Il censimento apre comunque quella pagina:** il link non costa
richieste, e vedere se la pagina è vuota ne costa una o due al mese. Da tenere: l'indirizzo e quanti luoghi sono elencati, mai l'elenco. Un link a una pagina vuota
non conta come trovato. Per gli uffici c'è anche un [file giornaliero di IndicePA](https://indicepa.gov.it/ipa-dati/dataset/unita-organizzative) (CC BY 4.0) per tutta Italia; contiene anche nomi di
persone, quindi se ne potrebbero tenere solo i conteggi.

**Costruito il 25 dicembre 2026** come passo a sé dell'aggiornamento (`iod services`, [ARCHIVIAZIONE.md](ARCHIVIAZIONE.md#luoghi-ed-eventi)) e non dentro il censimento, che ci
avrebbe messo un mese a passare ovunque. La prima volta la pagina iniziale si apre una volta in più, poi solo se un link manca o non funziona. Prova nelle province di
Forlì-Cesena, Bari e Vercelli: su 94 comuni letti, luoghi in 81 ed eventi in 34 (in 44 la pagina è vuota, in 7 un programma non capisce che cosa contiene, 7 siti vogliono
una password).

### ZTL, mercati, Wi-Fi, parcheggi: due fonti buone, una parziale, una no

Provato il 25 dicembre 2026, solo fonti ufficiali e solo dove il robots.txt lo permette.

| Dato | Fonte | Che cosa c'è | Conviene? |
|---|---|---|---|
| ZTL | [Ministero dei trasporti](https://www.mit.gov.it/normativa/autorizzazioni-per-le-zone-traffico-limitato-ztl-ai-comuni), un PDF di una riga per comune, nuovo ogni anno a gennaio | 571 comuni autorizzati a controllare la ZTL con le telecamere (27 gennaio 2026; uno è scritto due volte). È compilato a mano: 16 nomi e qualche provincia sono sbagliati, e li correggiamo | **Fatto**: tutta Italia, 40 KB |
| Mercati | [Regione Lombardia](https://www.dati.lombardia.it/d/68zx-njaw), dati aperti (CC0), aggiornati il 22 dicembre 2026 | 1.425 mercati in 1.000 comuni su 1.501: 971 con giorno e orari, 454 solo con il luogo | **Fatto**, dicendo che è solo la Lombardia |
| Mercati | Emilia-Romagna | Solo un rapporto con i totali; la ricerca per le persone è vietata ai programmi | No |
| Mercati | [Veneto](https://www.regione.veneto.it/web/attivita-produttive/al-dettaglio-su-aree-pubbliche) | Un calendario in PDF ogni anno: il robots.txt vieta i documenti | No |
| Wi-Fi | [Friuli-Venezia Giulia](https://www.dati.friuliveneziagiulia.it/d/53ur-f9mj), dati aperti (IODL 2.0) | 749 punti in 179 comuni su 215, aggiornati ogni notte: 332 funzionano, 232 hanno problemi, di 185 la Regione non conosce lo stato | **Fatto**, dicendo che è solo quella regione |
| Wi-Fi | Provincia di Trento, Provincia di Bolzano | 254 punti fermi al 2016; 22 punti | No |
| Wi-Fi | [Piazza Wifi Italia](https://wifi.italia.it), Umbria | Avrebbero dati aperti, ma chiudono la nostra connessione | Da riprovare |
| Wi-Fi | [WiFi4EU](https://digital-strategy.ec.europa.eu/en/library/wifi4eu-networks-maps), Commissione europea | Mappe in PDF del 2022, con dei puntini | No |
| Parcheggi | Portali aperti: Lombardia, Trento, Lecce | Un elenco per comune, 50 circa in Lombardia, quasi tutti fermi al 2021 | No |
| Parcheggi | [Open Data Hub](https://databrowser.opendatahub.com/dataset/table/mobility/v2/flat/ParkingStation) dell'Alto Adige (CC0) | 74 aree in 17 comuni dicono i posti liberi, adesso. Lasciate fuori: quelle mute da più di una settimana (Trento e Rovereto sono fermi al 2023), i posti per abbonati, un bagno pubblico | **Fatto**: dove chiederli, mai quanti posti |
| Colonnine di ricarica | Lo stesso Open Data Hub: Neogy e Route220 (CC0) | 866 stazioni in 291 comuni dicono le prese libere, adesso, per la maggior parte in Trentino-Alto Adige. Lasciate fuori: quelle mute da più di una settimana e un elenco senza stato, in cui ogni presa è una riga | **Fatto**: un dato nuovo (C14); dove chiedere, mai quante prese sono libere. La piattaforma nazionale (PUN) ha tutte le colonnine, ma solo su una mappa |

Essere nell'elenco delle ZTL vuol dire poter usare le telecamere: un comune che non c'è può avere una ZTL controllata dai vigili. Un comune fuori dalla
Lombardia non ha «nessun mercato»: non lo sappiamo. Il sito dice tutte e due le cose. Si tiene quanti ce ne sono e il link, non gli elenchi.

### Autobus in tempo reale: Alto Adige, Toscana, Roma, Bari e forse Torino

Provati il 26 dicembre 2026, una mattina di festa. L'orario che va insieme a ognuno dice quali comuni serve.

| Chi pubblica | Che cosa pubblica | Comuni | Risposta | Una pagina web può leggerli |
|---|---|---|---|---|
| [STA, Alto Adige](https://gtfs.api.opendatahub.com/v1/dataset) | JSON: posizioni, ritardi, avvisi; CC0 | 126, di cui 10 fuori provincia | 223 bus, di 90 secondi prima | **Sì** |
| [Regione Toscana](https://dati.toscana.it/dataset/rt-oraritr) (Autolinee Toscane) | GTFS-RT: posizioni, ritardi, avvisi; CC BY | 300 | 266 bus, di 4 minuti prima | No |
| [Roma Servizi per la Mobilità](https://romamobilita.it/sistemi-e-tecnologie/open-data/) | GTFS-RT: posizioni, ritardi, avvisi; licenza non trovata | 11 | 776 bus, di 15 secondi prima | No |
| [AMTAB Bari](https://www.amtab.it/it/openmobilitydata) | JSON: posizioni, ritardi; licenza non trovata | 4 | 42 bus, di 26 secondi prima | No |
| [GTT Torino](https://aperto.comune.torino.it/dataset/feed-gtfs-real-time-trasporti-gtt) | GTFS-RT; segnato non commerciale | 276 | Nessuna da qui: proveranno i server di GitHub | ? |

**Fatto**: 441 comuni, 717 se Torino risponde. L'indice conserva l'indirizzo, la licenza, il formato, se risponde, quanto era fresca e
quanto piena l'ultima risposta; **mai un autobus, una corsa o una posizione**: chi li vuole li chiede all'indirizzo
([ARCHIVIAZIONE.md](ARCHIVIAZIONE.md#dati-in-tempo-reale-degli-autobus)). Niente per Bologna (un servizio che risponde fermata per fermata),
Milano, Genova, Palermo e Trento; Cagliari rifiuta i programmi. L'Alto Adige ha portato anche il suo orario: da 6 comuni a tutti i 116.

## Ordine proposto

*Il piano che ne è uscito, con quello che deve cambiare prima, è il traguardo 1c della [roadmap](ROADMAP.md).*

1. **I dati con numeri, nelle pagine già aperte:** relazione anticorruzione, indicatori di bilancio, società partecipate,
   premi, canoni di locazione, costi dei servizi, debiti verso i fornitori. Solo configurazione.
2. **Documenti di controllo e servizi:** relazioni dei revisori, rilievi della Corte dei conti,
   carta dei servizi, procedimenti, statuto e regolamenti. Anche qui
   configurazione, ma sono i gruppi con più link.
3. **Fonti nazionali aperte:** farmacie, scuole, rifiuti, elezioni, popolazione, conto annuale. Un lettore per fonte, poi
   tutti i 7.893 comuni.
4. **Bandi di concorso e proventi delle multe:** utili, ma chiedono regole per tenere fuori nomi e graduatorie.
5. **Calendario dei rifiuti (B03):** il più utile ai cittadini e il più difficile, perché non c'è un posto unico.
   *Studiato il 28 dicembre 2026* ([risultati](../../studies/waste-calendar/README.md), in inglese): 37 comuni su 100 ne hanno uno sul loro sito, 46 con i
   gestori; è un PDF o un'immagine, mai una tabella, quindi il sito può solo dare il link, con l'anno.
   *Costruito lo stesso giorno* per 17 gestori, 728 comuni: sezione `calendars` di `catalog/national-sources.yaml`; e sui siti dei comuni, con
   `iod services` ([ARCHIVIAZIONE.md](ARCHIVIAZIONE.md#luoghi-ed-eventi)).
   *Studiati il 2 gennaio 2027* ([risultati](../../studies/waste-places/README.md), in inglese): il centro di raccolta, per 24 comuni su 100, e gli
   ingombranti, 18 su 100, quasi sempre "su richiesta".

Ogni passo entra nell'aggiornamento che gira già. Il costo da tenere d'occhio è il tempo: più sezioni vuol dire più pagine
per ogni comune, quindi i passi 1 e 2 vanno aggiunti a gruppi, misurando il giro.

## I 95 obblighi

Il numero è il nostro, nell'ordine dell'elenco ANAC.

- **Già letti (20):** Piano integrato di attività e organizzazione (PIAO) (1); Conto annuale del personale (16); Costo del personale a tempo indeterminato (17); Tassi di assenza (20); Atti di concessione dei contributi (61); Bilancio preventivo (62); Bilancio consuntivo (63); Patrimonio immobiliare (65); Dati sui pagamenti (74); Indicatore di tempestività dei pagamenti (75); Pianificazione e governo del territorio (79); Informazioni ambientali (80); Stato dell'ambiente (81); Fattori inquinanti (82); Misure che incidono sull'ambiente (83); Misure a protezione dell'ambiente (84); Relazioni sulla legislazione ambientale (85); Stato della salute e della sicurezza umana (86); Relazione del Ministero sull'ambiente (87); PIAO, sezione anticorruzione (89).
- **Prossime iterazioni (36):** Statuti e norme regionali (5); Organigramma (11); Personale non a tempo indeterminato (18); Costo del personale non a tempo indeterminato (19); Contratti integrativi (23); Costi dei contratti integrativi (24); Bandi di concorso (26); Sistema di valutazione della performance (27); Piano della performance / PEG (28); Relazione sulla performance (29); Ammontare complessivo dei premi (30); Distribuzione dei premi (aggregata) (31); Enti pubblici vigilati (32); Società partecipate (33); Provvedimenti sulle società partecipate (34); Enti di diritto privato controllati (35); Rappresentazione grafica dei rapporti con gli enti (36); Tipologie di procedimento (37); Criteri e modalità dei contributi (60); Piano degli indicatori di bilancio (64); Canoni di locazione o affitto (66); Atti dell'OIV (attestazione degli obblighi) (67); Relazioni dei revisori (68); Rilievi della Corte dei conti (69); Carta dei servizi (70); Costi contabilizzati dei servizi (72); Soddisfazione sui servizi in rete (73); Ammontare complessivo dei debiti (76); Pagamenti informatici (pagoPA) (77); Tempi, costi e indicatori delle opere (78); Interventi straordinari e di emergenza (88); Relazione annuale del responsabile anticorruzione (91); Registro degli accessi (96); Catalogo di dati e banche dati (97); Regolamenti sul riuso dei dati (98); Obiettivi di accessibilità (99).
- **Appalti (13):** Automatizzazione delle procedure (42); Interesse a completare opere incompiute (43); Mancata redazione della programmazione (44); Sistema di qualificazione (45); Progetti di investimento pubblico (con CUP) (47); Dibattito pubblico (50); Documenti di gara (51); Pari opportunità, fase di affidamento (53); Affidamento dei servizi pubblici locali (54); Pari opportunità, fase esecutiva (56); Sponsorizzazioni (57); Somma urgenza e protezione civile (58); Finanza di progetto (59).
- **Con nomi di persone (11):** Titolari di incarichi politici (9); Cessati dall'incarico politico (10); Consulenti e collaboratori (12); Segretario comunale e incarichi dirigenziali (13); Dirigenti cessati (14); Posizioni organizzative (15); Incarichi autorizzati ai dipendenti (21); Componenti dell'OIV o nucleo di valutazione (25); Commissioni giudicatrici (con CV) (52); Collegio consultivo tecnico (con CV) (55); Responsabile anticorruzione (nome) (90).
- **Testi, contatti, casi rari (15):** Riferimenti normativi (2); Atti amministrativi generali (3); Documenti di programmazione strategica (4); Codice disciplinare e di condotta (6); Scadenzario degli obblighi amministrativi (7); Organi di indirizzo e loro competenze (8); Contrattazione collettiva (rinvio ai contratti nazionali) (22); Recapiti per le dichiarazioni sostitutive (38); Provvedimenti degli organi politici (accordi) (39); Provvedimenti dei dirigenti (accordi) (40); Class action (71); Provvedimenti dell'ANAC (92); Accertamento delle violazioni (93); Accesso civico semplice (contatti) (94); Accesso civico generalizzato (contatti) (95).

Tra i 36, alcuni documenti possono contenere nomi (bandi di concorso, personale non a tempo indeterminato, rappresentanti
nelle società): prima di aggiungerli si decide che cosa tenere, come per i contributi, dove restano solo i conteggi.
