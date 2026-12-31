# A che cosa servono i dati che raccogliamo?

*Studio del 26 dicembre 2026, aggiornato il 31: riprende le idee di [VISIONE.md](VISIONE.md). Niente è da costruire finché non viene scelto. Tutte le idee sono nel [cesto](IDEE.md). [English](../DATA-USES.md)*

## L'obiettivo

> Se un dato è pubblico, lo trovi qui.

Senza scopo di lucro: per i cittadini, e per chi vuole costruire software gratuito.

- **Pubblico:** viene da una fonte ufficiale e non contiene dati personali.
- **Lo trovi:** chi cerca «bilancio Cerignola» arriva all'indirizzo giusto senza sapere quale ente lo tiene.
- **Qui:** diamo l'indirizzo, non una copia. Se il dato è chiuso o non si trova, lo diciamo e spieghiamo perché.

È l'obiettivo a cui tendere, non una promessa già mantenuta: 4.186 comuni su 7.894 non sono ancora letti.

## Che cosa è cambiato: Cruscotto Italia

Da giugno 2026 AgID pubblica [Cruscotto Italia](https://cruscotto-italia.dati.gov.it/): una scheda per ogni comune con i dati delle banche dati nazionali, gratis e
senza registrazione. Ha pagine, un file JSON per comune e un accesso per gli assistenti AI ([come funziona](https://cruscotto-italia.dati.gov.it/about.html)).

| Dati | Cruscotto Italia | Il nostro indice |
|---|---|---|
| Popolazione, rifiuti prodotti, scuole, farmacie, carburanti | Sì | Sì |
| Contratti ANAC, incassi e pagamenti, opere pubbliche, consumo di suolo | Sì | Il link a Cruscotto Italia |
| Documenti obbligatori sui siti dei comuni | Non trovati | Sì, nei comuni letti |
| Che cosa è chiuso, vecchio o illeggibile, e perché | Non trovato | Sì |
| Autobus, elezioni, multe | Non trovati | Sì |

Per dire che cosa non ha ci basiamo sulle sue pagine, sul suo indice dei contenuti e su un solo file, quello di Cerignola.

**Deciso il 26 dicembre 2026:** teniamo anche i dati che abbiamo in comune, quando riusciamo a recuperarli, e usiamo Cruscotto Italia come le altre fonti.
La raccolta dei dati lo legge già dallo stesso giorno.

**Conseguenza:** non serve rifare una scheda con i numeri di ogni comune, né un assistente AI generale. Serve far trovare ciò che è sparso e aiutare ad aprire ciò che manca.

## Quali problemi possono risolvere

Contati sul database `data-20261231-0902`. «Oggi» dice che cosa abbiamo davvero, non che cosa vorremmo.

| Problema | Chi lo vive | Che cosa abbiamo oggi | Che cosa manca |
|---|---|---|---|
| **«Non so dove cercare.»** Ogni ente ha il suo sito e i suoi nomi | Tutti | Indirizzi e motivi per 7.894 comuni; documenti in circa 3.700 | Una ricerca con le parole delle persone |
| **«Ripartiamo da zero.»** Un piccolo comune scrive da solo un regolamento che altri hanno già | Dipendenti e amministratori comunali | Circa 31.900 titoli con la parola «regolamento», in 2.109 comuni | Una ricerca per argomento tra comuni simili |
| **«Il paese perde servizi.»** Se ne parla caso per caso, senza un quadro | Abitanti, sindaci, giornalisti | 463 comuni, con 124.896 abitanti, senza farmacia, scuola e distributore | Le distanze: il servizio può essere a due passi, nel comune accanto |
| **«Che cosa mi serve ogni giorno?»** Rifiuti, autobus, farmacie sono in posti diversi | Residenti, chi si è appena trasferito | Calendario dei rifiuti in 3.101 comuni (19,5 milioni di abitanti), autobus in 2.342, farmacie in 7.148 | Il contenuto del calendario: quasi sempre un PDF o un'immagine |
| **«Mi perdo un aiuto o un concorso.»** | Famiglie, chi cerca lavoro | Criteri dei contributi in 1.453 comuni, concorsi in 752 | Le scadenze, e una lettura più frequente di una volta al mese |
| **«Come spende il mio comune?»** | Cittadini, giornalisti | Bilanci e rendiconti, quasi sempre in PDF | I numeri: quelli di cassa sono su Cruscotto Italia |

I primi tre sono quelli in cui l'indice aggiunge di più: servono molti comuni insieme, e nessun singolo comune può risolverli da solo.

## Gli usi proposti, in ordine

| # | Uso | A chi serve | I dati ci sono? | Fatica |
|---|---|---|---|---|
| 1 | **Trova un dato** | Tutti | In parte | Media |
| 2 | **Come hanno fatto gli altri** | Piccoli comuni | Sì, nei comuni letti | Media |
| 3 | **I servizi che mancano** | Abitanti, sindaci, giornalisti | Sì, quasi tutta Italia | Piccola o media |
| 4 | **Scheda per i comuni** | Comuni e fornitori | Sì, per circa 3.700 comuni; per gli altri, il motivo per cui non si leggono | Media |
| 5 | **Chiedi al comune** | Cittadini, giornalisti | In parte | Piccola, dopo la 4 |
| 6 | **Calendario dei rifiuti aperto** | Cittadini, piccoli comuni | Solo i link, in 3.101 comuni | Media o grande |

I numeri 2 e 3 sono stati aggiunti il 31 dicembre 2026; l'ordine è una proposta.

### 1. Trova un dato

*Studiata il 31 dicembre 2026.* Una ricerca per comune e per bisogno, con parole comuni: «plastica», «autobus», «farmacie».

**La prova.** Undici domande da cittadino, sui file di 300 comuni presi a caso (margine: circa 6 punti). «Risposta diretta» vuol dire una pagina o un file che parla di quel comune; «solo file tecnico» un file di tutta
Italia, o un orario che solo un programma sa leggere.

| Domanda | Risposta diretta | Solo file tecnico | Nessun link |
|---|---|---|---|
| Come spende il comune? | 100% | – | – |
| È zona sismica o a rischio? | 100% | – | – |
| Quanto incassa di multe? | 99% | – | 1% |
| Dove ricarico l'auto elettrica? | 70% | 0% | 30% |
| Posso avere un aiuto? (criteri e contributi) | 44% | – | 56% |
| Quando passa la plastica? | 41% | 0% | 59% |
| Ci sono concorsi? | 19% | – | 81% |
| Che farmacie ci sono? | 0% | 91% | 9% |
| Che scuole ci sono? | 0% | 84% | 16% |
| Dove faccio benzina? | 0% | 67% | 33% |
| Quando passa l'autobus? | 0% | 26% | 74% |

In media un comune ha una risposta diretta a **4,7 domande su 11**. Un link per i concorsi non vuol dire che ce ne sia uno aperto.

- **Avere il dato non vuol dire avere una risposta.** Chi cerca le farmacie di Cerignola oggi riceve un file con quelle di tutta Italia: va bene per un programma, non per una persona.
- **Il rimedio più facile:** Cruscotto Italia ha già una pagina per comune con farmacie, scuole e distributori. Con quei tre link si passerebbe a circa **7 su 11**, senza raccogliere niente di nuovo.
- **Restano scoperti** gli autobus, a cui serve la pagina dell'azienda, e ciò che sta solo sui siti dei comuni: rifiuti, aiuti, concorsi.

**Come risponde.** Sempre in uno di tre modi: *apri qui*, con chi pubblica il dato e di quando è; *c'è, ma è un file tecnico*; *non lo sappiamo* o *non c'è*, con il motivo e che cosa fare. Non trovare un dato non vuol dire che manchi: il
[file del comune](FILE-DEL-COMUNE.md) tiene già distinti i casi.

**Come si costruisce.** Una pagina statica, senza server e senza registrare chi cerca: il file di un comune pesa tra 5 e 13 KB nei tre che abbiamo guardato. L'unico pezzo nuovo è un **piccolo dizionario** che porta le parole delle persone ai circa 60 dati del
catalogo: «spazzatura», «immondizia», «plastica» → calendario dei rifiuti. È un file di testo che chiunque può migliorare, e serve anche a chi costruisce altro software.

**La forma proposta: la pagina del comune** (idea 23 del [cesto](IDEE.md)). Si cerca solo il comune, e una pagina mostra domande e risposte, che cosa manca, che cosa non sappiamo e un punteggio da 0 a 100.

- **Il punteggio** è la parte dei dati cercati che troviamo, da qualunque ente ufficiale; ogni dato pesa uguale. Non contano C02 e C07, che non cerchiamo ancora per nessuno, e i dati per cui forse non c'è nulla da pubblicare. Cerignola: 25 su 62, cioè 40. Stenico: 46 su 58, cioè 79.
- **Che cosa misura davvero:** soprattutto se il sito si lascia leggere. Su 300 comuni a caso, contando anche C02 e C07, la mediana è 74 dove leggiamo il sito almeno in parte, e circa 32 dove è chiuso o non risponde. Per questo la pagina dice «quanto troviamo», mai «quanto è bravo il comune», e non fa classifiche.
- **È diverso dal punteggio messo da parte** ([roadmap](ROADMAP.md), traguardo 6), che giudica la qualità di ciò che il comune pubblica.

**Chi lo fa già.** Cruscotto Italia ha un indice di 546 voci per i dati nazionali; dati.gov.it cerca tra i cataloghi pubblicati dagli enti; ogni comune ha la ricerca del suo sito. Non abbiamo trovato chi mette insieme siti dei
comuni e fonti nazionali, né chi dice che cosa è chiuso e perché.

**Che cosa può andare storto.** Una persona cerca un servizio («rinnovare la carta d'identità») e trova dati: la pagina deve dire subito che cosa cerca. E i link invecchiano: va mostrata la data dell'ultimo controllo.

### 2. Come hanno fatto gli altri

Chi lavora in un comune cerca «videosorveglianza» e trova i regolamenti già pubblicati da comuni della stessa dimensione o della stessa regione, con il link all'originale. Oggi ci sono 584 titoli su
questo argomento, in 480 comuni.

- **Perché conta:** è informatizzazione concreta. Fa risparmiare lavoro a chi ha meno personale, senza chiedere al comune di cambiare programma.
- **Da dove:** i titoli dei documenti in «Statuto e regolamenti», già nell'indice. Lo stesso vale per carte dei servizi, criteri dei contributi e procedimenti.
- **Il limite:** un titolo non dice se il testo è ancora in vigore, né se è fatto bene. Si mostra l'anno, quando c'è, e non si consiglia nessun modello.
- **Chi lo fa già:** in una prima ricerca abbiamo trovato raccolte di statuti e modelli su singoli temi, non una raccolta nazionale dei regolamenti. Da verificare.

**La prova del 31 dicembre 2026.** Abbiamo aperto un documento per ciascuno di 24 comuni, presi a caso tra quelli con «regolamento» e «videosorveglianza» nel titolo (senza Halley e i link già chiusi ai
programmi, al massimo 2 per sito):

| Che cosa c'era | Su 24 |
|---|---|
| Un regolamento che cita il regolamento europeo sulla privacy (GDPR) | **15**, di cui 11 approvati o modificati dal 2022 e 9 di comuni sotto i 5.000 abitanti |
| Un regolamento di prima del GDPR | 2 |
| Un altro documento o un allegato: informativa, cartello, parere, procedura interna, mappa | 5 |
| Non aperto: connessione chiusa, robots.txt | 2 |

- **I regolamenti utili ci sono**, anche di paesi con poche centinaia di abitanti. Citare il GDPR non vuol dire però essere in regola: lo valuta il comune.
- **Il titolo non basta.** Per dire l'anno, le leggi citate e se è davvero un regolamento, un programma deve aprire il file, leggere questi segni e buttarlo, come facciamo già per i formati.
- **Lo copiano già:** due comuni del Trentino hanno testi uguali al 96%. Il bisogno esiste, manca lo strumento.
- **Attenzione ai nomi:** alcuni file sono delibere firmate. Si mostrano titolo, comune, anno e link, mai il testo.
- È un campione piccolo: dà un'idea, non una percentuale per tutta l'Italia, e vale per un solo argomento.

### 3. I servizi che mancano

Una mappa dei comuni senza farmacia, scuola o distributore, con gli abitanti coinvolti. I 463 comuni senza nessuno dei tre sono soprattutto in Piemonte (237) e Lombardia (96); solo per 92 abbiamo un orario degli autobus.

- **Perché conta:** dà un quadro nazionale a chi deve decidere dove portare un servizio, e una base verificabile a chi lo chiede.
- **Da dove:** elenchi ufficiali dei ministeri, che coprono anche i comuni con il sito chiuso.
- **Il limite:** contare per comune non basta. Prima di pubblicare servono le distanze, e per gli autobus «non l'abbiamo» non vuol dire «non c'è».

### 4. Scheda per i comuni

Una pagina che dice che cosa sistemare e come, senza punteggio: un dato vecchio, un file chiuso ai programmi, un bilancio solo in PDF. Vale anche per fornitore: una correzione può aprire molti comuni insieme.

- **Quanto serve:** in 2.440 comuni almeno uno tra bilancio di previsione e rendiconto si trova solo come documento o scansione, non come tabella. Pochi fornitori tengono la maggior parte dei comuni non letti: sei ne avevano 3.077 su 4.250 il 26 dicembre.
- **Chi lo fa già:** l'ANAC controlla gli obblighi con TrasparenzAI; non abbiamo trovato i risultati come dati aperti.
- **Quando:** si può preparare prima; nessun contatto con comuni o fornitori prima del 10 gennaio 2027.

### 5. Chiedi al comune

Per un dato obbligatorio che non si trova, il testo della richiesta già pronto. La invia il cittadino e noi non conserviamo niente. La
[legge](https://www.normattiva.it/uri-res/N2Ls?urn:nir:stato:decreto.legislativo:2013-03-14;33~art5) (d.lgs. 33/2013, art. 5) dà questo diritto a chiunque, senza motivazione, con risposta entro 30 giorni.

- **Il rischio:** un nostro errore di lettura diventerebbe un'accusa ingiusta. Si propone solo per i dati segnati `missing`, dopo aver controllato a mano un campione.

### 6. Calendario dei rifiuti aperto

Il comune compila una tabella e ottiene una pagina, un calendario per il telefono e dati aperti. Oggi l'indice dà il link al calendario di 3.101 comuni, ma quasi sempre è un PDF o un'immagine: un programma non può dire «stasera esce la plastica».

- **Chi lo fa già:** app come Junker, a cui i comuni si abbonano. Non abbiamo trovato un formato aperto comune.
- **Da dove partire:** lo [studio sui rifiuti](../../studies/waste-calendar/README.md), concluso il 28 dicembre 2026.

## Come questo aiuta a informatizzare l'Italia

- **L'indice** mostra dove sono i dati e che cosa non va (usi 1 e 3). Da solo non cambia il lavoro di un comune.
- **Gli strumenti gratuiti** lo cambiano (usi 2, 4 e 6). Il prossimo potrebbe essere per gli orari degli autobus.
- **Le persone** possono chiedere ciò che spetta loro (uso 5).
- **Gli accordi** servono per i siti chiusi: nessun programma può sostituirli.

## Chi paga

**Deciso il 31 dicembre 2026:** tutto ciò che serve ai cittadini è gratis, per sempre. Se un giorno ci sarà una parte a pagamento, sarà per le aziende: avvisi e accesso garantito, mai i dati in sé, che
restano aperti (CC BY 4.0).

Per ora guadagnare **non è un obiettivo**, e non decide l'ordine degli usi. Da sistemare prima, se se ne riparla: un altro sito, perché GitHub Pages
[non ammette attività commerciali](https://docs.github.com/en/pages/getting-started-with-github-pages/github-pages-limits); le licenze delle fonti, che per 20 orari degli autobus su 33 non abbiamo trovato; la parte fiscale.

## Che cosa lasciamo da parte

- **Confrontare i conti dei comuni con i nostri file:** sono quasi tutti PDF. Ci sono già Cruscotto Italia e [Openbilanci](https://fondazione.openpolis.it/en/cosa-facciamo/openbilanci).
- **Mappe nazionali di defibrillatori, Wi-Fi e parcheggi:** abbiamo solo poche zone.
- **Tutto ciò che si regge sul punteggio**, finché resta messo da parte ([roadmap](ROADMAP.md), traguardo 6).

## Prossimi passi

1. Decidere se «come hanno fatto gli altri» diventa un progetto, partendo da pochi argomenti. La prova sulla videosorveglianza è riuscita.
2. Per «trova un dato»: aggiungere i tre link a Cruscotto Italia, scrivere il dizionario, poi disegnare la pagina.
3. Decidere dove vive: le applicazioni stanno in un repository a parte e leggono soltanto l'indice.
