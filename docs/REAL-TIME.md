# Real-time data: which there are, and how to get them

*[Italiano](it/TEMPO-REALE.md)*

Some public data change by the minute: where the buses are, how many places a car park has left, whether a charging station is free. **The index does not hold them**: it says who
publishes them, where to ask, under what licence, in which municipalities, and whether the source answers. **Whoever uses them asks the source**, when
they need them: a game, a map, an app. A copy of ours would be old before anybody read it.

## Which there are

Checked on 26 December 2026. The list of today is in the index: see [how to find them](#how-to-find-the-ones-of-a-municipality).

**Buses** (dataset B02), from the operators' vehicle tracking:

| Where | Municipalities | What, and where to ask | Format | Licence | A web page can read it |
|---|---|---|---|---|---|
| South Tyrol | 126 | [positions](https://gtfs.api.opendatahub.com/v1/realtime/sta-time-tables/vehicle-positions), [delays](https://gtfs.api.opendatahub.com/v1/realtime/sta-time-tables/trip-updates), [notices](https://gtfs.api.opendatahub.com/v1/realtime/sta-time-tables/service-alerts) | JSON | CC0 | **yes** |
| Tuscany (Autolinee Toscane) | 300 | [positions](https://regionetoscana.smartregion.toscana.it/mobility/artifacts/gtfs-rt/vehicle-positions), [delays](https://regionetoscana.smartregion.toscana.it/mobility/artifacts/gtfs-rt/trip-updates), [notices](https://regionetoscana.smartregion.toscana.it/mobility/artifacts/gtfs-rt/alerts) | GTFS-RT | CC BY | no |
| Rome | 11 | [positions](https://romamobilita.it/sites/default/files/rome_rtgtfs_vehicle_positions_feed.pb), [delays](https://romamobilita.it/sites/default/files/rome_rtgtfs_trip_updates_feed.pb), [notices](https://romamobilita.it/sites/default/files/rome_rtgtfs_service_alerts_feed.pb) | GTFS-RT | not found | no |
| Bari | 4 | [positions](https://avl.amtab.it/WSExportGTFS_RT/api/gtfs/VechiclePosition), [delays](https://avl.amtab.it/WSExportGTFS_RT/api/gtfs/TripUpdates) | JSON | not found | no |
| Turin | 276 | [positions](https://percorsieorari.gtt.to.it/das_gtfsrt/vehicle_position.aspx) | GTFS-RT | CC BY-NC | not known: it did not answer |

**Parking** (dataset B05), the free places:

| Where | Municipalities | What, and where to ask | Format | Licence | A web page can read it |
|---|---|---|---|---|---|
| Province of Bolzano | 17, with 74 parking areas | [free and taken places](https://mobility.api.opendatahub.com/v2/flat,node/ParkingStation/free,occupied/latest?limit=-1&where=sactive.eq.true) | JSON | CC0 | **yes** |

**Charging stations for electric cars** (dataset C14), the free sockets:

| Where | Municipalities | What, and where to ask | Format | Licence | A web page can read it |
|---|---|---|---|---|---|
| Neogy and Route220, mostly Trentino and South Tyrol | 291, with 866 stations | [free sockets of each station](https://mobility.api.opendatahub.com/v2/flat,node/EChargingStation/number-available/latest?limit=-1&where=sactive.eq.true,sorigin.neq.BFE), [state of each socket](https://mobility.api.opendatahub.com/v2/flat,node/EChargingPlug/echarging-plug-status,echarging-plug-status-ocpi/latest?limit=-1&where=sactive.eq.true,sorigin.neq.BFE) | JSON | CC0 | **yes** |

These are two networks, not all the stations of a place.

**Not by the minute, but every day**: worth asking once a day.

| What | Where | Address |
|---|---|---|
| Fuel prices (C13) | All Italy | [prices](https://www.mimit.gov.it/images/exportCSV/prezzo_alle_8.csv), to be joined by `idImpianto` to the [stations](https://www.mimit.gov.it/images/exportCSV/anagrafica_impianti_attivi.csv), which have the position (CSV, IODL 2.0) |
| Which free Wi-Fi hotspots work (B08) | Friuli-Venezia Giulia | [hotspots](https://www.dati.friuliveneziagiulia.it/resource/53ur-f9mj.csv?$limit=20000) (CSV, IODL 2.0) |

Everywhere else we found nothing that programs may read. The buses may well be tracked: it is the operator that does not publish them.

## How to find the ones of a municipality

**In its file**, the simplest way: `https://italian-open-data.github.io/italian-open-data/data/municipalities/<ISTAT code>.json.gz` (Bolzano is `021008`). It is JSON compressed
with gzip, and any web page can read it.

```js
const file = await fetch('https://italian-open-data.github.io/italian-open-data/data/municipalities/021008.json.gz');
const town = await new Response(file.body.pipeThrough(new DecompressionStream('gzip'))).json();
const buses = town.datasets.find(d => d.id === 'B02').realtime ?? [];
const parking = (town.datasets.find(d => d.id === 'B05').national ?? []).filter(n => n.counts.parking);
const charging = town.datasets.find(d => d.id === 'C14').national ?? [];
```

Each entry of `realtime` has:

| Field | What it says |
|---|---|
| `kind` | `vehicle_positions` (where the buses are), `trip_updates` (delays), `service_alerts` (notices) |
| `url`, `format` | Where to ask, and what comes: `GTFS-RT` (binary) or `JSON` |
| `open_to_pages` | `true`: a web page can ask by itself. `false`: it takes a program or a small server in between |
| `timetable` | The timetable it goes with: the trips have the same codes |
| `publisher`, `license`, `page` | Who publishes it and on what terms |
| `checked`, `answered`, `data_time`, `items` | Our last check, the last good answer, how recent its data were, how many buses the **whole network** had |

**In the database** ([STORAGE.md](STORAGE.md#live-data-of-the-buses)), for all of them together:

```sql
SELECT m.name, r.kind, r.address, r.format, r.open_to_pages, r.license, f.address AS timetable
FROM transit_service s
JOIN municipality m ON m.istat_code = s.istat_code
JOIN transit_feed f ON f.id = s.feed_id
JOIN transit_realtime r ON r.feed_id = f.id
WHERE s.istat_code = '021008' AND r.problem IS NULL;
```

## How to read them

**From a web page or a browser game**, where `open_to_pages` is true. The buses of South Tyrol:

```js
const url = 'https://gtfs.api.opendatahub.com/v1/realtime/sta-time-tables/vehicle-positions';
const { entity } = await (await fetch(url)).json();
const buses = entity.filter(e => e.vehicle?.position)
  .map(({ vehicle: v }) => ({ trip: v.trip?.trip_id, lat: v.position.latitude, lon: v.position.longitude }));
```

The free places in the car parks of the province of Bolzano:

```js
const url = 'https://mobility.api.opendatahub.com/v2/flat,node/ParkingStation/free/latest?limit=-1&where=sactive.eq.true';
const { data } = await (await fetch(url)).json();
const time = p => Date.parse(p.mvalidtime.replace(' ', 'T').replace('+0000', 'Z'));
const parking = data.filter(p => Date.now() - time(p) < 3600e3) // some stopped years ago
  .map(p => ({ name: p.sname, free: p.mvalue, places: p.smetadata.capacity, lat: p.scoordinate.y, lon: p.scoordinate.x }));
```

The charging stations come from the same place in the same form: the address of the table above in place of this one. `mvalue` is how many sockets are free, `smetadata.capacity` how many there
are; 0 can also mean that the network does not know. `EChargingPlug` has the state of each socket (`AVAILABLE`, `CHARGING`, `OUTOFORDER`…; for Route220 a number, 1 for free). Look at `mvalidtime` here too: some
stations of Lake Garda have said the same thing since 2021.

**From a program or a server**, for the binary form. The buses of Rome, in Python; Google has [libraries for other languages](https://gtfs.org/documentation/realtime/language-bindings/overview/):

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

Bari's JSON has its own names: `Entities`, `Vehicle`, `Position` in place of `entity`, `vehicle`, `position`.

**The line and the stops** are not in the live data. `trip_id` leads to the timetable (a GTFS file, a ZIP): `trips.txt` gives the line (`route_id`) and where it is going, `routes.txt`
the number to show, `stop_times.txt` and `stops.txt` the stops. **The buses of one municipality** are the ones whose position is inside its boundaries: the source gives the whole network.

## Rules of good use

- **Not more often than the data change**: every 30 seconds for the buses, every few minutes for parking and charging. With many users, one server asks and serves them all.
- **Look at the time of each bus** (`timestamp`) and hide the old ones: a source can answer with data that stopped moving.
- **No bus at night is normal**. It is not a fault, and it is not "no buses here".
- **Never an invented position**: where there is only the timetable, say that it is the scheduled time.
- **Name who publishes the data.** Where the licence is not found (Rome, Bari), ask the operator before building a service on them; Turin's are not for commercial use.

## In the game

The municipality as a city to manage (milestone 4 of the [roadmap](ROADMAP.md)) can come alive with these:

| In the city | From | Without a server? |
|---|---|---|
| Buses that move along the streets | `vehicle_positions` | In South Tyrol yes; elsewhere it takes a small server that asks and passes them on |
| A late bus, a stop with people waiting | `trip_updates` | As above |
| Notices on the city's board: strikes, detours | `service_alerts` | As above |
| Car parks that fill up and empty | Free places | Yes, in the province of Bolzano |
| Electric cars that come to charge, and the column that lights up | Free sockets | Yes, where these two networks are |
| The price at the petrol station | Fuel prices | No: one download a day, by a program |
| The Wi-Fi mast, lit or out | Wi-Fi hotspots | Yes, in Friuli-Venezia Giulia: once a day is enough |

Where nothing is published the bus stands still at the stop with its timetable: the player sees what is missing, and who could open it. The game's server only passes the data on: it
keeps no history of the vehicles.

## Adding a source

Do you know another official one? Add the bus addresses under `realtime` in [`catalog/transit-feeds.yaml`](../catalog/transit-feeds.yaml), or open an issue ([how to contribute](../CONTRIBUTING.md)).
