# Dati in tempo reale: quali ci sono e come recuperarli

*[English](../REAL-TIME.md)*

Alcuni dati pubblici cambiano di minuto in minuto: dove sono gli autobus, quanti posti ha ancora un parcheggio, se una colonnina è libera. **L'indice non li contiene**: dice chi li
pubblica, dove chiederli, con quale licenza, in quali comuni e se la fonte risponde. **Chi li usa li chiede alla fonte**, quando gli servono: un gioco, una mappa,
un'app. Una nostra copia sarebbe vecchia prima che qualcuno la leggesse.

## Quali ci sono

Controllati il 26 dicembre 2026. L'elenco di oggi è nell'indice: vedi [come trovarli](#come-trovare-quelli-di-un-comune).

**Autobus** (dato B02), dalla localizzazione dei mezzi delle aziende:

| Dove | Comuni | Che cosa, e dove chiederlo | Formato | Licenza | Una pagina web può leggerlo |
|---|---|---|---|---|---|
| Alto Adige | 126 | [posizioni](https://gtfs.api.opendatahub.com/v1/realtime/sta-time-tables/vehicle-positions), [ritardi](https://gtfs.api.opendatahub.com/v1/realtime/sta-time-tables/trip-updates), [avvisi](https://gtfs.api.opendatahub.com/v1/realtime/sta-time-tables/service-alerts) | JSON | CC0 | **sì** |
| Toscana (Autolinee Toscane) | 300 | [posizioni](https://regionetoscana.smartregion.toscana.it/mobility/artifacts/gtfs-rt/vehicle-positions), [ritardi](https://regionetoscana.smartregion.toscana.it/mobility/artifacts/gtfs-rt/trip-updates), [avvisi](https://regionetoscana.smartregion.toscana.it/mobility/artifacts/gtfs-rt/alerts) | GTFS-RT | CC BY | no |
| Roma | 11 | [posizioni](https://romamobilita.it/sites/default/files/rome_rtgtfs_vehicle_positions_feed.pb), [ritardi](https://romamobilita.it/sites/default/files/rome_rtgtfs_trip_updates_feed.pb), [avvisi](https://romamobilita.it/sites/default/files/rome_rtgtfs_service_alerts_feed.pb) | GTFS-RT | non trovata | no |
| Bari | 4 | [posizioni](https://avl.amtab.it/WSExportGTFS_RT/api/gtfs/VechiclePosition), [ritardi](https://avl.amtab.it/WSExportGTFS_RT/api/gtfs/TripUpdates) | JSON | non trovata | no |
| Torino | 276 | [posizioni](https://percorsieorari.gtt.to.it/das_gtfsrt/vehicle_position.aspx) | GTFS-RT | CC BY-NC | non si sa: non ha risposto |

**Parcheggi** (dato B05), i posti liberi:

| Dove | Comuni | Che cosa, e dove chiederlo | Formato | Licenza | Una pagina web può leggerlo |
|---|---|---|---|---|---|
| Provincia di Bolzano | 17, con 74 aree di parcheggio | [posti liberi e occupati](https://mobility.api.opendatahub.com/v2/flat,node/ParkingStation/free,occupied/latest?limit=-1&where=sactive.eq.true) | JSON | CC0 | **sì** |

**Colonnine di ricarica per auto elettriche** (dato C14), le prese libere:

| Dove | Comuni | Che cosa, e dove chiederlo | Formato | Licenza | Una pagina web può leggerlo |
|---|---|---|---|---|---|
| Neogy e Route220, soprattutto in Trentino-Alto Adige | 291, con 866 stazioni | [prese libere di ogni stazione](https://mobility.api.opendatahub.com/v2/flat,node/EChargingStation/number-available/latest?limit=-1&where=sactive.eq.true,sorigin.neq.BFE), [stato di ogni presa](https://mobility.api.opendatahub.com/v2/flat,node/EChargingPlug/echarging-plug-status,echarging-plug-status-ocpi/latest?limit=-1&where=sactive.eq.true,sorigin.neq.BFE) | JSON | CC0 | **sì** |

Sono due reti, non tutte le colonnine di un posto.

**Non di minuto in minuto, ma ogni giorno**: basta chiederli una volta al giorno.

| Che cosa | Dove | Indirizzo |
|---|---|---|
| Prezzi dei carburanti (C13) | Tutta Italia | [prezzi](https://www.mimit.gov.it/images/exportCSV/prezzo_alle_8.csv), da unire con `idImpianto` ai [distributori](https://www.mimit.gov.it/images/exportCSV/anagrafica_impianti_attivi.csv), che hanno la posizione (CSV, IODL 2.0) |
| Quali punti Wi-Fi gratuiti funzionano (B08) | Friuli-Venezia Giulia | [punti Wi-Fi](https://www.dati.friuliveneziagiulia.it/resource/53ur-f9mj.csv?$limit=20000) (CSV, IODL 2.0) |

Altrove non abbiamo trovato niente che un programma possa leggere. Magari gli autobus sono localizzati: è l'azienda che non pubblica i dati.

## Come trovare quelli di un comune

**Nel suo file**, il modo più semplice: `https://italian-open-data.github.io/italian-open-data/data/municipalities/<codice ISTAT>.json.gz` (Bolzano è `021008`). È JSON compresso con
gzip, e qualunque pagina web può leggerlo.

```js
const file = await fetch('https://italian-open-data.github.io/italian-open-data/data/municipalities/021008.json.gz');
const comune = await new Response(file.body.pipeThrough(new DecompressionStream('gzip'))).json();
const autobus = comune.datasets.find(d => d.id === 'B02').realtime ?? [];
const parcheggi = (comune.datasets.find(d => d.id === 'B05').national ?? []).filter(n => n.counts.parking);
const colonnine = comune.datasets.find(d => d.id === 'C14').national ?? [];
```

Ogni voce di `realtime` ha:

| Campo | Che cosa dice |
|---|---|
| `kind` | `vehicle_positions` (dove sono gli autobus), `trip_updates` (ritardi), `service_alerts` (avvisi) |
| `url`, `format` | Dove chiedere, e che cosa arriva: `GTFS-RT` (binario) o `JSON` |
| `open_to_pages` | `true`: una pagina web può chiederlo da sola. `false`: serve un programma, o un piccolo server in mezzo |
| `timetable` | L'orario con cui va: le corse hanno gli stessi codici |
| `publisher`, `license`, `page` | Chi lo pubblica e a quali condizioni |
| `checked`, `answered`, `data_time`, `items` | Il nostro ultimo controllo, l'ultima risposta buona, quanto erano recenti i dati, quanti autobus aveva **tutta la rete** |

**Nel database** ([ARCHIVIAZIONE.md](ARCHIVIAZIONE.md#dati-in-tempo-reale-degli-autobus)), per averli tutti insieme:

```sql
SELECT m.name, r.kind, r.address, r.format, r.open_to_pages, r.license, f.address AS timetable
FROM transit_service s
JOIN municipality m ON m.istat_code = s.istat_code
JOIN transit_feed f ON f.id = s.feed_id
JOIN transit_realtime r ON r.feed_id = f.id
WHERE s.istat_code = '021008' AND r.problem IS NULL;
```

## Come leggerli

**Da una pagina web o da un gioco nel browser**, dove `open_to_pages` è vero. Gli autobus dell'Alto Adige:

```js
const url = 'https://gtfs.api.opendatahub.com/v1/realtime/sta-time-tables/vehicle-positions';
const { entity } = await (await fetch(url)).json();
const buses = entity.filter(e => e.vehicle?.position)
  .map(({ vehicle: v }) => ({ trip: v.trip?.trip_id, lat: v.position.latitude, lon: v.position.longitude }));
```

I posti liberi nei parcheggi della provincia di Bolzano:

```js
const url = 'https://mobility.api.opendatahub.com/v2/flat,node/ParkingStation/free/latest?limit=-1&where=sactive.eq.true';
const { data } = await (await fetch(url)).json();
const time = p => Date.parse(p.mvalidtime.replace(' ', 'T').replace('+0000', 'Z'));
const parking = data.filter(p => Date.now() - time(p) < 3600e3) // alcuni sono fermi da anni
  .map(p => ({ name: p.sname, free: p.mvalue, places: p.smetadata.capacity, lat: p.scoordinate.y, lon: p.scoordinate.x }));
```

Le colonnine vengono dallo stesso posto e nella stessa forma: basta l'indirizzo della tabella sopra al posto di questo. `mvalue` è quante prese sono libere, `smetadata.capacity` quante ce ne
sono; 0 può anche voler dire che la rete non lo sa. `EChargingPlug` ha lo stato di ogni presa (`AVAILABLE`, `CHARGING`, `OUTOFORDER`…; per Route220 un numero, 1 se è libera). Anche qui va guardato `mvalidtime`: alcune
stazioni del Garda dicono la stessa cosa dal 2021.

**Da un programma o da un server**, per la forma binaria. Gli autobus di Roma, in Python; Google ha [librerie per altri linguaggi](https://gtfs.org/documentation/realtime/language-bindings/overview/):

```bash
pip install gtfs-realtime-bindings requests
```

```python
import requests
from google.transit import gtfs_realtime_pb2

URL = "https://romamobilita.it/sites/default/files/rome_rtgtfs_vehicle_positions_feed.pb"
feed = gtfs_realtime_pb2.FeedMessage()
feed.ParseFromString(requests.get(URL, timeout=20).content)
for e in feed.entity:
    if e.HasField("vehicle"):
        v = e.vehicle
        print(v.trip.trip_id, v.trip.route_id, v.position.latitude, v.position.longitude, v.timestamp)
```

Il JSON di Bari ha nomi suoi: `Entities`, `Vehicle`, `Position` al posto di `entity`, `vehicle`, `position`.

**La linea e le fermate** non sono nei dati in tempo reale. `trip_id` porta all'orario (un file GTFS, uno ZIP): `trips.txt` dà la linea (`route_id`) e la destinazione, `routes.txt` il
numero da mostrare, `stop_times.txt` e `stops.txt` le fermate. **Gli autobus di un comune** sono quelli la cui posizione cade nei suoi confini: la fonte dà tutta la rete.

## Regole di buon uso

- **Non più spesso di quanto i dati cambino**: ogni 30 secondi per gli autobus, ogni qualche minuto per parcheggi e colonnine. Con molti utenti, chiede un solo server e serve tutti.
- **Guardare l'ora di ogni autobus** (`timestamp`) e nascondere quelli vecchi: una fonte può rispondere con dati fermi.
- **Di notte è normale non trovarne**. Non è un guasto, e non vuol dire «qui non ci sono autobus».
- **Mai una posizione inventata**: dove c'è solo l'orario, si dice che è l'orario previsto.
- **Dire chi pubblica i dati.** Dove non si trova la licenza (Roma, Bari), chiedere all'azienda prima di costruirci un servizio; quelli di Torino non sono per usi commerciali.

## Nel gioco

Il comune come città da gestire (traguardo 4 della [roadmap](ROADMAP.md)) può prendere vita così:

| Nella città | Da dove | Senza server? |
|---|---|---|
| Autobus che si muovono per le strade | `vehicle_positions` | In Alto Adige sì; altrove serve un piccolo server che chiede e passa i dati |
| Un autobus in ritardo, la gente che aspetta alla fermata | `trip_updates` | Come sopra |
| Avvisi sulla bacheca: scioperi, deviazioni | `service_alerts` | Come sopra |
| Parcheggi che si riempiono e si svuotano | Posti liberi | Sì, in provincia di Bolzano |
| Auto elettriche che arrivano a ricaricare, e la colonnina che si accende | Prese libere | Sì, dove ci sono queste due reti |
| Il prezzo al distributore | Prezzi dei carburanti | No: un file al giorno, scaricato da un programma |
| L'antenna del Wi-Fi, accesa o spenta | Punti Wi-Fi | Sì, in Friuli-Venezia Giulia: basta una volta al giorno |

Dove nessuno pubblica niente, l'autobus resta fermo alla fermata con il suo orario: chi gioca vede che cosa manca e chi potrebbe aprirlo. Il server del gioco passa soltanto i dati: non
conserva la storia dei mezzi.

## Aggiungere una fonte

Ne conosci un'altra ufficiale? Aggiungi gli indirizzi degli autobus sotto `realtime` in [`catalog/transit-feeds.yaml`](../../catalog/transit-feeds.yaml), o apri una segnalazione ([come contribuire](CONTRIBUIRE.md)).
