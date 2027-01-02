# Il file di un comune

*[English](../MUNICIPALITY-FILE.md)*

Tutto quello che l'indice sa dei dati di un comune sta in un file, per app, mappe e per il gioco:

`https://italian-open-data.github.io/italian-open-data/data/municipalities/<codice ISTAT>.json.gz`

Cerignola, per esempio, è `071020`. È JSON compresso con gzip, e qualunque pagina web può leggerlo ([un esempio](TEMPO-REALE.md#come-trovare-quelli-di-un-comune)). Contiene indirizzi, mai documenti; delle
pubblicazioni che nominano persone, solo il numero.

## Chiuso, mancante e non ancora letto sono cose diverse

**Solo `missing` è una mancanza del comune.** Tutto il resto dice che cosa non abbiamo potuto vedere, o che forse non c'è nulla da pubblicare. Chi mostra i dati deve tenerli distinti.

## Il comune

| Campo | Che cosa dice |
|---|---|
| `schema_version` | La versione di questo formato. Sale quando un campo cambia significato o sparisce; campi nuovi si possono aggiungere in ogni momento |
| `istat`, `name`, `province`, `region`, `size` | Di quale comune si tratta |
| `website`, `transparency_section` | I suoi indirizzi |
| `reading` | Com'è finita l'ultima lettura: `result`, `last_attempt` (UTC) e `reasons`, il motivo principale per primo, ognuno con chi deve agire (`remedy`) |
| `datasets` | Una voce per ogni dato del [catalogo](../../catalog/expected.yaml) |

```json
"reading": {
  "result": "no_answer",
  "last_attempt": "2026-12-26T05:12:40Z",
  "reasons": [{ "reason": "unreachable", "remedy": "ask_permission" }]
}
```

| `result` | |
|---|---|
| `full` | Letto: una risposta certa per ogni dato obbligatorio, e nessuno ancora da cercare |
| `partial` | Letto, ma alcune risposte non sono certe |
| `almost_nothing` | Letto, e al massimo 2 dati obbligatori trovati; al nostro lettore può essere sfuggito qualcosa |
| `blocked` | Il sito o la sua sezione trasparenza non lascia entrare i programmi |
| `no_answer` | Il sito non risponde ai nostri server, o risponde con un errore |
| `not_yet_read` | In coda, o su una piattaforma che non sappiamo ancora leggere |

| `reason` | |
|---|---|
| `robots_txt` | robots.txt vieta i programmi |
| `anti_bot` | Una pagina anti-bot al posto del contenuto |
| `refused` | Il server rifiuta la richiesta |
| `rate_limited` | Il server dice che chiediamo troppo |
| `not_found` | L'indirizzo non porta a nulla |
| `no_transparency_link` | La pagina iniziale non ha un link alla sezione trasparenza che un programma possa seguire |
| `unreadable` | Il file è vuoto, rovinato, o al suo posto c'è una pagina web |
| `unknown_platform` | Non conosciamo la piattaforma del sito |
| `no_adapter` | Conosciamo la piattaforma, ma non sappiamo ancora leggerla |
| `server_error` | Il server risponde con un errore |
| `unreachable` | Nessuna risposta, o la connessione viene chiusa |
| `incomplete` | La pagina è arrivata, ma incompleta |
| `queue` | Nella nostra coda |
| `unclear` | Alcune sezioni non sono state capite |
| `new` | Alcuni dati sono entrati nel catalogo dopo l'ultima lettura: li cerchiamo alla prossima |
| `unchecked` | Alcuni file sono ancora da controllare |

Un motivo che comincia con `files_` riguarda i file, non il sito: `files_robots_txt` vuol dire che la maggior parte dei file controllati è vietata dal robots.txt.

| `remedy` | |
|---|---|
| `ask_permission` | Il comune, o il suo fornitore, deve aprire ai programmi |
| `fix_site` | Il comune deve correggere il sito |
| `our_work` | Tocca a noi |
| `wait` | Nessuno: riproviamo noi |

## Ogni dato

| Campo | Che cosa dice |
|---|---|
| `id` | Il codice nel catalogo: A è ciò che la legge rende obbligatorio, B i servizi, C ciò che pubblicano altri enti |
| `state` | Che cosa ne sappiamo, in una parola: la tabella qui sotto |
| `reason` | Solo quando nessuno ha potuto cercarlo: uno dei motivi qui sopra |
| `only_if_any` | `true` quando è dovuto solo se il caso esiste (un paese può non avere società partecipate) |
| `status` | La risposta più generale dell'indice: `published`, `missing`, `to_verify`, `unreadable`, `not_applicable`. Per mostrare i dati si usa `state` |
| `link` | L'indirizzo migliore da aprire |
| `latest`, `expected`, `best_format` | L'ultimo periodo che si apre, quello che ci aspettiamo, il formato migliore |
| `search` | Che cosa ha trovato il programma nella sezione del sito |
| `editions`, `other_sources` | Ogni file, con il suo ultimo controllo |
| `national` | Che cosa hanno qui gli elenchi nazionali e regionali. Per i rifiuti (B03) in `counts` c'è `calendar` o `waste_page`: il gestore ha una pagina sul comune, ma senza calendario o non ancora letta; allora `sources` è vuoto. `links`, quando quella pagina li ha: il centro di raccolta (`place`) e gli avvisi (`notices`) |
| `sources` | **Tutte le fonti dove oggi il dato si può aprire o consultare**, prima le nostre: la tabella qui sotto. Vuoto quando non ce n'è nessuna |
| `portal` | La pagina di un portale nazionale: `name`, `url`, che cosa contiene (`holds`), `source` (chi produce i dati), `license`. C'è anche quando non abbiamo ancora letto che cosa ha, o quando qui non ha niente: in `sources` c'è solo quello che si può consultare. Non cambia mai `state` |
| `service_page` | La pagina del suo sito che ne parla. Per i rifiuti (B03) anche `links`, che ci sia o no il calendario: il centro di raccolta (`place`) e come si ritirano gli ingombranti (`bulky_waste`); `year` è l'anno di un avviso, e una pagina stabile non ce l'ha |
| `realtime` | I dati dal vivo: [TEMPO-REALE.md](TEMPO-REALE.md) |

| In `sources` | |
|---|---|
| `name`, `publisher` | Un nome breve per un'etichetta ("SIOPE"), e chi pubblica i dati |
| `kind` | `municipality` (il comune), `other` (un altro sito), `timetable` (orari), `live` (tempo reale), `list` (un elenco nazionale o regionale), `portal` (un portale) |
| `via` | Il portale attraverso cui ci si arriva, quando non è una fonte diretta. **Non vuol dire che il comune pubblichi i dati** |
| `state` | `ok`, `unchecked`, `closed`, `expired`, come nella tabella qui sotto |
| `count`, `period`, `format`, `license`, `says` | Quante cose, di quando, in che formato, con che licenza, e che cos'è a parole; solo quello che si sa |
| `stops`, `lines`, `valid_until` | Di un orario degli autobus (B01): quante fermate ci sono nel comune, quante linee ci passano, e il suo ultimo giorno |
| `zones` | La zona sismica (C18), da 1 a 4: un elenco, perché qualche comune è in due |
| `links` | Gli indirizzi, ognuno con il suo `kind`: `timetable` (B01: dove una persona legge gli orari), `file`, `place` (B04: la pagina di un luogo, vedi sotto; B03: il centro di raccolta, sulla pagina del gestore dei rifiuti o sul sito del comune), `notices` (B03: gli avvisi del gestore, per esempio i giorni degli ingombranti), `bulky_waste` (B03: come si ritirano gli ingombranti), `page` (per consultarlo), `json` (un programma lo legge direttamente, anche da una pagina web), `list` (tutta l'Italia), `live` |
| `links` di un `place` | `place`, il tipo: `cemetery`, `library`, `town_hall`, `recycling_centre`, `sports`, `museum`, `theatre`, `park`; `text`, la parola da mostrare; `count`, quanti sono, solo quando il sito lo dice. L'indirizzo è la pagina di quel luogo; quando sono più di uno, la pagina del tipo o l'elenco intero. Non diamo né nomi né orari: li legge chi apre la pagina, se il comune li ha scritti |

Un dato è consultabile quando `sources` non è vuoto; se lo pubblica il comune lo dice `state`.

| `state` | Che cosa vuol dire | In breve |
|---|---|---|
| `available` | Almeno un file o una fonte ufficiale si apre | c'è |
| `unchecked` | Trovato, i file sono ancora da controllare | c'è |
| `closed` | Trovato, ma nessun file si apre; ogni file dice perché in `outcome` | c'è, ma chiuso |
| `expired` | Trovato, ma il suo ultimo giorno è passato (orari, dati dal vivo) | vecchio |
| `no_period` | Trovato, ma senza un file o un periodo chiaro | c'è, poco chiaro |
| `missing` | Cercato, e non c'è: la sezione è vuota, o una persona l'ha cercato invano | **una mancanza** |
| `may_be_none` | La sezione è vuota, e forse non c'è nulla da pubblicare | non è una mancanza |
| `nothing_recent` | La sezione elenca solo cose vecchie, e forse non c'è nulla di nuovo da pubblicare | non è una mancanza |
| `none_listed` | L'elenco nazionale è stato letto, e qui non ha nulla | qui nulla, per quell'elenco |
| `not_applicable` | Non si applica a questo comune | non è una mancanza |
| `not_recognised` | La sezione elenca qualcosa, ma niente di riconosciuto come questo dato | non lo sappiamo |
| `section_not_found` | Non abbiamo trovato una sezione con quel nome | non lo sappiamo |
| `section_unreadable` | La pagina della sezione non si è lasciata leggere | non lo sappiamo |
| `not_in_timetables` | Non è nelle fonti raccolte finora; possono essercene altre | non lo sappiamo |
| `unreadable` | Il sito è chiuso: nessuno ha potuto guardare; vedi `reason` | non lo sappiamo |
| `not_searched` | Nessuno ha ancora cercato; `reason` dice perché. Senza `reason`, il programma non ha ancora una fonte per questo dato qui | non lo sappiamo |
