# The file of a municipality

*[Italiano](it/FILE-DEL-COMUNE.md)*

Everything the index knows of the datasets of one municipality is in one file, for apps, maps and the game:

`https://italian-open-data.github.io/italian-open-data/data/municipalities/<ISTAT code>.json.gz`

Cerignola, for example, is `071020`. It is JSON compressed with gzip, and any web page can read it ([an example](REAL-TIME.md#how-to-find-the-ones-of-a-municipality)). It holds addresses, never documents; of the
publications that name people, only how many they are.

## Closed, missing and not read yet are different things

**Only `missing` is a gap of the municipality.** Everything else says what we could not see, or that there may be nothing to publish. Whoever shows the data must keep them apart.

## The municipality

| Field | What it says |
|---|---|
| `schema_version` | The version of this format. It goes up when a field changes meaning or goes away; new fields can be added at any time |
| `istat`, `name`, `province`, `region`, `size` | Which municipality it is |
| `website`, `transparency_section` | Its addresses |
| `reading` | How the last reading ended: `result`, `last_attempt` (UTC) and `reasons`, the main one first, each with who must act (`remedy`) |
| `datasets` | One entry for each dataset of the [catalog](../catalog/expected.yaml) |

```json
"reading": {
  "result": "no_answer",
  "last_attempt": "2026-12-26T05:12:40Z",
  "reasons": [{ "reason": "unreachable", "remedy": "ask_permission" }]
}
```

| `result` | |
|---|---|
| `full` | Read: a sure answer for every mandatory dataset, with none left to look for |
| `partial` | Read, but some answers are not sure |
| `almost_nothing` | Read, and at most 2 mandatory datasets found; our reader may have missed some |
| `blocked` | The site or its transparency section does not let programs in |
| `no_answer` | The site does not answer our servers, or answers with an error |
| `not_yet_read` | In the queue, or on a platform we cannot read yet |

| `reason` | |
|---|---|
| `robots_txt` | robots.txt forbids programs |
| `anti_bot` | An anti-bot page in place of the content |
| `refused` | The server refuses the request |
| `rate_limited` | The server says we ask too much |
| `not_found` | The address leads nowhere |
| `no_transparency_link` | The home page has no link to the transparency section that a program can follow |
| `unreadable` | The file is empty, damaged, or a web page in its place |
| `unknown_platform` | We do not know the platform of the site |
| `no_adapter` | We know the platform, but cannot read it yet |
| `server_error` | The server answers with an error |
| `unreachable` | No answer, or the connection is closed |
| `incomplete` | The page came, but incomplete |
| `queue` | In our queue |
| `unclear` | Some sections were not understood |
| `new` | Some datasets entered the catalog after the last reading: we look for them at the next one |
| `unchecked` | Some files are still to be checked |

A reason that starts with `files_` is about the files, not the site: `files_robots_txt` means that most of the files checked are forbidden by robots.txt.

| `remedy` | |
|---|---|
| `ask_permission` | The municipality, or its vendor, must let programs in |
| `fix_site` | The municipality must fix its site |
| `our_work` | It is our work |
| `wait` | Nobody: we try again by ourselves |

## Each dataset

| Field | What it says |
|---|---|
| `id` | The code in the catalog: A is what the law makes mandatory, B the services, C what other bodies publish |
| `state` | What we know of it, in one word: the table below |
| `reason` | Only when nobody could look for it: one of the reasons above |
| `only_if_any` | `true` when it is due only if the case exists (a town may have no companies of its own) |
| `status` | The broader answer of the index: `published`, `missing`, `to_verify`, `unreadable`, `not_applicable`. To show the data, use `state` |
| `link` | The best address to open |
| `latest`, `expected`, `best_format` | The last period that opens, the one we expect, the best format |
| `search` | What the program found in the section of the site |
| `editions`, `other_sources` | Every file, with its last check |
| `national` | What the national and regional lists have here. For the waste (B03), `counts` is `calendar` or `waste_page`: the company has a page about the municipality, with no calendar or not read yet; then `sources` is empty. `links`, when that page has them: the recycling centre (`place`) and the notices (`notices`) |
| `sources` | **Every source where the data can be opened or looked up today**, ours first: the table below. Empty when there is none |
| `portal` | The page of a national portal: `name`, `url`, what it `holds`, `source` (who produces the data), `license`. It is there even when we have not read what it has yet, or when it has nothing here: `sources` has only what can be looked up. It never changes `state` |
| `service_page` | The page of its site about it. For the waste (B03) also `links`, calendar or not: the recycling centre (`place`) and how bulky waste is collected (`bulky_waste`); `year` is the year of a notice, and a page that lasts has none |
| `realtime` | The live data: [REAL-TIME.md](REAL-TIME.md) |

| In `sources` | |
|---|---|
| `name`, `publisher` | A short name for a label ("SIOPE"), and who publishes the data |
| `kind` | `municipality`, `other` (another site), `timetable`, `live`, `list` (a national or regional list), `portal` |
| `via` | The portal it is reached through, when it is not a direct source. **It does not mean that the municipality publishes the data** |
| `state` | `ok`, `unchecked`, `closed`, `expired`, as in the table below |
| `count`, `period`, `format`, `license`, `says` | How many things, of when, in what format, with what licence, and what it is in words; only what is known |
| `stops`, `lines`, `valid_until` | Of a bus timetable (B01): how many stops are in the municipality, how many lines call at them, and its last day |
| `zones` | The earthquake zone (C18), from 1 to 4: a list, because some municipalities are in two |
| `links` | The addresses, each with its `kind`: `timetable` (B01: where a person reads the timetable), `file`, `page` (to look it up), `place` (B04: the page about a place, see below; B03: the recycling centre, on the page of the waste company or on the municipality's site), `notices` (B03: the notices of the company, such as the days for bulky waste), `bulky_waste` (B03: how bulky waste is collected), `json` (a program reads it directly, from a web page too), `list` (the whole country), `live` |
| `links` of a `place` | `place`, its kind: `cemetery`, `library`, `town_hall`, `recycling_centre`, `sports`, `museum`, `theatre`, `park`; `text`, the word to show; `count`, how many there are, only when the site says it. The address is the page of that place; with several, the page of the kind or the whole list. We give neither names nor opening hours: who opens it reads them, when the municipality wrote them |

A dataset can be looked up when `sources` is not empty; whether the municipality publishes it is in `state`.

| `state` | What it means | In short |
|---|---|---|
| `available` | At least one file or official source opens | there |
| `unchecked` | Found, its files are still to be checked | there |
| `closed` | Found, but no file opens; each file says why in `outcome` | there, closed |
| `expired` | Found, but its last day has passed (timetables, live data) | old |
| `no_period` | Found, but with no file or no clear period | there, unclear |
| `missing` | Looked for, and not there: its section is empty, or a person looked in vain | **a gap** |
| `may_be_none` | Its section is empty, and there may be nothing to publish | not a gap |
| `nothing_recent` | Its section lists only old things, and there may be nothing new to publish | not a gap |
| `none_listed` | The national list was read, and has none here | none here, for that list |
| `not_applicable` | It does not apply to this municipality | not a gap |
| `not_recognised` | Its section lists things, none recognised as this dataset | we do not know |
| `section_not_found` | We found no section with that name | we do not know |
| `section_unreadable` | The page of the section could not be read | we do not know |
| `not_in_timetables` | Not in the sources collected so far; there may be others | we do not know |
| `unreadable` | The site is closed: nobody could look; see `reason` | we do not know |
| `not_searched` | Nobody has looked yet; `reason` says why. Without `reason`, the program has no source for this dataset here yet | we do not know |
