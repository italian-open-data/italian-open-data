# What is the data we collect for?

*Study of 26 December 2026, updated on the 31st: it takes up the ideas in [VISION.md](VISION.md). Nothing is to be built until it is chosen. All the ideas are in the [basket](IDEAS.md). [Italiano](it/USI-DEI-DATI.md)*

## The goal

> If a piece of data is public, you find it here.

Not for profit: for citizens, and for whoever wants to build free software.

- **Public:** it comes from an official source and holds no personal data.
- **You find it:** whoever searches "budget Cerignola" gets to the right address without knowing which body holds it.
- **Here:** we give the address, not a copy. If the data is closed or cannot be found, we say so and explain why.

It is the goal to work towards, not a promise already kept: 4,186 municipalities out of 7,894 have not been read yet.

## What has changed: Cruscotto Italia

Since June 2026 AgID has published [Cruscotto Italia](https://cruscotto-italia.dati.gov.it/): a profile of every municipality with the data of the national databases, free and
without registration. It has pages, a JSON file for each municipality and an access for AI assistants ([how it works](https://cruscotto-italia.dati.gov.it/about.html), in Italian).

| Data | Cruscotto Italia | Our index |
|---|---|---|
| Population, waste produced, schools, pharmacies, fuel | Yes | Yes |
| ANAC contracts, receipts and payments, public works, land use | Yes | The link to Cruscotto Italia |
| Mandatory documents on the municipalities' sites | Not found | Yes, in the municipalities we read |
| What is closed, old or unreadable, and why | Not found | Yes |
| Buses, elections, traffic fines | Not found | Yes |

What we say it lacks rests on its pages, its index of contents and a single file, Cerignola's.

**Decided on 26 December 2026:** we also keep the data we have in common, when we can retrieve it, and we use Cruscotto Italia like the other sources.
The data collection has read it since the same day.

**What follows:** there is no need to build another profile with the figures of each municipality, nor a general AI assistant. The need is to make scattered data easy to find and to help open what is missing.

## Which problems it can solve

Counted on the database `data-20261231-0902`. "Today" says what we really have, not what we would like.

| Problem | Who has it | What we have today | What is missing |
|---|---|---|---|
| **"I don't know where to look."** Every body has its own site and its own names | Everyone | Addresses and reasons for 7,894 municipalities; documents in about 3,700 | A search in people's own words |
| **"We start from scratch."** A small municipality writes alone a by-law that others already have | Municipal staff and administrators | About 31,900 titles with the word "regolamento" (by-law), in 2,109 municipalities | A search by subject among similar municipalities |
| **"The village is losing its services."** It is told case by case, with no overall picture | Residents, mayors, journalists | 463 municipalities, with 124,896 inhabitants, with no pharmacy, school or filling station | Distances: the service may be a step away, in the municipality next door |
| **"What do I need every day?"** Waste, buses, pharmacies are in different places | Residents, people who have just moved | Waste calendars in 3,101 municipalities (19.5 million inhabitants), buses in 2,342, pharmacies in 7,148 | What the calendar says: it is almost always a PDF or an image |
| **"I miss a benefit or a job competition."** | Families, people looking for work | Criteria for grants in 1,453 municipalities, competitions in 752 | Deadlines, and a reading more frequent than once a month |
| **"How does my municipality spend?"** | Citizens, journalists | Budgets and final accounts, almost always PDFs | The figures: the cash ones are on Cruscotto Italia |

The first three are where the index adds most: they need many municipalities together, and no single municipality can solve them alone.

## The proposed uses, in order

| # | Use | Who it helps | Do we have the data? | Effort |
|---|---|---|---|---|
| 1 | **Find a dataset** | Everyone | Mostly | Medium |
| 2 | **How others did it** | Small municipalities | Yes, in the municipalities we read | Medium |
| 3 | **The services that are missing** | Residents, mayors, journalists | Yes, almost all of Italy | Small or medium |
| 4 | **A page for municipalities** | Municipalities and suppliers | Yes, for about 3,700 municipalities; for the others, the reason they cannot be read | Medium |
| 5 | **Ask the municipality** | Citizens, journalists | In part | Small, after 4 |
| 6 | **An open waste calendar** | Citizens, small municipalities | Only the links, in 3,101 municipalities | Medium or large |

Numbers 2 and 3 were added on 31 December 2026; the order is a proposal.

### 1. Find a dataset

A search by municipality and by need, in everyday words: "budget", "bus", "pharmacies". Each answer says where the data is, whose it is, how recent and in what format; or why it is not there.

- **From where:** the [file of each municipality](MUNICIPALITY-FILE.md), which already tells closed, missing and not yet read apart, and the addresses of Cruscotto Italia.
- **Without a server:** a static page. A web page can also read the Cruscotto Italia file directly (tried on Cerignola).
- **To study:** which words people use for each dataset of the catalogue.

### 2. How others did it

Someone who works in a municipality searches for "video surveillance" and finds the by-laws already published by municipalities of the same size or region, with the link to the original. Today there are 584 titles on
this subject, in 480 municipalities.

- **Why it matters:** it is going digital in practice. It saves work for those with the fewest staff, without asking the municipality to change software.
- **From where:** the titles of the documents under "Statute and by-laws", already in the index. The same goes for service charters, criteria for grants and procedures.
- **The limit:** a title does not say whether the text is still in force, or whether it is any good. The year is shown when there is one, and no model is recommended.
- **Who does it already:** a first search found collections of statutes and models on single subjects, not a national collection of by-laws. To be checked.

**The trial of 31 December 2026.** We opened one document for each of 24 municipalities, drawn at random among those with "regolamento" and "videosorveglianza" in the title (without Halley and the links already closed to
programs, at most 2 for each site):

| What it was | Out of 24 |
|---|---|
| A by-law that cites the European privacy regulation (GDPR) | **15**, of which 11 approved or amended since 2022 and 9 from municipalities under 5,000 inhabitants |
| A by-law from before the GDPR | 2 |
| Another document or an annex: privacy notice, sign, opinion, internal procedure, map | 5 |
| Not opened: connection closed, robots.txt | 2 |

- **Useful by-laws are there**, even from villages of a few hundred inhabitants. Citing the GDPR does not mean complying with it, though: that is for the municipality to judge.
- **The title is not enough.** To tell the year, the laws cited and whether it is really a by-law, a program has to open the file, read these signs and throw it away, as we already do for formats.
- **They already copy each other:** two municipalities in Trentino have texts that are 96% the same. The need exists, the tool is missing.
- **Mind the names:** some files are signed resolutions. Show the title, municipality, year and link, never the text.
- It is a small sample: it gives an idea, not a percentage for all of Italy, and it covers a single subject.

### 3. The services that are missing

A map of the municipalities with no pharmacy, school or filling station, with the inhabitants affected. The 463 with none of the three are mostly in Piedmont (237) and Lombardy (96); we have a bus timetable for only 92.

- **Why it matters:** it gives a national picture to those who decide where to bring a service, and a basis that can be checked to those who ask for one.
- **From where:** official lists of the ministries, which also cover the municipalities whose site is closed.
- **The limit:** counting by municipality is not enough. Distances are needed before publishing, and for buses "we don't have it" does not mean "there is none".

### 4. A page for municipalities

A page that says what to fix and how, with no score: old data, a file closed to programs, a budget only in PDF. It works by supplier too: one correction can open many municipalities at once.

- **How much it is needed:** in 2,440 municipalities at least one of the budget and the final accounts is found only as a document or a scan, not as a table. A few suppliers hold most of the municipalities not read: six had 3,077 out of 4,250 on 26 December.
- **Who does it already:** ANAC checks the obligations with TrasparenzAI; we have not found the results as open data.
- **When:** it can be prepared earlier; no contact with municipalities or suppliers before 10 January 2027.

### 5. Ask the municipality

For a mandatory dataset that cannot be found, the text of the request, ready to send. The citizen sends it and we keep nothing. The
[law](https://www.normattiva.it/uri-res/N2Ls?urn:nir:stato:decreto.legislativo:2013-03-14;33~art5) (Legislative Decree 33/2013, art. 5) gives this right to anyone, with no reason needed and an answer within 30 days.

- **The risk:** a reading error of ours would become an unfair accusation. It is offered only for data marked `missing`, after checking a sample by hand.

### 6. An open waste calendar

The municipality fills in a table and gets a page, a calendar for the phone and open data. Today the index gives the link to the calendar of 3,101 municipalities, but it is almost always a PDF or an image: a program cannot say "plastic goes out tonight".

- **Who does it already:** apps such as Junker, which municipalities subscribe to. We have not found a shared open format.
- **Where to start:** the [waste study](../studies/waste-calendar/README.md), finished on 28 December 2026.

## How this helps Italy go digital

- **The index** shows where the data is and what is wrong (uses 1 and 3). On its own it does not change how a municipality works.
- **Free tools** do change it (uses 2, 4 and 6). The next one could be for bus timetables.
- **People** can ask for what they are entitled to (use 5).
- **Agreements** are needed for the closed sites: no program can replace them.

## Who pays

**Decided on 31 December 2026:** everything that serves citizens is free, for good. If there is ever a paid part, it will be for companies: alerts and guaranteed access, never the data itself, which
stays open (CC BY 4.0).

For now making money **is not a goal**, and it does not decide the order of the uses. To settle first, if it comes up again: another site, because GitHub Pages
[does not allow commercial activity](https://docs.github.com/en/pages/getting-started-with-github-pages/github-pages-limits); the licences of the sources, which we have not found for 20 bus timetables out of 33; tax matters.

## What we leave aside

- **Comparing the accounts of municipalities from our files:** almost all are PDFs. Cruscotto Italia and [Openbilanci](https://fondazione.openpolis.it/en/cosa-facciamo/openbilanci) already exist.
- **National maps of defibrillators, Wi-Fi and parking:** we only have a few areas.
- **Anything that rests on the score**, as long as it is set aside ([roadmap](ROADMAP.md), milestone 6).

## Next steps

1. Decide whether "how others did it" becomes a project, starting from a few subjects. The trial on video surveillance worked.
2. Design "find a dataset" on a single municipality, with ten real questions from a citizen, and see how many it answers.
3. Decide where it lives: applications have their own repository and only read the index.
