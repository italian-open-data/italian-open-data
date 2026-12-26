# A che cosa servono i dati che raccogliamo?

*Studio del 26 dicembre 2026: aggiorna le idee di [VISIONE.md](VISIONE.md). Niente è da costruire finché non viene scelto. [English](../DATA-USES.md)*

## L'obiettivo

> Se un dato è pubblico e informativo, lo trovi qui.

- **Pubblico:** viene da una fonte ufficiale e non contiene dati personali.
- **Informativo:** risponde a una domanda concreta, per esempio «quanto spende il mio comune?».
- **Lo trovi:** chi cerca «bilancio Cerignola» arriva all'indirizzo giusto senza sapere quale ente lo tiene.
- **Qui:** diamo l'indirizzo, non una copia. Se il dato è chiuso o non si trova, lo diciamo e spieghiamo perché.

È l'obiettivo a cui tendere, non una promessa già mantenuta: 4.250 comuni su 7.894 non sono ancora letti.

## Che cosa è cambiato: Cruscotto Italia

Da giugno 2026 AgID pubblica [Cruscotto Italia](https://cruscotto-italia.dati.gov.it/): una scheda per ogni comune con i dati delle banche dati nazionali, gratis e
senza registrazione. Ha pagine, un file JSON per comune e un accesso per gli assistenti AI ([come funziona](https://cruscotto-italia.dati.gov.it/about.html)).

| Dati | Cruscotto Italia | Il nostro indice |
|---|---|---|
| Popolazione, rifiuti prodotti, scuole, farmacie, carburanti | Sì | Sì |
| Contratti ANAC, incassi e pagamenti, opere pubbliche, consumo di suolo | Sì | No, o solo in piccola parte |
| Documenti obbligatori sui siti dei comuni | Non trovati | Sì, nei comuni letti |
| Che cosa è chiuso, vecchio o illeggibile, e perché | Non trovato | Sì |
| Autobus, elezioni, multe | Non trovati | Sì |

Il confronto si basa sulle sue pagine, sul suo indice dei contenuti e su un solo file, quello di Cerignola.

**Deciso il 26 dicembre 2026:** teniamo anche i dati che abbiamo in comune, quando riusciamo a recuperarli, e usiamo Cruscotto Italia come le altre fonti. Come leggerlo
si decide insieme alla raccolta dei dati, non in questo studio.

**Conseguenza:** non serve rifare una scheda con i numeri di ogni comune, né un assistente AI generale. Serve far trovare ciò che è sparso e aiutare ad aprire ciò che manca.

## Gli usi proposti, in ordine

| # | Uso | A chi serve | I dati ci sono? | Fatica |
|---|---|---|---|---|
| 1 | **Trova un dato** | Tutti | In gran parte | Media |
| 2 | **Scheda per i comuni** | Comuni e fornitori | Sì, per 3.644 comuni; per gli altri, il motivo per cui non si leggono | Media |
| 3 | **Chiedi al comune** | Cittadini, giornalisti | In parte | Piccola, dopo la 2 |
| 4 | **Calendario dei rifiuti aperto** | Cittadini, piccoli comuni | Quasi per nessuno | Media o grande |

### 1. Trova un dato

Una ricerca per comune e per bisogno, con parole comuni: «bilancio», «autobus», «farmacie». Ogni risposta dice dove sta il dato, di chi è, di quando è e in che formato; oppure perché non c'è.

- **Da dove:** il [file di ogni comune](FILE-DEL-COMUNE.md), che distingue già tra chiuso, mancante e non ancora letto, e gli indirizzi di Cruscotto Italia.
- **Senza server:** una pagina statica. Una pagina web può leggere direttamente anche il file di Cruscotto Italia (provato su Cerignola).
- **Da studiare:** quali parole usano le persone per ciascun dato del catalogo.

### 2. Scheda per i comuni

Una pagina che dice che cosa sistemare e come, senza punteggio: un dato vecchio, un file chiuso ai programmi, un bilancio solo in PDF. Vale anche per fornitore: una correzione può aprire molti comuni insieme.

- **Quanto serve:** in 2.394 comuni almeno uno tra bilancio di previsione e rendiconto si trova solo come documento o scansione, non come tabella. Sei fornitori tengono 3.077 dei 4.250 comuni non letti.
- **Chi lo fa già:** l'ANAC controlla gli obblighi con TrasparenzAI; non abbiamo trovato i risultati come dati aperti.
- **Quando:** si può preparare prima; nessun contatto con comuni o fornitori prima del 10 gennaio 2027.

### 3. Chiedi al comune

Per un dato obbligatorio che non si trova, il testo della richiesta già pronto. La invia il cittadino e noi non conserviamo niente. La
[legge](https://www.normattiva.it/uri-res/N2Ls?urn:nir:stato:decreto.legislativo:2013-03-14;33~art5) (d.lgs. 33/2013, art. 5) dà questo diritto a chiunque, senza motivazione, con risposta entro 30 giorni.

- **Il rischio:** un nostro errore di lettura diventerebbe un'accusa ingiusta. Si propone solo per i dati segnati `missing`, dopo aver controllato a mano un campione.

### 4. Calendario dei rifiuti aperto

Il comune compila una tabella e ottiene una pagina, un calendario per il telefono e dati aperti. Oggi l'indice ha il calendario di un solo comune.

- **Chi lo fa già:** app come Junker, a cui i comuni si abbonano. Non abbiamo trovato un formato aperto comune.
- **Prima:** aspettare i risultati dello [studio sui rifiuti](../../studies/waste-calendar/README.md).

## Come questo aiuta a informatizzare l'Italia

- **L'indice** mostra dove sono i dati e che cosa non va (uso 1). Da solo non cambia il lavoro di un comune.
- **Gli strumenti gratuiti** lo cambiano (usi 2 e 4). Il prossimo potrebbe essere per gli orari degli autobus.
- **Le persone** possono chiedere ciò che spetta loro (uso 3).
- **Gli accordi** servono per i siti chiusi: nessun programma può sostituirli.

## Che cosa lasciamo da parte

- **Confrontare i conti dei comuni con i nostri file:** sono quasi tutti PDF. Ci sono già Cruscotto Italia e [Openbilanci](https://fondazione.openpolis.it/en/cosa-facciamo/openbilanci).
- **Mappe nazionali di defibrillatori, Wi-Fi e parcheggi:** abbiamo solo poche zone.
- **Tutto ciò che si regge sul punteggio**, finché resta messo da parte ([roadmap](ROADMAP.md), traguardo 6).

## Prossimi passi

1. Rifare i conti dopo la rilettura attesa per il 28 dicembre: i numeri di questa pagina vengono dal database `data-20261226-1036`.
2. Disegnare «trova un dato» su un solo comune, con dieci domande vere di un cittadino, e vedere a quante risponde.
3. Decidere dove vive: le applicazioni stanno in un repository a parte e leggono soltanto l'indice.
