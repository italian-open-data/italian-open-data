# Study: where is the waste calendar of a municipality?

The waste collection calendar (B03) has no single place. ARERA obliges whoever runs the service to publish it on its own
site ([TITR, art. 3.1 d](https://www.arera.it/fileadmin/allegati/docs/19/444-19titr.pdf)), but the register that says who runs it in each
municipality (ATRIF) is open only to the operators themselves. This study measures how often a program can get there from the
municipality's home page, before anything is built.

- **Sample** (`sample.json`): 100 municipalities, the shares of region and size as in Italy, drawn at random (fixed seed) among
  the 5,600 whose home page opened at the last survey. About 2,060 sites are closed or did not answer: for them only the operator's
  site can help, so the study also notes which operators the municipalities point to.
- **How** (`Program.cs`): it starts from the home page and from the addresses the site itself lists for programs (its sitemap, or WordPress's public
  search), and opens only what speaks of waste: at most 10 pages for each municipality, 2 of them on the operator's site, with the program's usual manners (robots.txt, one request every 2 seconds for each site, 3 at once
  for each supplier). Files are never downloaded and the albo pretorio is never opened.
- **What it keeps:** for each municipality the address found, whether it is on its own site or elsewhere, format and year, and what the page holds: a page with no file, no days of the week and no link is empty, and does not count.

```bash
dotnet run -c Release --project studies/waste-calendar -- studies/waste-calendar/sample.json results.json
```

The sample was made with `python3 sample.py <database> sample.json`. With `STUDY_CACHE=<directory>` the pages already read are
kept there, so that changing a rule does not mean asking the sites again.

## Results (28 December 2026)

**On the municipality's side: 37 of 100 have a calendar that opens**, with 7 requests each on average.

| | Municipalities |
|---|---|
| Calendar for 2026 or 2027 | 17 |
| Calendar without a year in its title or name | 13 |
| Only an older one (2020–2025) | 7 |
| Page of the calendar, but empty | 3 |
| Nothing found | 58 |
| Home page not readable (robots.txt, HTTP 401) | 2 |

- **It is a document for people:** PDF or image in almost all cases. Not one CSV or ICS: B03 can only be a link, with its year.
- **The home page is not enough.** The calendar is often an old piece of news: 16 of the 37 have it among the addresses
  of the sitemap or of the search. 57 sites of 100 have a sitemap, 21 answer the search of WordPress.
- **ARERA's page has a fixed place on some platforms:** "Trasparenza gestione rifiuti", letter d), "Calendario, orari e modalità di
  raccolta". ComWeb has it on its sites, but it can be empty: 6 of the 7 in the sample have a calendar, there or among the news.
- **Many false friends:** changes for a holiday, delivery of the bags, cleaning of the streets, deadlines of the tax.

**On the operator's side** 28 sites were tried: 4 did not let us in or did not answer. Twelve of the others have a page or an entry
for each municipality, 771 in all (homonyms excluded as far as the province tells). The operators have the calendar of 9 more
municipalities of the sample, so **46 of 100** in all.

| Operator | Municipalities listed | Calendar |
|---|---|---|
| Aprica | 269 | Not in the pages tried: it asks for the street |
| Servizi Comunali | 121 | On the site it links, by municipality |
| Ecolan | 83 | Page built with JavaScript |
| Conser VCO | 73 | One PDF each, all in one page |
| SAT | 63 | One PDF in the page of the municipality |
| Savno | 60 calendars for 2027 | All in one page, with the year |
| NET | 56 | Days of the week in the page |
| Consorzio SEA | 50 | One PDF in the page of the municipality |
| Contarina | 45 | One PDF for each municipality, all in one page, with the year |
| Geofor, Ambiente, COSIR, ASPM | 22, 15, 12, 11 | One page for each municipality |

**What to build.** Two sources, as for the other data: the municipality's site (sitemap, search, links; about 2,000 municipalities expected,
between 1,600 and 2,600) and a list of operators, each with the rule to reach the page of a municipality, starting from those that have
all the calendars in one page. The operators are also the only way for the 2,060 municipalities whose site is closed.

**Built on 28 December 2026: the operators.** Seventeen are in `catalog/national-sources.yaml` (section `calendars`): Servizi Comunali, Conser
VCO, SAT, NET, SCS Ivrea, Etra, Consorzio SEA, Ecoambiente Rovigo, Contarina, Savno, Esa-Com, Picenambiente, GEA, Garda Uno, Geofor, AIMAG and
ASPM: 728 municipalities, one page each time. Nine give the calendar itself with its year (364 municipalities); the others lead to
the operator's page of the municipality. Another 51 operators were tried to find them. Left out:

| Operator | Why |
|---|---|
| Veritas | The address of the page of a municipality changes from one to the other (Chioggia's is another) |
| Silea, CLARA, Geovest, Ecolan | The list is built by JavaScript |
| Aprica, Hera | They ask for the street |
| Ambiente SpA, COSIR, Ambiente Servizi | No calendar in the pages of the municipalities we opened |
| Covar 14, Marche Multiservizi, Casalasca Servizi, ACSEL, AMNU, Cosmari, Tekneko, Idealservice, Enval | They refuse programs, or their certificate is not valid |

**Added on 2 January 2027: Teknoservice**, 220 municipalities, with the links to the recycling centre and to the notices too.

**Built on 28 December 2026: the municipalities' own sites.** `iod services` does the search of this study (`Services/WasteCalendarSearch.cs`), with six
requests for each site instead of seven. On the pages saved here it finds 39 calendars: 36 of the 37, and three that the study had missed, in the page
that Municipium has on every site (`/it/garbage-calendars`, with a calendar for each zone; without any, the service is switched off). On 60 other municipalities it finds
27: together 66 of 160, 28 of them for 2026 or 2027 and 34 that do not say the year. The one it misses names only the operator ("Calendario Ecolan 2025").
