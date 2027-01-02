# Study: recycling centres and bulky waste on the municipalities' own sites

Teknoservice's pages gave us the recycling centre and the notices of 220 municipalities. For the others: does the site of the municipality say where
the centre is and when it opens, and on which days bulky waste is collected? If so, they can be searched for together with the calendar (B03).

- **Sample:** the 100 municipalities of the [study of the calendars](../waste-calendar/README.md) (`sample.json` there): same shares of region and size as
  Italy, among those whose home page opens. Halley's sites and those not to be contacted from our machine are left out.
- **How** (`Program.cs`): the home page, the addresses the site lists for programs (sitemap, or WordPress's search), then only the links that speak of the
  centre, of bulky waste or of waste: at most 10 pages each, 2 of them outside, with the program's usual manners. Files are never downloaded; the
  albo pretorio and login pages are never opened.
- **What it keeps:** the address, and whether the page shows hours, a place, dates, a way to book. Not the hours themselves.
- **Checked by hand:** every page found was then read, because the words alone mislead ("CCR" is also the town council of the children).

```bash
STUDY_CACHE=<directory> dotnet run -c Release --project studies/waste-places -- studies/waste-calendar/sample.json results.json
```

## Results (2 January 2027)

97 of the 100 sites could be read (one robots.txt, one HTTP 401, one connection reset).

**Recycling centre: 24 of 100.** Counted: a page or notice about the centre, or one that gives its hours; not a mere mention.

| | Municipalities |
|---|---|
| A lasting page of the centre, or of waste with the centre in it | 10 |
| A notice: new hours, new rules to enter, reopening | 13 |
| Only on the operator's page | 1 |

- Sixteen of the 24 have days and hours written in the page; the others only the place or some days, or the hours in a PDF.
- The index already had the centre of 11 of these 100 (7 from the lists of places, 4 from Teknoservice); five are among the 24. So this search **adds
  19, and the 11 become 30**. In the two lists of places it misses (Frassineto Po, Ono San Pietro) the site has no map.
- It is uneven: 11 of the 24 are in Lombardy. None in the 15 of Piedmont or in the 5 of Calabria, one in the 7 of Campania.
- Notices grow old: the hours of a winter stay online the year after. The address must go with its date, and be searched for again.

**Bulky waste: a date almost never, a way to ask for it more often.**

| | Municipalities |
|---|---|
| A fixed day or dates: a calendar for 2027, a few dates in 2026, "the first Thursday of the month", "the second Thursday", "every Tuesday" | 5 |
| Collected at home on request: telephone number, online form, operator's page | 13 |
| Only the notice of a single day, years ago (2018, 2019, 2023) | 3 |

No page we opened writes which districts are served on which day.

**The cost is small.** Of 930 requests, 53 opened a page because it named the centre and 25 because it named bulky waste; 63 are the three searches
on the WordPress sites. The rest (home page, map, pages about waste) is what the search of the calendar already does: about 1.4 more requests for each municipality.

**The rule.** A page counts when its title or the link to it names the centre, and the page shows a place, or days and hours, or its title speaks of hours; also when it only
mentions the centre, with both near. Closures for a holiday, regulations, contracts, inaugurations do not count. On this sample the rule finds 22 of the 24
and four wrong ones: two pages of somebody else that do not speak of this municipality, a counter for the tax, a notice that the centre cannot be used.

## What to build

1. **The recycling centre, in `iod services`, together with the calendar:** the link, as for the places. Outside pages only when they name the
   municipality. About 1,000 more municipalities expected (between 700 and 1,500) of the 5,600 whose site opens.
2. **Bulky waste as a link too, not as a calendar:** "how it is collected here", with the year when the title says it. 18 of 100.
3. **No calendar of bulky waste by district:** there is nothing to read. It could be proposed to the municipalities and operators as a thing to publish.

**Built on 2 January 2027** in `iod services` (`Services/WasteServices.cs`): points 1 and 2. On the same 100 municipalities it finds 23 centres: 21 of the 24 above,
Foglianise (on the operator's page, which the study had missed) and one wrong, Signa, where the site calls the operator's counter "Centro di raccolta". For
bulky waste, 11 municipalities. It makes about eight requests for each site, the home page aside, instead of the six of the calendar alone. It misses what is only mentioned inside a
news item, and a centre with no link and no map that leads to it.
