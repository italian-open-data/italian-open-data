# Punti aperti

> Versione originale in inglese: [docs/OPEN-POINTS.md](../OPEN-POINTS.md).

Questioni e lavori messi da parte, da chiudere più avanti in una sessione dedicata. Ogni punto dice
perché è aperto e cosa lo chiuderebbe. Un punto si chiude spostandolo in *Chiusi* con la data e
l'esito.

## Accesso

| # | Punto | Perché è aperto | Cosa lo chiuderebbe |
|---|---|---|---|
| 1 | **Leggere i comuni su Halley** (34 in provincia di Foggia, il gruppo più grande) | I portali trasparenza Halley (`*.halleyweb.it`, `www.halleyweb.com`, `egov.hseweb.it`) chiudono le connessioni dagli indirizzi cloud; i siti ospitati da Halley vietano nel `robots.txt` i bot non elencati; il portale di Lesina (`halleyegov.it`) fa lo stesso. Non aggiriamo nessuno dei due blocchi, né da un'altra rete né tramite copie. | Halley o i comuni ammettono `ItalianOpenDataBot` (bozza di richiesta: [outreach/halley-access-request.it.md](../outreach/halley-access-request.it.md)), oppure un export ufficiale in sola lettura. Poi: studiare il portale e scrivere l'adattatore. |
| 2 | **Siti irraggiungibili dal cloud** (12 in provincia di Foggia; a Bari, di più) | Alcuni sono Halley, altri no; da qui non si distingue un blocco da un guasto. Dal metodo v0.2 i loro dati valgono 0 finché un programma non riesce a leggerli. Alcuni bloccano solo gli indirizzi dei data center: Deliceto (sito e portale Traspare) risponde HTTP 403 ai server di GitHub dal 2026-12-17, mentre da altre reti si legge. Turi, Cellamare, Acquaviva e Gioia del Colle il 2026-12-17 hanno mostrato a GitHub una pagina anti-bot. Alcuni portali rifiutano qualsiasi programma, robots.txt compreso, e ora il censimento li riconosce per nome (dall'indirizzo, dalla pagina o dal DNS): OpenWeb di Soluzioni PA (403 "The request is blocked": Giovinazzo, Modugno, Acquaviva), ComuneWeb (connessione interrotta: Ruvo di Puglia, Mola di Bari), siti OpenCity dietro Bunny Shield (una verifica in JavaScript: Molfetta, Noci, Casamassima). | Per Halley, la stessa richiesta del punto 1; per gli altri, chiedere al comune e al suo fornitore. |
| 4 | **API SOAP di Parsec** | Espone operazioni di scrittura senza autenticazione. Non la usiamo mai. | Segnalarla in privato a Parsec. |
| 16 | **Portali Akropolis** (`*.akropolis.cloud`; Capurso, in provincia di Bari) | La pagina `/fo/` è un'applicazione Angular che legge tutto da un'API (`/bo/api/v1/groups`, `/bo/api/v1/parameters` …); il robots.txt non esiste (rimanda alla pagina). L'API risponde 401 a una richiesta semplice; la pagina pubblica manda un'intestazione fissa, `Authorization: Basic DEPRECATED`, scritta nel suo stesso codice e uguale per ogni visitatore. Non è stato deciso se un programma possa mandarla a sua volta: la sessione che ha studiato il portale si è rifiutata di inviare un'intestazione di autorizzazione, e noi non aggiriamo i controlli di accesso. | Decidere se quell'intestazione è un controllo di accesso; oppure chiedere ad Akropolis (o a Capurso) se `ItalianOpenDataBot` può leggere l'API, o un export pubblico. Poi scrivere l'adattatore. |

## Copertura e qualità

| # | Punto | Perché è aperto | Cosa lo chiuderebbe |
|---|---|---|---|
| 5 | **28 schede di categoria A da censire a mano** (dicembre 2026) | Gli adattatori non le hanno trovate (nessuna sezione corrispondente, o nessun periodo nei titoli e nei file). | Una sessione di censimento, comune per comune; la pagina delle classifiche elenca cosa manca. |
| 6 | **Foggia: A12 (PIAO) non trovato dall'adattatore** | Foggia lo pubblica nella sezione del piano della performance. | Insegnare quell'alternativa al localizzatore delle sezioni, o lasciarlo alla scheda verificata a mano. |
| 7 | **Categoria C (C01–C09)** | Dati pubblicati da altri enti; la fonte è nota (Cruscotto Italia) ma non collegata. | Un lettore per Cruscotto Italia. |
| 14 | **Stornara tra due portali** | La home page ora porta a un nuovo portale trasparenza Maggioli JCityGov, ancora vuoto ("0 risultati"); le pubblicazioni sono su quello vecchio. Le schede censite a mano restano; la ricerca automatica non trova nulla di nuovo. | Ricontrollare tra qualche mese; quando il nuovo portale si riempie, rifare la ricerca per Stornara. |

## Progetto

| # | Punto | Perché è aperto | Cosa lo chiuderebbe |
|---|---|---|---|
| 9 | **Licenza del codice** | MIT è provvisoria; l'alternativa è EUPL-1.2, pensata per il software pubblico. | Una decisione dei maintainer. |
| 10 | **Guida per contribuire con l'AI** | Concordata come passo successivo: AGENTS.md / CLAUDE.md, una casella nel modello di pull request, un modulo di issue "Segnala un dataset". | Scriverla. |
| 11 | **Chi ha verificato una scheda** | `verified_by` dovrebbe riportare l'handle GitHub di chi l'ha controllata. | Concordare l'handle da usare. |
| 12 | **Revisione del catalogo v0.1** | Le voci A, B e C sono state scritte prima del censimento; il censimento ha mostrato dove i comuni le pubblicano. | Rivedere le voci alla luce del censimento. |

## Chiusi

| Data | Punto | Esito |
|---|---|---|
| 2026-12-16 | Organizzazione GitHub | Creata: `italian-open-data`. |
| 2026-12-16 | Nome | "Italian Open Data", per ora. |
| 2026-12-17 | 13 · Punteggio dei link vietati dal robots.txt | Deciso: ciò che un programma non può leggere conta come non pubblicato, 0 punti (metodo v0.2). Lo stesso vale per interi siti chiusi ai client automatici. Le schede Siscom ora vengono applicate. |
| 2026-12-17 | 15 · Rileggere i comuni chiusi | Fatto: `discover.yml` lancia censimento, ricerca e applicazione ogni mese su ogni provincia indicizzata; le nuove edizioni entrano da sole, e le letture che trovano meno vengono fermate per una persona. |
| 2026-12-17 | 3 · Cagnano Varano | Al censimento del 2026-12-17 la pagina anti-bot non c'era più: il suo portale Parsec è stato letto (8 dati su 12 trovati). |
| 2026-12-17 | 8 · Il controllo dei link che supera il suo tempo | Fatto: rotazione. Ogni notte controlla i link controllati da più tempo, ognuno almeno ogni 7 giorni, entro un budget di 2 ore; censimento e ricerca ruotano allo stesso modo (30 giorni). `daily.yml` sostituisce i giri settimanale e mensile. |
| 2026-12-17 | 8 · Frequenza dell'aggiornamento | Fatto: l'aggiornamento (`update.yml`) è sempre attivo. Parte ogni 2 ore e legge solo ciò che è dovuto: prima il mai letto, poi ciò che è vecchio (censimento e ricerca 30 giorni, link 7 giorni, ogni voce sparsa del ±15% così il lavoro si distribuisce sui giorni), poi gli errori dopo un'attesa che dipende dal motivo (1 ora che raddoppia per un server che non ha risposto; 6 ore che raddoppiano per una pagina anti-bot o un accesso negato; 1 giorno che raddoppia per un indirizzo inesistente). Un giro fermato dal suo tempo viene continuato subito dal successivo; un giro senza niente di dovuto non fa commit. Ogni errore ha un motivo e un rimedio (chiedere l'accesso, il comune deve correggere il sito, lavoro nostro, attendere), elencati nella pagina del sito *Perché non si aggiorna*; un sito che non risponde da 5 tentativi di fila passa a "chiedere l'accesso". |
| 2026-12-18 | Piattaforme di Calabria e Sicilia | Studiati i 219 comuni su una piattaforma sconosciuta. 47 erano Halley, servito dal server del comune o da Halley Sud e Immedia (ora riconosciuto dal link /zf/index.php/trasparenza). Nuove nel catalogo (v0.4): Asmenet AV2 (62 comuni; aperta ai programmi, pagine semplici: il prossimo adattatore), Tinn Vision TraspAmm (il robots.txt vieta ogni download), Italsoft Nuvola PA e Intradata (server che interrompono le connessioni dalle reti cloud), eTrasparenza (403 fuori dall'Italia), PA33/Enti33, ISWEB, ConTrasparenza, OnlinePA. Un comune su una piattaforma sconosciuta viene censito di nuovo appena il catalogo cambia. Ora il Crawl-delay del robots.txt viene rispettato (fino a 120 s). |
| 2026-12-18 | Adattatore Asmenet | Fatto: `asmenet-av2` è `available`. Provato su Calopezzati, Campana, Bonifati, Caloveto e Sant'Andrea Apostolo dello Jonio: da 5 a 8 dati su 12 trovati, tutti i 132 link funzionanti, punteggi da 18 a 38 (pubblicano, spesso edizioni vecchie). Numeri di atti come "n. 2099" non vengono più letti come anni. |
| 2026-12-18 | Lazio, Abruzzo e Sardegna | In coda per l'aggiornamento. Roma è in IndicePA come "Roma Capitale", non "Comune di Roma": ora viene tenuta. Le province sarde sono state riordinate dalla legge regionale 9/2023: IndicePA dà ai suoi comuni i nuovi codici 112–119, mentre l'elenco ISTAT ha ancora 090, 091, 092, 095 e 111; i nuovi codici sono collegati alle loro province (Sassari, Nord-Est Sardegna, Nuoro, Oristano, Ogliastra, Medio Campidano, Cagliari, Sulcis Iglesiente). Da rivedere quando l'ISTAT pubblicherà i nuovi codici. |
| 2026-12-19 | Il resto d'Italia | Le 64 province rimaste (dal Piemonte all'Umbria, 4.961 comuni) sono in coda. L'aggiornamento censisce province per al massimo 40 minuti a giro e lascia le altre in coda per il successivo, così il giro tiene il suo tempo per la ricerca, i link e il sito. IndicePA chiama cinque comuni senza "Comune di" ("Comune Alluvioni Piovera", "Montagna sulla strada del vino"…): ora vengono tenuti, compreso Presicce-Acquarica in Puglia. I nomi delle cartelle tengono le lettere accentate senza accento ("Nabrežina" → "nabrezina"), e una regione o provincia bilingue prende il nome italiano ("02-valle-d-aosta", "021-bolzano"). I sei comuni di Trieste interrompono le connessioni dalla nostra rete di prova: da controllare da quella di GitHub. Gli studi delle piattaforme delle nuove regioni sono rimandati alla fine. |
