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
| 1c | Gli altri dati obbligatori: prima un sito più leggero, poi un gruppo alla volta | iniziato: il sito è pronto |
| 1d | Dati aggiornati nel minor tempo possibile: misurare e migliorare gli aggiornamenti | continuo, iniziato |
| 2 | Salvare i dati in modo che sia facile prenderli ed esplorarli | deciso, da costruire |
| 3 | La pagina GitHub: ogni dato leggibile subito, a ogni aggiornamento | in parte fatto |
| 4 | Il gioco: il comune come una città da gestire | idea |
| 5 | Il portale: i dati mostrati nel modo consueto | idea |
| 5b | Il sito in inglese, in un progetto a parte costruito dal database che pubblichiamo | pianificato, dopo i dati e le pagine |
| 6 | Il punteggio: un metodo nuovo, quando ci saranno i dati | messo da parte |
| — | Chiedere a fornitori e comuni di aprire quello che è chiuso | dopo 1 e 3 |
| — | Trasversale: API REST e infrastruttura | da decidere |

## 1. Raccogliere i dati, sempre

Una GitHub Action che non si ferma mai: censisce ogni comune, scopre i dati, controlla i link e salva quello
che è cambiato. Vanno bene dati con errori e mancanze, purché ogni mancanza dica perché.

- **Fatto:** tutta Italia (7.894 comuni), workflow ogni ora che si rilancia da solo, un motivo per ogni dato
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
   e il link ufficiale; «Autobus», tra i servizi locali, apre il file.
5. **Tempo reale dal 2026-12-26** (GTFS-Realtime): Alto Adige, Toscana, Roma, Bari, e Torino se risponde: 441 comuni. A ogni giro si interroga una volta
   ogni indirizzo, per dire se risponde e quanto è fresco; l'indice dà l'indirizzo e non conserva mai un autobus ([studio](STUDIO-DATI.md)).
   Mostrare gli autobus su una mappa tocca al portale, che interrogherebbe da sé gli indirizzi: oggi una pagina web può leggere solo l'Alto Adige, per gli altri serve un server.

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
- *Candidati nuovi, da verificare:* concorsi pubblici, servizi sanitari, qualità dell'aria,
  rischio di frane e alluvioni, luoghi della cultura.

**Studio fatto il 2026-12-24:** [Quanti dati pubblici può dare un comune?](STUDIO-DATI.md) In breve: 95 obblighi per i
piccoli comuni, di cui i nostri 12 dati ne coprono 20; altri 36 stanno nelle sezioni che i lettori aprono già, e una prova
su 120 comuni ne ha trovato la maggior parte; i facoltativi migliori vengono da fonti nazionali aperte. Che cosa
aggiungere, e in che ordine, è il traguardo 1c.

**Un solo ciclo per tutto.** Un nuovo tipo di dato entra nell'aggiornamento che gira già, con le stesse regole su che
cosa è scaduto. Cambia solo il punto di partenza: una fonte regionale o nazionale si apre una volta e i suoi dati si
assegnano a tutti i comuni che copre, invece di una volta per comune. Per ora questi dati non entrano nel punteggio
(traguardo 6).

- **Fatto quando:** di ogni comune si sa se un feed GTFS lo copre, e ogni candidato ha un sì, un no o un "non ora"
  con il suo motivo.

Da dove viene l'idea: *Scenario: il comune virtuale* in [VISIONE.md](VISIONE.md).

## 1c. Gli altri dati obbligatori: un piano prima di aggiungerli

*Aggiunto il 2026-12-24, dopo lo [studio](STUDIO-DATI.md). Il primo gruppo di dati è costruito.*

**Che cosa manca.** I 95 obblighi di legge non diventano 95 dati: molti sono pezzi dello stesso dato, e 39 restano fuori o
arrivano da una banca dati nazionale. Ne avevamo 12 e dal 2026-12-24 ne abbiamo 36, multe comprese. Mancano solo tempi e costi delle opere, perché la banca dati nazionale è chiusa per manutenzione: il traguardo è di **37 dati
obbligatori**, in sette temi, più i servizi locali.

| Tema | Abbiamo | Da aggiungere |
|---|---|---|
| Bilancio e pagamenti | Bilancio di previsione (A01), rendiconto (A02), pagamenti (A03), tempi di pagamento (A04), indicatori di bilancio (A13), costi dei servizi (A14), debiti verso i fornitori (A19), proventi delle multe (A36) | – |
| Contributi e servizi | Contributi (A05), carta dei servizi (A25), procedimenti (A26), criteri dei contributi (A27) | – |
| Personale | Dotazione e costi (A06), assenze (A07), premi (A15), contratti integrativi (A30), performance (A31), bandi di concorso (A32), personale a termine (A33); accanto, i dipendenti nel conto annuale dello Stato (C12) | – |
| Organizzazione | PIAO (A12), statuto e regolamenti (A28), organigramma (A29) | – |
| Patrimonio e società | Immobili (A08), canoni di locazione (A16), società partecipate (A17), altri enti controllati (A35) | – |
| Territorio e opere | Opere pubbliche (A09), urbanistica (A10), ambiente (A11), interventi di emergenza (A34) | Tempi e costi delle opere |
| Controlli | Relazione anticorruzione (A18), revisori (A20), Corte dei conti (A21), attestazione sulla trasparenza (A22), registro degli accessi (A23), accessibilità e catalogo dei dati (A24) | – |
| Abitanti e voto | Popolazione (C01), elezioni (C08) | – |
| Servizi locali | Autobus (B01), farmacie (C10), scuole (C11), dati sui rifiuti (C04) | Gli altri della categoria B; chi li tiene è nello studio |

A parte: gli appalti (banca dati nazionale).

**Tre cose si romperebbero aggiungendoli e basta.** Misure del 24 dicembre:

| | Oggi | Con i 23 dati nuovi | Limite |
|---|---|---|---|
| Sito | 606 MB in due lingue, per il 94% pagine dei comuni; 314 MB in italiano, 119 MB dopo il passo 1 | circa 950 MB in due lingue, 500 MB in italiano, 150 MB dopo il passo 1, e di più a ogni comune che si apre | 1 GB (GitHub Pages) |
| File da controllare ogni settimana | 135.000, circa 135 GB in tutto | circa 220.000 | il nostro tempo e i server dei fornitori |
| Lettura delle sezioni | 12 per comune | il fornitore più lento chiede circa 25 ore per un giro completo | 30 giorni per un giro: bastano |
| Database | 340 MB (58 MB compresso) | circa 550 MB | 2 GB per ogni file di una release |
| Icone per ogni comune | 21 | 44 | quello che una persona riesce a leggere |

Quindi prima il sito, poi i controlli; la lettura non è l'ostacolo. I numeri della seconda colonna sono stime ricavate dalla
prova su 120 comuni.

### Il piano

Ogni passo si misura prima di iniziare il successivo.

1. **Pagine più leggere.** *Fatto il 2026-12-24.* Il dettaglio dei dati (edizioni, file, esito di ogni link) era il 71% di una
   pagina comune, e per lo più era la cornice di 30 riquadri, spesso vuoti. Ora sta in un solo file JSON compresso per comune,
   `data/municipalities/<codice ISTAT>.json.gz`, che la pagina carica e mostra; nella pagina restano le icone, ognuna con il
   periodo dell'ultimo file e il link per aprirlo. Il sito è passato da 314 a 119 MB e mostra gli stessi dati; i dettagli di
   tutti i comuni occupano 14 MB. È anche il JSON per comune che mancava al traguardo 2, e quello che serve al gioco. Un
   controllo avvisa oltre i 600 MB e non pubblica un sito oltre gli 800 MB.
2. **Temi al posto delle icone.** *Fatto il 2026-12-24.* L'elenco dei comuni mostra una casella per tema, ognuna con quanti dei
   suoi dati si aprono ("3/4"), "–" quando non lo sappiamo; un clic mostra i nomi dei dati, con il link a ogni file. La pagina
   del comune, quella principale e le regioni hanno un riquadro per tema. Resta il filtro per singolo dato. Il tema è un campo
   del catalogo: un dato nuovo aggiunge una riga, mai un'icona. *Controlli* è comparso con il suo primo dato, nel passo 4. Gli indirizzi dei file, che l'elenco caricava tutti insieme (9,6 MB), ora arrivano un comune alla volta: il sito è
   passato da 119 a 108 MB.
   *Fatto quando:* aggiungere un dato al catalogo non cambia l'impaginazione di nessuna pagina.
3. **Controllare ogni file quanto serve.** *Costruito il 2026-12-24, da confermare dopo la prima settimana intera.* Ogni link
   si ricontrollava dopo 7 giorni. La prima regola rendeva mensili i file degli anni passati; poi le misure hanno mostrato che
   l'anno non è ciò che conta: su 2.815 file riletti dopo almeno cinque giorni ne era cambiato 1, su 55 pagine web 48. Quindi
   un file che si apre e non è mai cambiato (105.000 link su 135.000) ora aspetta 30 giorni, una pagina web tanto quanto è
   rimasta uguale, e ciò che non si apre 7 giorni. Simulando otto settimane: da circa 110.000 richieste a settimana a 25.000
   in media, 64.000 nella settimana più piena, a fine gennaio. L'aggiornamento più intenso finora ha controllato 33.600 link
   in due ore.
   *Fatto quando:* i controlli di una settimana stanno negli aggiornamenti di quella settimana, anche con i dati nuovi.
4. **Poi i dati, un gruppo alla volta.** Si riempiono durante il normale giro di 30 giorni, senza corse apposta. Dopo ogni
   gruppo si guardano sito, tempi e database, e un campione dei documenti trovati; solo dopo si passa al successivo.
   1. *Dati con numeri:* relazione anticorruzione, indicatori di bilancio, società, premi, canoni, costi dei servizi, debiti
      verso i fornitori. *Costruito il 2026-12-24 (A13–A19), si riempie entro fine gennaio.* Provato su 60 comuni che lo studio
      non aveva usato; 57 si sono fatti leggere. Trovati: società 84%, indicatori di bilancio 82%, relazione anticorruzione 81%,
      debiti 60%, canoni 54%, premi 49%, costi dei servizi 32%. I debiti sono passati dal 16% dello studio al 60% perché ora si
      cercano dove li mette ANAC, insieme ai tempi di pagamento. I titoli su singoli pagamenti, contratti e nomine restano
      fuori: per questo premi, canoni e costi sono meno che nello studio. Dei 648 link nuovi controllati, il 78% si apre, l'8% è
      vietato da robots.txt, il 13% non ha risposto (quasi tutti su due server) e l'1% è rotto. Circa 14 link nuovi per comune,
      50.000 in tutto. Un comune non ancora riletto si giudica solo sui dati già cercati.
   2. *Fonti nazionali aperte:* farmacie e scuole, poi rifiuti, elezioni, popolazione, conto annuale. Una lettura copre tutti
      i comuni, anche chi ha il sito chiuso. **Farmacie e scuole fatte il 24 dicembre 2026** (`iod national`,
      [ARCHIVIAZIONE.md](ARCHIVIAZIONE.md#elenchi-nazionali)): 20.783 farmacie e dispensari in 7.148 comuni e 50.176 sedi
      scolastiche in 6.885. Ogni voce ha trovato il suo comune, grazie a una tabella di 161 codici vecchi che servirà anche
      alle prossime fonti. Costa 27 MB, e solo quando esce un'edizione nuova: ogni settimana per le farmacie, una volta l'anno
      per le scuole. **Rifiuti fatti il 24 dicembre 2026:** ISPRA ha i dati 2025 di tutti i 7.893 comuni, e i costi del
      servizio di 6.876; ogni pagina porta alla pagina di ISPRA su quel comune. 4 MB l'anno.
      **Elezioni fatte il 24 dicembre 2026:** ultime europee, politiche e referendum per tutti i 7.893 comuni, ultime comunali
      per 6.932 (gli altri 961 sono nelle quattro regioni che le organizzano da sé), ultime regionali per
      6.194. Ognuna porta al file del ministero di quel giorno. La prima lettura pesa circa 160 MB, poi un file per ogni voto.
      **Popolazione fatta il 24 dicembre 2026:** gli abitanti ufficiali ISTAT di tutti i 7.894 comuni al 1° gennaio 2026, al posto
      di una stima che era esatta per 923 e sbagliata di oltre il 5% per 18; e il file su nati, morti e trasferimenti. 9 MB l'anno.
      Il confronto ha trovato anche un errore di IndicePA, che dà a Caines e Rifiano (Bolzano) lo stesso codice ISTAT: Rifiano
      mancava dall'indice. Ora i comuni sono 7.894, e il censimento avvisa quando un codice è dato due volte.
      **Conto annuale fatto il 24 dicembre 2026:** la Ragioneria dello Stato ha i dati 2024 di 7.698 comuni, 324.946 dipendenti a
      tempo indeterminato. Gli altri 196 lì non ne hanno: alcuni hanno il personale nell'unione di comuni, altri probabilmente non
      hanno inviato i dati. 14 MB l'anno. Si aggiunge al tema del personale e non fa numero: il
      comune deve pubblicare comunque i suoi. Con questo il gruppo è finito.
      **Progetti digitali fatti il 25 dicembre 2026,** il primo facoltativo dopo il gruppo: 59.020 progetti del PNRR in 7.891 comuni, dal file che PA digitale 2026
      aggiorna ogni giorno; si legge una volta a settimana, 20 MB.
      **Distributori di carburante fatti il 25 dicembre 2026:** un dato nuovo (C13), 24.029 distributori in 5.338 comuni, dal Ministero delle imprese; 4 MB a settimana.
      **Contratti sopra le soglie europee fatti il 25 dicembre 2026** (C05): 6.228 bandi ed esiti in un anno, in 1.189 comuni, dalla gazzetta europea degli appalti (TED); 27 MB a settimana. I contratti più piccoli restano all'ANAC, che non lascia entrare i programmi.
      **ZTL e mercati fatti il 25 dicembre 2026** (B05, B09): 571 comuni autorizzati a controllare la ZTL con le telecamere, dal Ministero dei trasporti, e 1.425 mercati in 1.000 comuni della Lombardia, il primo elenco di una Regione. Mezzo megabyte a settimana.
      **Wi-Fi fatto il 25 dicembre 2026** per il Friuli-Venezia Giulia (B08): 749 punti in 179 comuni su 215, di cui 332 funzionanti. Per il resto d'Italia si aspetta che Piazza Wifi Italia risponda.
      **Defibrillatori fatti il 25 dicembre 2026** per la provincia di Bolzano (B06): 381 defibrillatori, di cui 284 raggiungibili a ogni ora, in 102 comuni su 116. Per le altre regioni, le lettere, dopo il 10 gennaio.
      **Parcheggi e colonnine di ricarica fatti il 26 dicembre 2026,** i primi elenchi di cose che cambiano di minuto in minuto ([TEMPO-REALE.md](TEMPO-REALE.md)): 74 aree di parcheggio in 17 comuni della provincia di Bolzano (B05) e un dato nuovo (C14), 866 stazioni di ricarica di due reti in 291 comuni. Solo dove chiedere; poco più di un megabyte a settimana.
      **Cruscotto Italia (AgID) fatto il 26 dicembre 2026:** per ogni comune, 16 dati, quasi tutti di quelli a cui non arriviamo o che non raccogliamo, cinque dei quali nuovi nel catalogo (C15–C19); quanto c'è lì si legge una volta al mese ([STUDIO-DATI.md](STUDIO-DATI.md#cruscotto-italia)). **Più fonti per lo stesso dato** fatte lo stesso giorno: la pagina di un comune ha una riga per dato e un'etichetta per fonte, e `sources` nel suo file le ha tutte. **Fonti originali di redditi, zone sismiche, ospedali e banda larga** fatte lo stesso giorno: altri quattro elenchi nazionali ([STUDIO-DATI.md](STUDIO-DATI.md#facoltativi-quelli-utili-e-chi-li-tiene)).
   3. *Documenti di controllo e servizi:* revisori, Corte dei conti, attestazione sulla trasparenza, registro degli accessi,
      accessibilità e catalogo dei dati; carta dei servizi, procedimenti, criteri dei contributi; statuto e regolamenti, organigramma;
      contratti integrativi, relazione sulla performance. *Costruito il 24 dicembre 2026 (A20–A31), si riempie durante il normale
      giro di 30 giorni.* Provato su 90 comuni che lo studio non aveva usato, tutti letti: in media se ne trovano 8,7 su 12. Nella seconda metà:
      statuto e regolamenti 86%, attestazione sulla trasparenza 86%, contratti integrativi 84%, revisori 82%, performance 77%, criteri dei
      contributi 73%, Corte dei conti 71%, carta dei servizi e organigramma 66%, procedimenti 57%, registro degli accessi 55%, accessibilità 48%. Dei
      1.281 link nuovi l'84% si apre, il 15% è vietato da robots.txt, 5 non funzionano. Circa 28 link nuovi per comune, 87.000 in tutto.
      - Restano fuori i documenti che fanno nomi (chi è il revisore, le valutazioni di un dipendente, le deleghe, i singoli contributi
        pagati) e i pareri su ogni variazione di bilancio.
      - Le richieste che un comune può costare per aprire i suoi file erano 80, pensate per 12 dati: con più dati, su alcuni portali gli ultimi
        restavano senza file. Ora sono 220, allo stesso ritmo; un test le tiene al passo con il catalogo.
      - Due dati passano al gruppo dopo. Gli interventi di emergenza: molti sono ordinanze su singoli cittadini. Tempi e costi delle opere:
        spesso solo un link alla banca dati nazionale, che è in manutenzione.
   4. *Quelli che chiedono prima delle regole.* **Regole approvate il 24 dicembre 2026.** Provate prima sui titoli
      raccolti in 119 comuni durante lo studio. Costruiti tutti, tranne tempi e costi delle opere; il calendario dei rifiuti è facoltativo e viene dopo.
      - **Bandi di concorso.** Si tiene il link al file del bando, solo se il titolo dice bando, avviso o selezione. Mai
        graduatorie, esiti, ammessi, candidati, commissioni, verbali, calendari delle prove: la legge obbliga il comune a pubblicare anche le graduatorie
        (art. 19 del d.lgs. 33/2013), quindi stanno nella stessa sezione. Mai la pagina del concorso, che le elenca tutte insieme. Un bando
        esce dall'indice dopo 12 mesi. Il portale nazionale inPA vieta i programmi (robots.txt). 
        *Costruito il 24 dicembre 2026 (A32).* Provato su 180 comuni. Nei primi 90, sotto titoli puliti, 231 file su 399 dovevano restare
        fuori (graduatorie, candidati, commissioni): quindi è il file stesso a dover dire che è il bando, e nel dubbio si lascia. Negli altri 90, 21
        hanno un bando recente con un file, 35 una sezione vuota o solo bandi vecchi, 14 bandi senza data, che contiamo e non colleghiamo; dei 49 file
        nessuno è una graduatoria. Un comune si legge ogni 30 giorni: è un indice, non un avviso per chi cerca lavoro.
      - **Personale non a tempo indeterminato.** Solo tabelle e costi complessivi. Fuori contratti, assunzioni, incarichi, proroghe ed elenchi
        di persone: dal 2016 l'elenco nominativo non è più dovuto (art. 17). Così restano 39 comuni su 61 che hanno qualcosa. "Non ne abbiamo" vale
        come risposta. *Costruito il 24 dicembre 2026 (A33).* Provato su 140 comuni che lo studio non aveva usato: 50 hanno tabelle, 60 una sezione vuota; ciò che
        resta fuori dai titoli resta fuori anche dai nomi dei file.
      - **Interventi di emergenza.** Nessun titolo e nessun link ai singoli atti: solo quanti sono e il link alla sezione, come per i contributi
        (A05). Su 656 titoli 404 sono ordinanze, che possono riguardare persone, e molto del resto è del periodo Covid.
        *Costruito il 24 dicembre 2026 (A34).* Sugli stessi 140: 79 ne hanno, 876 in tutto, 49 una sezione vuota.
      - **Altri enti controllati.** Enti pubblici vigilati ed enti privati controllati, come consorzi, fondazioni e aziende speciali; non chi siede nei
        consigli. *Costruito il 24 dicembre 2026 (A35).* Sugli stessi 140: 43 hanno qualcosa, 80 una sezione vuota. In una città la pagina elencava 284 avvisi di
        ogni tipo: quindi il titolo deve nominare un ente.
      - **Tempi e costi delle opere.** Dalla banca dati nazionale (BDAP), quando finisce la manutenzione: non dalle sezioni dei comuni. *Ancora chiusa
        il 24 dicembre 2026 alle 20:00 UTC:* si riprova a gennaio.
      - **Proventi delle multe.** Dalla fonte nazionale: il Ministero dell'interno pubblica le relazioni di tutti gli enti, anche quelle a zero
        ([circolare 11/2026](https://dait.interno.gov.it/documenti/circ-dait-011-finloc-05-02-2026.pdf)). Le relazioni stanno su
        `finanzalocale.interno.gov.it`, il cui robots.txt rimanda a una pagina normale: non dice né sì né no. La lettura è stata approvata il 24 dicembre 2026. Nei siti
        dei comuni la relazione si trova solo in 17 su 119.
        *Costruito il 24 dicembre 2026 (A36).* Il ministero non ha un file con tutti, solo una pagina per ogni comune: il sito porta lì, con l'ultimo
        anno comunicato. Una pagina ogni due o tre secondi, lette mentre l'aggiornamento fa il resto: circa sei ore la prima volta, divise in più aggiornamenti, e nessuno
        si allunga. Una pagina che ha l'ultimo anno atteso non si richiede fino al luglio dopo. Delle prime 140 lette, 133 hanno la relazione sul 2025, 5 solo più
        vecchie, 2 nessuna: può averla mandata l'unione di comuni, quindi non conta come mancanza.
      - **Calendario dei rifiuti.** Facoltativo e senza un posto fisso: 1 comune su 119 lo ha in Amministrazione trasparente. Prima uno studio su 100 comuni, partendo dal sito del comune
        e dal gestore a cui il comune rimanda; si tiene un solo link per comune, con l'anno. *Pronto il 25 dicembre 2026* ([campione e programma](../../studies/waste-calendar/README.md), in inglese): fatto il 28 dicembre
        2026: 37 comuni su 100 hanno un calendario dal loro lato, 46 con i gestori, alcuni dei quali elencano tutti i loro comuni in una pagina. **I gestori sono fatti:** 17 danno il link di 728 comuni con una pagina ciascuno, riletta ogni settimana con gli elenchi nazionali. **Fatti anche i siti dei comuni** (28 dicembre 2026, `iod services`): la ricerca dello studio, circa sei richieste per sito, ogni 30 giorni. Da costruire: altri gestori. Nessun elenco nazionale aiuta: l'anagrafica ARERA, che dice chi gestisce il servizio in ogni comune, è aperta solo ai gestori.
      - **Luoghi ed eventi.** Facoltativi. *Costruito il 25 dicembre 2026* (`iod services`): le pagine che il sito del comune ha per loro, ogni 30 giorni; solo dove sono e quanto
        elencano ([studio](STUDIO-DATI.md#strutture-ed-eventi-la-pagina-iniziale-dice-già-dove-sono)).
      - **Sezione vuota.** Per i dati che esistono solo se c'è il caso (Corte dei conti, società, affitti, concorsi, personale a termine,
        emergenze) il sito scrive "sezione vuota: forse non c'è nulla da pubblicare" e non la conta fra le mancanze. *Costruito il 24 dicembre 2026*; i punteggi (tappa 6) dovranno seguire la stessa regola.
      - **Per tutti:** se un titolo fa il nome di una persona il link non si tiene, e nel dubbio resta fuori. *Dal 24 dicembre 2026* vale anche per i nomi dei file; *dal 31 dicembre* il filtro riconosce anche i titoli che sono solo un nome e cognome, da soli o con parole d'ufficio.

- **Fatto quando:** i 37 dati obbligatori sono letti in ogni comune che ci lascia entrare, il sito sta sotto i 500 MB e ogni
  giro finisce in tempo.

## 1d. Dati aggiornati nel minor tempo possibile

**Obiettivo:** ciò che un comune pubblica arriva nell'indice il prima possibile, con aggiornamenti il più corti possibile. È
una manutenzione che non finisce: cambiano i siti, i fornitori e i dati, e ogni dato nuovo aggiunge lavoro. Quindi non ha una
data di fine, ma numeri da tenere d'occhio e una lista di cose da provare, una alla volta.

### Che cosa guardiamo

| Numero | Al 24 dicembre 2026 | Dove vogliamo arrivare (una proposta, da rivedere con i numeri) |
|---|---|---|
| Ritardo: dal giorno in cui una cosa è pubblicata a quello in cui è nell'indice | fino a 30 giorni, il tempo tra due letture di una sezione | 7 giorni per ciò che esce spesso |
| Durata di un aggiornamento | da 47 a 271 minuti negli ultimi sette arrivati in fondo; 16 nel primo con le attese più corte, con poco da fare | meno di 30 minuti quando c'è poco da fare |
| Richieste per ogni cambiamento trovato | nei primi ricontrolli, 3.074 link per 49 cambiamenti | sempre meno, a parità di ritardo |

### Che cosa sappiamo

- **I file restano uguali, le pagine web no** (traguardo 1c, passo 3). Il nuovo è quasi sempre un file nuovo, che si trova
  rileggendo la sezione, non riaprendo i file vecchi. Quindi le richieste risparmiate sui file devono andare alle sezioni.
- **Quando c'è poco da fare, il tempo se ne va nei siti che non rispondono.** Il 24 dicembre il censimento ha preso 28 dei 47
  minuti di un aggiornamento: 174 dei suoi 315 comuni erano irraggiungibili, molti attesi fino a 25 secondi a ogni richiesta.
- **Un server muto tiene fermi centinaia di siti.** Il 24 dicembre 1.422 comuni non rispondevano al censimento: 879 stanno su 12 server,
  dove non ha risposto nemmeno un sito. Dei 70–80 minuti di alcune ricerche dei documenti, tutti meno i primi 5–10 se ne andavano nei siti di
  Halley, che chiude le nostre connessioni: oltre 900 comuni provati uno per uno, e nessuno letto.
- **Quando un fornitore lento torna, riempie l'aggiornamento.** La sera del 24 dicembre, dopo giorni di connessioni chiuse, i server di Halley hanno risposto per
  alcuni comuni: 36 letti in due ore, uno ogni tre o quattro minuti, perché sono lenti e noi ne chiediamo al massimo tre insieme. La ricerca dei documenti ha usato tutti i suoi 120 minuti per 143 comuni su 485,
  e il resto ha aspettato. Ora si ferma dopo 60: le letture sono le stesse, in più aggiornamenti, e ciò che si trova esce prima.
- **Ci sono buchi. Nell'aggiornamento prima, il censimento non ha chiuso quasi nessun comune per circa 35 minuti, poi ha
  ripreso. Molto probabilmente per un solo portale (TINN): le sue richieste finivano una ogni 30 secondi, e i comuni in attesa del proprio turno
  occupavano tutti i posti.
- **GitHub salta la maggior parte delle partenze programmate:** dal 21 al 24 dicembre 3 o 4 al giorno su 12, e fino a 6 ore e mezza senza nessun aggiornamento.
- **I nostri limiti non si toccano:** una richiesta ogni 2 secondi per sito, 3 insieme per fornitore, robots.txt. Più veloci
  vuol dire chiedere meno cose e aspettare meno a vuoto, mai premere di più su un server.

### Che cosa provare, in ordine

1. **Scrivere il tempo di ogni passo.** *Fatto il 24 dicembre 2026:* la tabella `run_step` ([ARCHIVIAZIONE.md](ARCHIVIAZIONE.md)) dice, per
   ogni passo, quanto è durato e quanto era dovuto, letto, fallito e lasciato stare. Resta: lo stesso per fornitore.
2. **Togliere le attese a vuoto.** *Prima parte fatta il 24 dicembre 2026, confermata per il censimento:*
   - a un server che lascia 10 richieste di fila senza risposta non si chiede più niente fino all'aggiornamento dopo. Si riprova ogni volta, su
     altri suoi siti: quando torna, si leggono subito tutti i suoi comuni. Sui log degli ultimi aggiornamenti la ricerca dei
     documenti sarebbe passata da 70–80 minuti a circa 10–15, il censimento a circa la metà;
   - i comuni che aspettano un portale lento non occupano più i posti degli altri;
   - a un sito che non ha appena risposto non si chiede un'altra sua pagina;
   - l'aggiornamento è programmato ogni ora invece che ogni due, perché GitHub salta molte partenze. Se le ore vuote restano, serve
     una partenza che non dipenda dagli orari di GitHub.

   Primo aggiornamento con tutto questo, il 24 dicembre alle 16:00 UTC: 16 minuti. Il censimento ha chiuso 136 comuni in 3
   minuti, lasciandone stare 81; in quello prima 315 ne avevano presi 28. La ricerca dei documenti ha preso 5 minuti per 134
   comuni, ma quelli di Halley non erano dovuti: il suo guadagno è ancora da vedere. Gli elenchi nazionali 1 minuto.

   *Seconda parte fatta il 24 dicembre 2026:* in un aggiornamento di 14 minuti il database veniva scritto e riletto 7 volte, circa 30 secondi
   l'una, e pubblicato 5 volte; l'ultimo `git pull` scaricava tutta la storia in 39 secondi. Ora:
   - tutti i passi sono un solo comando, che legge il database una volta e lo salva una volta. Gli aggiornamenti più lunghi lo salvano e lo
     pubblicano ogni 20 minuti, quando finisce un passo;
   - un server che non ha risposto al censimento non viene atteso di nuovo dalla ricerca dei documenti e dai link;
   - `git pull` parte solo se nel frattempo è stato pubblicato altro.

   Prima, un aggiornamento con quasi niente da fare durava 7 minuti. Più di 4 non erano letture: salvare, pubblicare,
   costruire il sito. Nel primo aggiornamento con tutto questo, dalle 17:59 alle 22:17 UTC, quella parte ha preso 2 minuti e mezzo, di cui 39
   secondi per un `git pull` che di solito non serve. L'aggiornamento dopo, la stessa
   sera, è durato 19 minuti: Halley aveva smesso di nuovo di rispondere e 819 comuni sono stati lasciati stare, ma un solo comune
   lento ha tenuto ferma la ricerca dei documenti per 6 minuti. Resta da misurare un aggiornamento con quasi niente da fare.

   Il primo dei due è durato 4 ore e 18 minuti, quasi tutti per Halley, i cui server avevano ripreso a rispondere: due ore nella ricerca
   dei documenti, e 864 dei 1.233 link controllati, circa 7 al minuto. In ognuno dei tre passi dei link gli altri fornitori avevano quasi
   finito prima della fine, e l'aggiornamento è andato avanti solo per Halley.

   *Terza parte fatta il 25 dicembre 2026.* La notte prima, di nuovo lo stesso: 3 ore e 44 minuti, 14 comuni letti in 77 minuti, 11 dei quali
   di Halley. Halley impiega in media 22 secondi a risposta, tutti gli altri meno di 3. Ora il programma misura le risposte, e un fornitore sopra
   gli 8 secondi è lento. I fornitori lenti si leggono come prima, insieme agli altri. Ma quando restano solo loro, la ricerca dei documenti va
   avanti 10 minuti, il censimento e ogni passo dei link 5, poi il passo si chiude: ciò che resta passa all'aggiornamento dopo, che parte subito.
   E nell'ultimo terzo del suo tempo la ricerca non comincia comuni lenti, perché ognuno può prendere 25 minuti.

   Lo stesso giorno: un comune letto prima che un dato fosse aggiunto si rilegge senza aspettare i 30 giorni. I 23 dati aggiunti il 24
   dicembre erano stati cercati in meno di 100 comuni, e per gli altri il turno arrivava dal 16 gennaio.

   *Quarta parte fatta il 25 dicembre 2026.* Nel primo aggiornamento della seconda lettura dell'Italia si sono letti 199 comuni in 69 minuti: ogni ricerca ora cerca 35
   dati invece di 12, quindi per dato va più o meno come prima. Ma 16 posti in tutto erano pochi: i primi cinque o sei fornitori in coda, tre
   comuni ciascuno, li tenevano tutti, e centinaia di comuni di fornitori liberi aspettavano. Ora i posti sono 48, e 32 per i link invece di
   12; un fornitore riceve sempre al massimo tre richieste insieme. Sulla coda vera la simulazione, che con 16 posti dà il ritmo misurato, dice tre
   volte tanti nella prima ora. La fine non si sposta: 722 comuni di Maggioli stanno su un solo server, e a tre per volta sono circa 19 ore di lettura.

   *Misurato il 25 dicembre 2026, nel terzo giro:* 481 comuni letti bene nella prima ora, contro i 187 del giro prima: 2,6 volte tanti. Lo stesso giro ha mostrato
   uno spreco: in un controllo dei link durato 36 minuti, gli ultimi 28 sono serviti per 8 siti. Ora un controllo finisce 5 minuti dopo che restano solo 8 siti, e
   quello che manca passa per primo la volta dopo.

   *Quinta parte fatta il 28 dicembre 2026.* Quando un lettore imparava a leggere di più, o si aggiungeva un dato, si rileggeva il comune intero: tutti i 35 dati,
   per l'uno o i due che potevano cambiare. Il 28 dicembre lo aspettavano 992 comuni, per 1.665 sezioni su 34.720. Ora si leggono solo
   quelle sezioni; il resto rimane come è stato trovato, con la sua data, e si rilegge quando arriva il suo turno. Provato su quattro comuni, uno per fornitore: da 4 a 8
   secondi invece di 5-7 minuti per Siscom, ComWeb e jCityGov, 53 secondi invece di 15 minuti per MyCity. Nel primo giro con questa modifica, la sera stessa, 801 comuni letti o provati in 32 minuti, contro i 165 in 76 minuti di poche ore prima, e il giro intero è durato 62 minuti invece di 2 ore e mezza. I due successivi 23 e 8.
   E un comune il cui fornitore richiede più del tempo rimasto, a giudicare da quelli già letti, aspetta il giro dopo: nel giro delle 15:54 UTC gli ultimi
   quattro avevano fatto aspettare tutto il resto per 9 minuti.

   Resta: i calendari dei rifiuti che decine di comuni tengono su un solo host lento di Halley hanno fatto durare il passo dei servizi 21 minuti invece di 10.

   *Sesta parte fatta il 30 dicembre 2026.* Halley richiede circa 16 minuti per comune, perché i suoi siti vogliono 20 secondi tra due richieste: quando risponde, un giro durava fino a 2 ore e 50 minuti,
   e tutto il resto aspettava. Ora le piattaforme segnate `slow` in `catalog/platforms.yaml` si leggono in sottofondo, dalla ricerca dei documenti alla fine del
   giro, per almeno un'ora. Una versione si salva e si pubblica mentre la lettura va avanti,
   quindi ciò che hanno imparato gli altri passi non aspetta più; una lettura ancora in corso 20 minuti dopo la fine si lascia, e viene per prima la volta dopo.
   Nel primo giro, lo stesso pomeriggio, gli altri passi sono finiti in 45 minuti e il database è uscito due volte prima della fine.

   *Settima parte fatta il 31 dicembre 2026.* Nella notte un giro è durato di nuovo quasi 3 ore: i tre controlli dei link hanno usato tutti i loro 40 minuti, aspettando i file di Halley, uno
   ogni 20 secondi per sito. Ora anche quei link si leggono in sottofondo, uno alla volta per fornitore, così gli altri posti restano ai comuni ancora da leggere.
   Questo corregge anche un errore del giorno prima: il controllo dei link contava le attese per conto suo, quindi un sito letto da due passi insieme poteva ricevere il doppio delle richieste che vuole. Ora ogni richiesta, chiunque
   la faccia, aspetta il suo turno nelle stesse code.
   Da misurare nei prossimi giri.

   **Come sono distribuite le letture.** Ogni cosa scade in base alla sua ultima lettura, 30 giorni ± 15%, e lo spostamento è fisso per ogni comune. Così ciò che è stato letto in un giorno non scade tutto in un
   giorno. Previsione del 30 dicembre per gennaio: la ricerca dei documenti al massimo 417 comuni al giorno, invece di 1.352; il censimento 410 invece di
   1.255; i calendari dei rifiuti circa 660 invece di 5.270. L'ultima settimana di gennaio resta la più piena; ogni nuovo ciclo li distribuisce di più.

   Più memoria a SQLite, un'altra regolazione della memoria del programma e una compilazione per velocità non hanno cambiato un salvataggio (38 secondi): non tenute.

   Resta: l'orario della Toscana, 6 minuti e mezzo di download ogni settimana durante i quali non va avanti altro.
3. **Imparare quando esce ogni dato.** Dalle date delle edizioni nuove: ogni quanto cambia davvero una sezione, per dato e per
   fornitore. Serve qualche settimana di storia. Poi leggere le sezioni quando si aspetta qualcosa (i tempi di pagamento dopo
   ogni trimestre, i bilanci in primavera), e meno quelle ferme.
4. **Chiedere solo «è cambiato?».** Per il 22% dei link il server dà quello che serve per chiederlo senza rimandare il file.
   Per le sezioni: una pagina del fornitore con le ultime pubblicazioni, dove esiste, al posto di 12 sezioni.
5. **Distinguere i cambiamenti veri dal rumore.** Una pagina web può essere diversa solo per una data o un codice. Su un
   campione: quanti cambiamenti sono veri, e se l'impronta può ignorare il resto.

**Come va avanti:** una volta al mese, e dopo ogni gruppo di dati nuovi, si guardano i tre numeri, si sceglie la cosa più lenta
e si prova a migliorarla; qui si scrive che cosa si è provato e che cosa ha dato. Una modifica che invecchia i dati o allunga
gli aggiornamenti si toglie.

## 2. Salvare i dati

Come tenere le raccolte perché sia facile prenderle ed esplorarle.

- **Prima:** schede YAML (236.790 file, circa 200 MB di contenuto che occupano 1,1 GB su disco) e JSON divisi per
  provincia. La storia git cresceva a ogni aggiornamento.
- **Deciso il 2026-12-22:** un solo **database SQLite** è la fonte dei dati raccolti. L'aggiornamento lo scrive e lo
  pubblica su GitHub Releases, mai in git. Codice, catalogo e correzioni delle persone restano in git come testo. Il
  sito e un JSON per comune si costruiscono dal database. Il disegno, lo schema e i passi sono in
  [ARCHIVIAZIONE.md](ARCHIVIAZIONE.md).
- **Fatto:** dal 2026-12-23 l'aggiornamento lavora sul database e lo pubblica; i vecchi file sono usciti da git.
- **Fatto:** un JSON per comune, per le pagine e per il gioco (2026-12-24, vedi *Un file per comune* in
  [PIANO.md](PIANO.md)).
- **Fatto quando:** l'aggiornamento non salva più dati in git, e sito, punteggi e download vengono dal database.

## 3. La pagina GitHub

La parte più importante e più informativa del progetto: la faccia leggibile della fonte di verità, su cui si
costruiscono tutti gli altri livelli. Rifatta a ogni aggiornamento.

- **Oggi:** sito in italiano (il 2026-12-24 l'inglese è stato tolto: vedi traguardo 5b). La pagina principale dice a colpo d'occhio quanti comuni riusciamo a leggere, e quali dati
  hanno; l'elenco dei comuni ha una casella per ogni tema, con dentro i dati, l'esito della lettura e il motivo, con
  ricerca e filtri; ogni regione ha un riassunto, provincia per provincia. Poi motivi, censimento e scoperte.
- **Resta:** i download del traguardo 2. Gli autobus vengono dagli orari ufficiali; gli altri servizi locali (rifiuti, parcheggi…) hanno il loro posto, ma
  nessuno li cerca ancora in automatico.
- **Limite:** i siti GitHub Pages arrivano a 1 GB (108 MB il 24 dicembre).

## 4. Il gioco

La vista "città da gestire": ogni comune come una città i cui edifici sono i suoi dati, aggiornata
periodicamente e, per gli autobus, in tempo reale.

- Legge i file del traguardo 2, mai le fonti direttamente.
- **Da decidere:** dati in memoria o da database. Un comune pesa poche centinaia di KB: un file per comune
  basta al gioco, e SQLite nel browser (sql.js, DuckDB-Wasm) per le ricerche tra più comuni.
- **I dati in tempo reale che il gioco può già usare**, con gli indirizzi e gli esempi, sono in [TEMPO-REALE.md](TEMPO-REALE.md): gli autobus in 441 comuni (Alto Adige,
  Toscana, Roma, Bari), i posti liberi dei parcheggi in 17 comuni della provincia di Bolzano, le prese libere di 866 stazioni di ricarica, e ogni giorno i prezzi dei carburanti di tutta Italia. **L'indice dà
  l'indirizzo, il gioco chiede alla fonte.**
- Non possono venire dalle GitHub Actions (al massimo ogni ora). Quelli dell'Alto Adige il gioco può leggerli da sé, nel browser; per gli altri serve un piccolo server che chiede e passa i dati (vedi sotto).
- **Traguardi** (idea del 28 dicembre 2026): accanto alle classifiche, obiettivi che ogni comune sblocca con ciò che pubblica («Porte aperte», «Parla con le macchine»,
  «Sempre fresco»…). Solo positivi, ognuno con il dato che lo dimostra; non serve un punteggio. [Primo elenco e regole](VISIONE.md#i-traguardi-dei-comuni).
- **Extra, da valutare per ultimo:** il meteo, mostrato nello stesso stile di gioco (pioggia, sole, neve sulla
  città). Verrebbe da una fonte meteo aperta, ancora da scegliere, letta dal gioco in diretta e non salvata
  nell'indice.

## 5. Il portale

La vista consueta dei dati, per chi non vuole un gioco: cercare un comune, vederne i dati e il punteggio. Per
ultimo o in parallelo al traguardo 4. Costa meno del gioco e può condividerne file e componenti.

## 5b. Il sito in inglese

*Aggiunto il 2026-12-24.* Le due lingue raddoppiavano lo spazio del sito, e ora l'obiettivo è consolidare i dati e il modo di
mostrarli. Il sito quindi è solo in italiano; l'inglese torna più avanti, fuori da questo repository.

- **Come:** un secondo progetto su GitHub. Una sua Action scarica l'ultimo database dalle nostre
  [release](https://github.com/italian-open-data/italian-open-data/releases/latest), costruisce le pagine e le pubblica sul
  proprio GitHub Pages, con il suo limite di 1 GB. Non legge mai i siti dei comuni e non cambia i dati.
- **Già pronto:** i testi in inglese restano nel programma: `iod site --language en` scrive lo stesso sito in inglese.
- **Quando:** dopo i passi 1 e 2 del traguardo 1c, così le pagine non si rifanno due volte.
- **Vale anche per altri:** è la prova che chiunque può costruire il proprio sito dal database, senza chiederci niente.
- **Fatto quando:** il sito inglese si aggiorna da solo dopo ogni nuova versione del database.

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
