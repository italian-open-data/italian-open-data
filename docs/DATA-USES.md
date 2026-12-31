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
| 1 | **Find a dataset** | Everyone | In part | Medium |
| 2 | **How others did it** | Small municipalities | Yes, in the municipalities we read | Medium |
| 3 | **The services that are missing** | Residents, mayors, journalists | Yes, almost all of Italy | Small or medium |
| 4 | **A page for municipalities** | Municipalities and suppliers | Yes, for about 3,700 municipalities; for the others, the reason they cannot be read | Medium |
| 5 | **Ask the municipality** | Citizens, journalists | In part | Small, after 4 |
| 6 | **An open waste calendar** | Citizens, small municipalities | Only the links, in 3,101 municipalities | Medium or large |

Numbers 2 and 3 were added on 31 December 2026; the order is a proposal.

### 1. Find a dataset

*Studied on 31 December 2026.* A search by municipality and by need, in everyday words: "plastic", "bus", "pharmacies".

**The trial.** Eleven questions a citizen may ask, on the files of 300 municipalities drawn at random (margin: about 6 points). "Direct answer" means a page or a file about that municipality; "technical file only" a file for the whole
of Italy, or a timetable that only a program can read.

| Question | Direct answer | Technical file only | No link |
|---|---|---|---|
| How does the municipality spend? | 100% | – | – |
| Is it at risk of earthquakes or floods? | 100% | – | – |
| How much does it collect in traffic fines? | 99% | – | 1% |
| Where can I charge an electric car? | 70% | 0% | 30% |
| Can I get a benefit? (criteria and grants) | 44% | – | 56% |
| When is plastic collected? | 41% | 0% | 59% |
| Are there job competitions? | 19% | – | 81% |
| Which pharmacies are there? | 0% | 91% | 9% |
| Which schools are there? | 0% | 84% | 16% |
| Where can I get fuel? | 0% | 67% | 33% |
| When does the bus come? | 0% | 26% | 74% |

On average a municipality has a direct answer to **4.7 questions out of 11**. A link for competitions does not mean that one is open.

- **Having the data does not mean having an answer.** Whoever looks for the pharmacies of Cerignola today gets a file with those of all Italy: fine for a program, not for a person.
- **The easiest remedy:** Cruscotto Italia already has a page for each municipality with pharmacies, schools and filling stations. Those three links would take us to about **7 out of 11**, collecting nothing new.
- **Still uncovered:** buses, which need the operator's page, and what is only on the municipalities' sites: waste, benefits, competitions.

**How it answers.** Always in one of three ways: *open it here*, with who publishes the data and how recent it is; *it is there, but as a technical file*; *we don't know* or *it is not there*, with the reason and what to do. Not finding data does not mean it is missing: the
[file of the municipality](MUNICIPALITY-FILE.md) already keeps the cases apart.

**How it is built.** A static page, with no server and no record of who searches: the file of a municipality weighs between 5 and 13 KB in the three we looked at. The only new piece is a **small dictionary** that takes people's words to the 60 or so datasets of the
catalogue: "rubbish", "trash", "plastic" → waste calendar. It is a text file anyone can improve, and it is useful to those who build other software too.

**The proposed form: the page of a municipality** (idea 23 in the [basket](IDEAS.md)). You search only for the municipality, and one page shows questions and answers, what is missing, what we don't know and a score from 0 to 100.

- **The score** is the share of the data we look for that we find, from any official body; every dataset weighs the same. C02 and C07, which we don't look for anywhere yet, and the data for which there may be nothing to publish do not count. Cerignola: 25 out of 62, that is 40. Stenico: 46 out of 58, that is 79.
- **What it really measures:** mostly whether the site lets itself be read. On 300 municipalities at random, counting C02 and C07 too, the median is 74 where we read the site at least in part, and about 32 where it is closed or does not answer. So the page says "how much we find", never "how good the municipality is", and makes no rankings.
- **It is not the score that was set aside** ([roadmap](ROADMAP.md), milestone 6), which judges the quality of what the municipality publishes.

**Who does it already.** Cruscotto Italia has an index of 546 entries for national data; dati.gov.it searches the catalogues that public bodies publish; each municipality has the search of its own site. We have not found anyone who puts the municipalities' sites and
the national sources together, nor who says what is closed and why.

**What can go wrong.** A person looks for a service ("renew my identity card") and finds data: the page must say at once what it searches. And links grow old: the date of the last check must be shown.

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
2. For "find a dataset": add the three links to Cruscotto Italia, write the dictionary, then design the page.
3. Decide where it lives: applications have their own repository and only read the index.
