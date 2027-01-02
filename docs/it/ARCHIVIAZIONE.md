# Archiviazione

*Decisa il 2026-12-22, in uso dal 2026-12-23.*
*[English](../STORAGE.md)*

Come l'indice conserva i suoi dati: traguardo 2 della [roadmap](ROADMAP.md).

## La decisione

| Che cosa | Dove | Chi lo scrive |
|---|---|---|
| **Dati raccolti**: censimento, scoperte, schede, link, punteggi, storia | Un database **SQLite**, pubblicato su **GitHub Releases** | Solo l'aggiornamento (`update.yml`) |
| **Codice, catalogo, correzioni** delle persone | File di testo in git | Le persone, con una pull request |
| **Sito, un JSON per comune** | Costruiti dal database a ogni aggiornamento | Nessuno a mano |

Tutti leggono gli stessi dati: la pagina GitHub, il portale, l'API REST, il gioco. Il database non viene mai salvato
in git.

### Perché

Misurato il 2026-12-22:

- 212.799 schede YAML su 236.790 (90%) sono modelli vuoti; 63 sono state verificate da una persona.
- Il 99,4% degli indirizzi nelle schede è anche in `discoveries/`.
- Un aggiornamento aggiunge circa 4 MB alla storia git anche quando cambia poco: in uno sono cambiate 34 schede, ma
  sono state riscritte tutte le 7.893 pagine dei comuni, quasi sempre per la data.
- Il 21 e 22 dicembre la storia è cresciuta di 56–61 MB al giorno, compressi.

### Perché il database non sta in git

GitHub rifiuta i file oltre 100 MB, e git terrebbe ogni versione per sempre. Una release accetta file fino a 2 GB,
senza limiti di spazio totale o di traffico, e le versioni vecchie si possono cancellare.

### A che cosa rinunciamo

- **La storia riga per riga in git.** La sostituisce la tabella `change`.
- **Modificare direttamente una scheda.** Una persona scrive invece una correzione (sotto).
- **Le pagine dei comuni su GitHub.** Le avrà il sito (traguardo 3).

## L'aggiornamento

1. Scarica l'ultimo database; controlla il suo SHA-256 e la versione dello schema.
2. Censimento, scoperta, schede, orari degli autobus, elenchi nazionali, pagine di luoghi ed eventi, controllo dei link: solo ciò che è dovuto. Ogni comando legge tutto il database, con il
   catalogo e le correzioni da git; aggiunge ciò che ha imparato; ricalcola i punteggi; scrive i cambiamenti in
   `change`; e sostituisce il file con uno nuovo, riletto e controllato. Ci mette circa 30 secondi, e ogni versione
   salvata è completa.
3. Confronta la versione nuova con quella pubblicata (sotto), poi la pubblica.
4. Costruisce e pubblica il sito.

Due aggiornamenti non girano mai insieme: lo impedisce già il gruppo `concurrency` del workflow.

**Un giro può durare più di 4 ore**, quindi pubblica anche ogni 20 minuti, quando finisce un passo e mentre lavorano i successivi (i link sono tre passi). Un giro che si ferma perde solo ciò che è venuto dopo; uno che finisce cancella le sue
versioni parziali. Una versione rifiutata da un controllo resta tra i file del giro per 7 giorni.

### Controlli prima di pubblicare

Se uno fallisce, la pubblicazione si ferma, la versione precedente resta l'ultima e si apre una segnalazione:

- `PRAGMA integrity_check` e `PRAGMA foreign_key_check` non trovano niente;
- il database riletto è uguale a ciò che il programma aveva in memoria, campo per campo: comuni, schede, censimento,
  scoperte, link, punteggi e il loro storico. Anche i punteggi ricalcolati dal database sono gli stessi;
- nessun altro ha pubblicato una versione nel frattempo;
- non manca nessun comune, e la versione dello schema è la stessa;
- schede, documenti e link non sono calati di più del 5% rispetto alla versione precedente. Una persona può permettere
  un calo maggiore, per un giro avviato a mano (*Actions → Update → Run workflow*, "allow_drops").

Il 5% è un valore di partenza, da regolare durante la prova.

### Release e copie

- Ogni versione è una nuova release, `data-AAAAMMGG-HHMM`. Resta una bozza finché tutti i file non sono caricati, e
  solo allora diventa l'ultima: nessuno scarica una versione a metà.
- L'ultima versione ha sempre lo stesso indirizzo:
  `https://github.com/italian-open-data/italian-open-data/releases/latest/download/italian-open-data.sqlite.gz`
- File: `italian-open-data.sqlite.gz` e `SHA256SUMS`. I CSV per i fogli di calcolo sono rimandati: si vedrà più avanti.
- Si tengono: tutte le versioni degli ultimi 2 giorni, una al giorno per 30 giorni, una al mese per sempre. Le altre si
  cancellano insieme al loro tag.
- Le release del codice, se ce ne saranno, non vanno segnate come ultime.

GitHub spegne i workflow programmati di un repository pubblico dopo 60 giorni senza attività. L'aggiornamento salva
ancora in git pochi numeri (la pagina principale, due brevi rapporti): conta come attività.

## Le correzioni

Un file per comune, solo per i comuni che ne hanno una: `corrections/071020.yaml`. Il programma non scrive mai questi
file, quindi una pull request non va mai in conflitto con un aggiornamento.

```yaml
istat_code: "071020"
municipality:                    # solo i campi da correggere
  services:
    urban_public_transport: true
datasets:
  A01:                           # la scheda intera, con i campi di schema/dataset.schema.json
    status: published
    landing_page: https://www.example.it/bilanci
    editions:
      - period: "2026"
        distributions:
          - url: https://www.example.it/bilancio-2026.csv
            declared_format: CSV
    curation:
      verified_by: "@nome-su-github"
      verified_on: 2026-12-22
      notes: null
```

- **Una correzione vince** su ciò che ha trovato il programma, e sostituisce la scheda intera di quel dato, come fa
  oggi una scheda verificata.
- **Non nasconde le novità.** Se il programma trova un periodo più recente, la correzione resta e finisce nell'elenco
  delle schede da rivedere.
- **Togliendola**, la scheda torna al programma dall'aggiornamento successivo. Un campo del comune tiene il valore che
  aveva, finché non lo cambia il programma o un'altra correzione.
- **Il sito corretto è quello che il censimento apre**, al posto dell'indirizzo di IndicePA.
- **Sul sito** la pagina di un comune mostra gli indirizzi trovati dall'ultimo censimento, o quelli della scheda dove non
  ha trovato nulla. Un indirizzo passato ad altri (un dominio scaduto) non si mostra mai.

Le prime correzioni sono le 63 schede verificate a dicembre (Foggia, Cerignola, Stornara) e i campi scritti a mano sugli
stessi tre comuni. Il 26 dicembre si sono aggiunti gli indirizzi di Ladispoli, L'Aquila, Rocchetta Nervina, Carinola,
Castelnuovo Cilento e Castelvecchio Subequo.

## Dati personali

Le regole non cambiano: nessun dato personale, mai l'albo pretorio, mai copie dei file dei comuni. Un database con una
storia e copie datate ne richiede altre quattro:

- `change` non contiene mai titoli o nomi di file, solo codici, date, esiti e il numero dell'indirizzo.
- Se dei dati personali entrano per errore, si cancellano le righe, si riscrive il file (`VACUUM`) e si corregge o si
  cancella **ogni copia pubblicata che li contiene**, comprese quelle mensili.
- Un link che nessuna scheda o scoperta elenca più resta fuori dal database, con la sua storia: può essere un documento
  su una persona, tolto nel frattempo.
- Ciò che è stato tolto non deve tornare alla lettura successiva: prima si corregge il filtro che l'ha lasciato passare.

## Lo schema

È la versione 1. I nomi sono in inglese, i codici sono testo (`071020` conserva lo zero), le date sono ISO 8601 in
UTC, gli elenchi sono JSON.

Il codice SQL è in
[`src/ItalianOpenData.Cli/Database/schema.sql`](../../src/ItalianOpenData.Cli/Database/schema.sql), con un commento
dove serve. Il programma costruisce il database da quel file, quindi i due non possono essere diversi.

| Tabella | Che cosa contiene |
|---|---|
| `meta`, `run`, `run_step` | La versione di schema, metodo e catalogo; gli aggiornamenti fatti, e quanto è durato ogni passo |
| `region`, `province`, `municipality` | I luoghi, con popolazione, sito e servizi |
| `dataset` | Una copia del catalogo dei 30 dati attesi |
| `survey` | L'ultimo censimento di ogni comune: piattaforma, e se un programma può leggerla |
| `discovery`, `finding` | L'ultima scoperta di ogni comune, e com'è andata per ogni dato (`finding.read_at`: quando un dato è stato letto da solo, dopo il resto) |
| `edition`, `publication`, `document` | I periodi trovati, le pubblicazioni e i loro file |
| `url` | Ogni indirizzo, scritto una volta sola |
| `record`, `record_file` | Le schede: ciò che dice l'indice, correzioni comprese, e i file da controllare. `held_since`: una lettura ha trovato meno di quanto la scheda elenca; la scheda resta finché una seconda lettura, almeno un giorno dopo, dice lo stesso |
| `link` | L'ultimo controllo di ogni link |
| `transit_feed`, `transit_service` | Gli orari ufficiali degli autobus, e che cosa ognuno ha in ogni comune |
| `transit_realtime` | I dati in tempo reale che vanno con un orario: dove chiederli, e se rispondono |
| `national_source`, `national_count` | Gli elenchi nazionali, e che cosa ha ognuno in ogni comune: quanti abitanti, farmacie e scuole, di chi sono i dati sui rifiuti, quando ha votato, l'ultima relazione sulle multe |
| `service_page` | Le pagine di luoghi ed eventi sui siti dei comuni: dove sono e quanto elencano |
| `service_place` | Dove quei siti parlano del cimitero, della biblioteca, del municipio… |
| `portal`, `portal_page`, `portal_figure` | Che cosa ha un portale nazionale su ogni comune: quante cose, e di quando |
| `score`, `municipality_score` | I punteggi, ricalcolati a ogni aggiornamento |
| `score_history`, `change` | La storia: solo ciò che è cambiato |

Un dato senza riga in `record` è ancora da verificare: i modelli vuoti spariscono. Ogni controllo aggiorna
`link.last_checked_at`; `change` riceve una riga solo quando qualcosa è diverso:

| `entity` | `field` | Quando |
|---|---|---|
| `survey` | `result`, `transparency_platform` | Dal secondo censimento di un comune |
| `edition` | `period` | Un periodo comparso o sparito tra due letture riuscite entrambe |
| `record` | `status`, `period` (l'ultimo), `origin` | Una scheda che compare ha solo lo stato |
| `link` | `outcome`, `sha256` | Dal secondo controllo di un link; il contenuto solo quando si conoscono tutti e due |

Una riga appartiene a un aggiornamento, in `run`; quelle di prima del passaggio non ne hanno. Un aggiornamento senza
`finished_at` si è fermato a metà: ciò che aveva pubblicato resta.

`run_step` dice dove va il tempo di un aggiornamento, dal 24 dicembre 2026: per ogni passo che ha imparato qualcosa, quando è
iniziato e finito, quanto era dovuto, quanto è stato fatto, quanto di questo non ha avuto risposta, e quanto è stato lasciato
stare perché il fornitore rifiuta o non risponde. Un passo che non trova niente da fare non lascia righe. `discover_slow` e `check_slow` sono la lettura delle piattaforme lente e dei loro link, che vanno avanti durante gli altri passi.

### Orari degli autobus

`iod transit` apre i file GTFS elencati in [`catalog/transit-feeds.yaml`](../../catalog/transit-feeds.yaml), solo fonti
ufficiali, conta che cosa coprono e li butta. Il database conserva l'indirizzo da cui recuperarli.

- **Solo autobus**, compresi filobus e corriere: tram, metropolitane, treni e traghetti dello stesso file non si contano.
- **Una fermata conta** se un autobus dell'orario ci si ferma. È del comune che la contiene nei suoi confini, o del più
  vicino entro 300 metri (moli, confini disegnati un po' fuori posto).
- **Una linea** è ciò che chiama così chi pubblica: qualcuno dà un numero a ogni variante del percorso, quindi le linee di
  fonti diverse non si confrontano. È *locale* quando tutte le sue fermate sono in un solo comune.
- **`valid_until`** è l'ultimo giorno con un autobus. Un orario scaduto resta, con la sua data.
- Dopo un errore resta l'ultima lettura riuscita, con la sua data in `read_at`.
- Non hanno punteggio, e `change` non li segue.

Confini: ISTAT, edizione 2026, distribuiti da [openpolis/geojson-italy](https://github.com/openpolis/geojson-italy) con
licenza CC BY 4.0. Si scaricano quando un orario è da leggere, e non si conservano.

#### Dati in tempo reale degli autobus

Qualcuno pubblica anche dove sono adesso i suoi autobus (GTFS-Realtime). L'indice conserva **dove chiederlo, mai la risposta**: `iod transit` interroga
ogni indirizzo una volta per giro, pochi secondi in tutto, legge quanti autobus, corse o avvisi ci sono e l'ora più recente, e butta il resto.

- I comuni sono quelli dell'orario con cui va (`feed_id`).
- **`item_count` 0 non è un guasto**: di notte non ci sono autobus. Una fonte morta si riconosce da un indirizzo che non risponde da un giorno, o la
  cui ora più recente (`data_at`) ha più di un giorno.
- **`open_to_pages`** dice se la pagina di un altro sito può leggerlo nel browser (CORS). Altrimenti serve un programma o un server.
- Un indirizzo che risponde si interroga a ogni giro; uno che fallisce dopo 1 ora, 2, 4… fino a una volta al giorno.
- Un'altra risposta buona non basta per pubblicare una nuova edizione del database, a meno che l'ultimo controllo salvato non abbia 6 ore: un giro che
  non ha altro da dire resta corto.

### Elenchi nazionali

`iod national` apre gli elenchi di [`catalog/national-sources.yaml`](../../catalog/national-sources.yaml), ognuno tenuto da un
ministero o da un ente nazionale per tutto il paese, conta che cosa ha ogni comune e li butta. Una lettura copre tutti i comuni, anche chi ha il
sito chiuso. Un'edizione già letta non si scarica di nuovo.

- **Farmacie**: quelle aperte oggi. Il *dispensario* è un punto più piccolo che dipende da una farmacia.
- **Scuole**: le sedi con lezioni, contate grado per grado; due scuole dello stesso grado allo stesso indirizzo valgono una.
  Restano fuori gli uffici e le scuole negli ospedali e nelle carceri. Le scuole dell'infanzia delle province di Trento e
  Bolzano non sono in nessun elenco del ministero.
- **Rifiuti**: ISPRA ha una riga per ogni comune, quindi non c'è niente da contare: `item_count` dice solo che i dati ci sono e
  `kind` di chi sono. `own`, del comune; `group`, di più comuni insieme; `former`, ancora sotto i comuni che si sono fusi in
  questo. I dati non si conservano: `national_source.municipality_page` è l'indirizzo della pagina di ISPRA su un comune, dove
  `{region}` (due cifre) e `{istat}` (sei) stanno per i suoi codici. Per un `former` quella pagina non c'è.
- **Popolazione**: del file ISTAT sugli abitanti, per età, sesso e stato civile, si tiene solo il totale di ogni comune
  (`residents`): è la cifra del sito, e `municipality.population`, spesso una stima, resta per i comuni che non ci sono.
  Di nati, morti e trasferimenti, solo che ci sono (`own`, `former`).
- **Personale**: del conto annuale si tiene solo quanti dipendenti a tempo indeterminato ha ogni comune a fine anno
  (`employees`). Gli enti hanno un codice del conto annuale, quindi dicono qual è il comune il nome e la regione. Un comune senza riga può avere
  il personale nell'unione di comuni, o non aver inviato i dati: non si dice che non ne ha.
- **Voti**: il Ministero dell'interno ha un file ZIP per ogni giorno di voto, con i risultati di chi ha votato quel giorno. Gli
  altri elenchi hanno un'ultima edizione che sostituisce quella prima; qui ogni giorno dal 2019 si legge una volta, e `edition` è
  l'ultimo in cui c'è il comune. Il suo file è `national_source.address` con quel giorno (`20240609`) al posto di quello in
  `data_date`. I file non hanno codici ISTAT: dicono qual è il comune il nome e la regione, con gli altri nomi di
  `former-codes.yaml`. L'archivio non ha le comunali delle regioni che le organizzano da sé (Valle d'Aosta, Trentino-Alto
  Adige, Friuli-Venezia Giulia, Sicilia), e gli mancano alcune regionali (Marche, Molise, Sardegna): le più recenti lì non sono sempre le
  ultime che si sono tenute.
- **Multe stradali**: il Ministero dell'interno non ha un file con tutti i comuni, solo una pagina per ognuno, che si trova con un codice suo. I
  codici stanno in un file; `national_count.code` è quello del comune, per `{code}` in `national_source.municipality_page`. Di una pagina si
  tengono solo quanti anni hanno una relazione (`report`) e l'ultimo (`edition`). `national_count.read_at` dice quando è stata letta: se manca, il conto non dice ancora niente.
- **Progetti digitali**: il Dipartimento per la trasformazione digitale pubblica su GitHub, ogni giorno allo stesso indirizzo, i progetti del PNRR che ha
  finanziato. Di ogni comune si tiene solo quanti sono conclusi e pagati (`project_paid`) e quanti non ancora pagati (`project_running`); quelli a cui ha rinunciato restano
  fuori. L'indirizzo non nomina un'edizione, quindi il file si apre ogni volta che è dovuto, e `data_date` è l'ultimo giorno che contiene. I codici vengono da IndicePA,
  che dà a Caines quello di Rifiano: perciò dentro una provincia decide il nome dell'ente.
  Dà anche il codice di Roma a un'associazione di comuni montani: vale l'ente con il codice di un comune (`c_h501`).
- **Distributori di carburante**: il Ministero delle imprese aggiorna ogni giorno, allo stesso indirizzo, l'elenco dei distributori che devono comunicargli i prezzi. Si tiene quanti
  sono sulle strade (`fuel_station`) e in autostrada (`motorway_fuel_station`); i prezzi sono in un altro file della stessa pagina. Non ci sono codici ISTAT: dice qual è il
  comune il nome, e la posizione quando due comuni si chiamano allo stesso modo o il nome è vecchio. `data_date` è il giorno scritto nella prima riga del file.
- **Contratti sopra le soglie europee**: non c'è un file. Alla ricerca aperta della gazzetta europea degli appalti (TED) si chiedono i bandi e gli esiti dell'ultimo anno in cui compra uno dei nostri comuni, 600 alla volta, con il codice fiscale che dà IndicePA. Si tiene quanti bandi e quanti esiti, con il codice fiscale per il collegamento; nessun avviso, importo o nome. Un avviso di più enti insieme conta per ciascuno. Nessun avviso non vuol dire nessun contratto: i più piccoli lì non ci sono.
- **ZTL**: il Ministero dei trasporti pubblica ogni gennaio un PDF con una riga per ogni comune che può controllare la ZTL con le telecamere. Il testo lo estrae un piccolo lettore nostro; basta per una pagina fatta con un programma di scrittura, non per una scansione. Si tiene solo il fatto di esserci (`traffic_cameras`). L'elenco è compilato a mano: i nomi scritti male sono in `former-codes.yaml`, e una provincia sbagliata non conta quando un solo comune ha quel nome. Non esserci non è una risposta: la ZTL possono controllarla i vigili.
- **Mercati**: solo la Lombardia, l'unica regione il cui elenco può essere letto da un programma. Si tiene quanti hanno un giorno (`market`) e quanti no (`market_undated`); luoghi, giorni e orari stanno dietro il collegamento, che chiede alla Regione le righe di quel comune. `data_date` è il giorno che il sito dà al file. `national_source.region` è l'unica regione di cui parla un elenco: fuori da lì, e per un comune che non c'è, non lo sappiamo.
- **Wi-Fi**: solo il Friuli-Venezia Giulia. La Regione dice ogni notte come sta ogni punto: si tiene quanti hanno un apparecchio che funziona (`hotspot_working`), quanti hanno solo apparecchi con problemi (`hotspot_faulty`) e di quanti non conosce lo stato (`hotspot_unknown`), al giorno di `data_date`. Il comune è quello del codice catastale nel nome del punto (se non è di un'altra regione: qualcuno è scritto male), altrimenti dell'indirizzo, altrimenti della posizione, che ogni tanto è sbagliata.
- **Defibrillatori**: solo la provincia di Bolzano. Si tiene quanti sono raggiungibili a ogni ora (`defibrillator_always`) e quanti non hanno un orario indicato (`defibrillator`). Il file non ha una data: `data_date` è nullo e il sito dice il giorno in cui l'abbiamo letto. I comuni sono scritti in molti modi, qualche volta in tedesco: quando il nome non è fra i nostri decide la posizione.
- **Parcheggi**: solo la provincia di Bolzano. Si tiene quante aree hanno detto i posti liberi nell'ultima settimana (`parking`), mai quanti posti: chi li vuole li chiede all'indirizzo ([TEMPO-REALE.md](TEMPO-REALE.md)). Il comune è quello della posizione. Un parcheggio con più ingressi o piani può essere più aree.
- **Colonnine di ricarica**: solo le reti che le pubblicano (Neogy, Route220), ovunque siano. Si tiene quanti posti hanno detto le prese libere nell'ultima settimana (`charging_station`), mai quante prese. Alcune reti elencano ogni colonnina, altre ogni presa: ciò che sta entro una decina di metri conta una volta. Non esserci non è una risposta: possono esserci altre reti.
- **Redditi**: il Dipartimento delle Finanze pubblica ogni primavera un file ZIP con i redditi dichiarati in ogni comune. Si tiene solo quanti contribuenti ci sono (`taxpayers`); i redditi sono nel file.
- **Zone sismiche**: la Protezione Civile raccoglie le zone decise dalle Regioni, da 1 (la più pericolosa) a 4. La zona è il `kind` (`seismic_zone_2`), senza le lettere che alcune Regioni aggiungono («2A», «3S»); un comune in due zone ha due righe. `data_date` è l'ultimo giorno del mese scritto nel nome del file.
- **Ospedali**: dai posti letto al 1° gennaio, del Ministero della Salute. Si tiene quante sedi sono del servizio pubblico (`hospital`) e quante sono case di cura private accreditate (`accredited_clinic`): un ospedale con più sedi conta in ognuna. Il ministero ha una pagina per ogni anno, che la mappa del suo sito elenca, e solo quella pagina dice dov'è il file (`edition_page` e `file_pattern` nel catalogo). Le cliniche private fuori dal servizio pubblico non ci sono.
- **Banda larga**: ogni trimestre AGCOM fa una pagina per i programmi che porta a un file con tutti i comuni. Si tiene solo che il comune c'è (`broadband`): quante famiglie sono raggiunte dalla fibra è nel file. `data_date` è la fine del trimestre che la pagina nomina.
- **Calendari dei rifiuti**: non un elenco solo, ma le pagine dei gestori della raccolta (sezione `calendars` del catalogo), ognuna con i calendari di decine di comuni. Per ogni comune (`calendar`): quanti sono, di che anno (`edition`, il suo ultimo giorno; vuoto quando la pagina non lo dice) e, in `code`, che cosa mettere al posto di `{code}` nella `municipality_page` del gestore. Una città con un calendario per zona non ha `code`: la pagina con tutti è `landing_page`. Fra i calendari di due anni si tiene quello valido oggi. La pagina si rilegge ogni volta che tocca. Non avere una riga non è una risposta: il gestore può essere uno che non leggiamo. Teknoservice ha una pagina per ogni comune, elencata nelle mappe del suo sito. Quella pagina può parlare anche del centro di raccolta (`recycling_centre`) e degli avvisi (`waste_notices`): si tiene solo l'indirizzo di ogni parte, con la sua àncora in `code`, mai gli orari. `waste_page` è una di queste pagine senza calendario, o non ancora letta: un link, che non conta come il dato. Ogni pagina si legge una volta al mese; `read_at` dice quando.
- **Un file che non si riesce a leggere**, spesso una pagina di errore mandata al suo posto, si richiede dopo un giorno, poi due, quattro, e mai più di una settimana; restano i numeri dell'ultima lettura buona.
- **Nessuna riga**, per un elenco con un `read_at`, vuol dire che lì l'elenco non ne ha; per i costi dei rifiuti, che ISPRA non li ha. Fanno eccezione due comuni nati da una
  parte di un altro, Mappano e Misiliscemi: un elenco può contare ancora le loro con il comune che hanno lasciato.
- **Codici vecchi**: i ministeri continuano a usare codici cambiati o di comuni che si sono fusi.
  [`catalog/former-codes.yaml`](../../catalog/former-codes.yaml) dice quale comune sono oggi. `items_elsewhere` conta ciò che
  non ha trovato posto.
- **Persone**: i file hanno anche nomi (pure di chi gestisce una farmacia o un distributore) e codici fiscali o partite IVA. Il programma non guarda mai quelle colonne. Quelli dei voti
  hanno nomi e date di nascita dei candidati: vale lo stesso.
- Dopo un errore, o un file con meno di metà di ciò che aveva l'edizione prima, resta l'ultima lettura buona.
- Non hanno punteggio, e `change` non li segue.

### Luoghi ed eventi

`iod services` trova nella pagina iniziale di un comune i link ai suoi *Luoghi* (dato B04) e ai suoi *Eventi* (B07), apre le due pagine ogni 30
giorni e conta che cosa elencano. Tabella `service_page`, una riga per ogni comune e dato:

- **Mai che cosa elencano**, solo dov'è la pagina e quanto c'è: nessun nome di luogo, nessun titolo di evento.
- **I luoghi che la gente cerca** hanno il loro indirizzo, in `service_place`: cimitero, biblioteca, municipio, centro di raccolta, impianti sportivi, museo, teatro, parco. OpenCity dà i suoi luoghi con l'API dei dati aperti che il suo robots.txt permette, una richiesta ogni cento; ComWeb li tiene nelle pagine "Cultura", "Sport" e "Cosa vedere".
  `url` è la scheda del luogo; quando sono più di uno, la pagina del tipo, o l'elenco. `item_count` è vuoto quando il sito ne mostra solo alcuni. Il tipo si riconosce da come
  comincia il nome («Chiesa del cimitero» è una chiesa); il nome e gli orari non si conservano. Arrivano dalla pagina che si apre comunque; a un sito WordPress, la cui
  pagina mostra solo i primi, si chiede anche l'elenco che prepara per i motori di ricerca: una richiesta in più, due al massimo.
- `is_total` vale 1 quando è la pagina a dire quanti sono («27 luoghi trovati»); con 0, `item_count` è ciò che mostra la prima schermata, e possono essere di più.
- `outcome` è `found` (trovato); `empty`, quando la pagina dice di non avere niente: per gli eventi il sito scrive che forse non c'è nulla da pubblicare, per i
  luoghi che mancano; `unclear`, quando non si è riconosciuto niente, spesso perché la pagina è riempita da JavaScript; `no_link`, quando la pagina iniziale non ha il link.
- **Solo il sito del comune**, e solo se all'ultimo censimento la pagina iniziale si apriva; robots.txt è rispettato. La pagina iniziale si apre per trovare i
  link, e poi solo quando uno manca o non funziona più.
- Dopo un errore resta l'ultima lettura buona, con il suo `read_at`. Non hanno punteggio, e `change` non le segue.
- **Il calendario dei rifiuti** (B03) sta nella stessa tabella, ma non ha un posto fisso: può essere una pagina, un avviso o un file. La ricerca chiede al
  sito gli indirizzi che elenca per i programmi (`sitemap.xml`, o la ricerca di WordPress), poi segue solo i link che parlano di rifiuti: una decina di
  richieste per comune, due al massimo sul sito del gestore a cui il comune rimanda. Il file non si apre mai: `url` è il file, o la pagina quando ne ha
  diversi; `year` è l'anno scritto nel titolo o nel link, vuoto quando non lo dicono; `item_count` quanti file di quell'anno ha la pagina. `no_link`
  vuol dire cercato e non trovato, `empty` una pagina con il titolo e niente dentro. Un calendario di quest'anno si riapre soltanto, una richiesta, fino
  a dicembre, quando esce il successivo. Un mese dopo la fine del suo anno conta come scaduto. Gli elenchi dei gestori («Calendari dei rifiuti», sopra) restano accanto.
- **Il centro di raccolta e gli ingombranti** si cercano nello stesso giro, con al massimo cinque richieste in più (e tre della ricerca, nei siti WordPress): due righe di `service_place` con il
  dataset B03, `recycling_centre` e `bulky_waste`, che ci sia o no il calendario. Una pagina vale se dice dov'è il centro o quando apre; chiusure, regolamenti e
  inaugurazioni non valgono, e la pagina di qualcun altro deve nominare il comune. Non si conservano né gli orari né la via: `year` è l'anno di un avviso, null per una pagina
  stabile, e dopo cinque anni un avviso si lascia. A ogni visita si riaprono quelli trovati prima. Regole e risultati: [lo studio](../../studies/waste-places/README.md), in inglese.

### Portali nazionali

[`catalog/portals.yaml`](../../catalog/portals.yaml) elenca i portali che raccolgono i dati di più enti, comune per comune: oggi Cruscotto
Italia, di AgID. Mentre un aggiornamento fa il resto, il programma apre il file che il portale ha per ogni comune, uno ogni due secondi, ognuno
una volta ogni 30 giorni.

- `portal`: una riga per portale, con l'ultimo tentativo e il suo errore. `portal_page`: quando è stato letto il file di un comune.
- `portal_figure`: una riga per ogni dato che ha lì, con `item_count` (quanti contratti, immobili, ospedali; vuoto quando non è una cosa che si
  conta) e `period` (l'ultimo anno, mese o giorno). **Un comune con un `portal_page` e senza riga per un dato lì non ne ha**,
  a meno che `reader_version` sia più basso del `since` di quel dato nel catalogo: allora non è ancora stato cercato, e lo sarà alla prossima lettura.
- **Mai i dati**: il resto del file, che nomina anche persone, non viene tenuto.
- I conti sono quelli degli elenchi nel file, non quelli del suo riassunto, che possono essere diversi.
- Quando il portale rifiuta, chiede di rallentare o sbaglia cinque volte di fila, la lettura si ferma; quello che si sapeva resta.
- Non hanno punteggio, e `change` non li segue: non dicono che il comune pubblichi quei dati.

### Versioni dello schema

Le tabelle e le colonne sono il contratto pubblico (vedi *Decisione: l'indice resta indipendente* in
[VISIONE.md](VISIONE.md)).

- `PRAGMA user_version` contiene il numero. Un programma che legge il database lo controlla, e si ferma se non lo
  conosce.
- Una tabella o una colonna nuova non cambia il numero: le colonne si leggono per nome, mai per posizione con
  `SELECT *`.
- Togliere o rinominare qualcosa, o cambiarne il significato, alza il numero e viene annunciato prima.

## Il peso

Misurato il 2026-12-22 su tutti i dati del repository. Ci mette circa 30 secondi.

| | Database | Compresso |
|---|---|---|
| Oggi: 2.174 comuni scoperti, 279.416 file elencati | 212 MB | 30 MB |
| 5.000 comuni (proiezione) | circa 450 MB | circa 65 MB |
| Tutti i 7.893 (proiezione) | circa 700 MB | circa 105 MB |

Le proiezioni suppongono che i prossimi comuni pubblichino quanto quelli già letti. Quasi metà del peso sono gli
indirizzi. Registrare solo i cambiamenti tiene piccola la storia: gli 83.390 controlli della prima settimana danno 212
righe di `change`, perché la maggior parte dei link è stata controllata una volta sola; 107.768 righe di storia dei
punteggi diventano 33.898.

## Chi legge che cosa

- **Il sito** si costruisce dal database: statistiche, classifiche, una pagina per comune, un piccolo indice per la
  ricerca.
- **Il browser** non può leggere direttamente i file di una release (GitHub non lo permette agli altri siti), quindi
  ciò che serve alle pagine e al gioco si pubblica con il sito: `api/v1/comuni/071020.json`.
- **L'API REST** scarica il database sul proprio server e lo apre in sola lettura.
- **Le persone** aprono il database con qualsiasi programma per SQLite.

I siti GitHub Pages arrivano a 1 GB, e il 21 dicembre il sito era di 279 MB: i JSON vanno misurati prima di aggiungerli.

## I passi

| # | Passo | Fatto quando | Stato |
|---|---|---|---|
| 1 | Questo documento | È unito a `main` | fatto, 2026-12-22 |
| 2 | L'aggiornamento costruisce anche il database dai file di oggi e lo pubblica. Nient'altro cambia | Per una settimana lo pubblica senza fallimenti | fatto, 2026-12-22 (settimana abbreviata) |
| 3 | Confrontare il database con i file, a ogni aggiornamento | Una settimana senza differenze in conteggi, schede, link e punteggi | fatto, 2026-12-23 (settimana abbreviata) |
| 4 | Il passaggio: l'aggiornamento scrive nel database; sito e punteggi lo leggono; le correzioni si leggono da `corrections/` | Il sito è uguale prima e dopo | fatto, 2026-12-23 |
| 5 | Pulizia: `territories/`, `discoveries/`, `scores/`, `state/`, `observations/` e `survey/latest.json` escono da git | L'aggiornamento non salva più dati in git | fatto, 2026-12-23 |

Il passo 4 è stato fatto in tre parti: il sito e i suoi punteggi dal database, uguale su tutti i 15.803 file a quello
costruito dai file; le correzioni in file propri; la raccolta che scrive nel database. Prima dell'ultima, tutte le 29.592
schede del programma sono state rifatte dalle scoperte dal vecchio programma e dal nuovo, ed erano uguali.

- I vecchi file, com'erano al passaggio, restano nella storia di git: [commit `8db200a123`](https://github.com/italian-open-data/italian-open-data/tree/8db200a1234f69d2607ab927a9769428b2b9d680). Il programma di quel
  commit li sa ancora leggere, e costruirne il database (`iod import`): il passaggio si può annullare.
- `survey/provinces-to-add.txt`, la coda, resta in git: la scrivono le persone.
- Il README principale oggi elenca tutti i comuni: diventa breve, e la classifica resta sul sito.
- La storia git già scritta non si riduce. Riscriverla non è previsto: romperebbe ogni clone e ogni link.
- `Microsoft.Data.Sqlite` funziona con Native AOT, ma SQLite è un file accanto al programma (`libe_sqlite3.so`):
  l'aggiornamento deve tenerli insieme quando conserva il binario.
