# What is the data we collect for?

*Study of 26 December 2026: it updates the ideas in [VISION.md](VISION.md). Nothing is to be built until it is chosen. [Italiano](it/USI-DEI-DATI.md)*

## The goal

> If a piece of data is public and informative, you find it here.

- **Public:** it comes from an official source and holds no personal data.
- **Informative:** it answers a concrete question, such as "how much does my municipality spend?".
- **You find it:** whoever searches "budget Cerignola" gets to the right address without knowing which body holds it.
- **Here:** we give the address, not a copy. If the data is closed or cannot be found, we say so and explain why.

It is the goal to work towards, not a promise already kept: 4,250 municipalities out of 7,894 have not been read yet.

## What has changed: Cruscotto Italia

Since June 2026 AgID has published [Cruscotto Italia](https://cruscotto-italia.dati.gov.it/): a profile of every municipality with the data of the national databases, free and
without registration. It has pages, a JSON file for each municipality and an access for AI assistants ([how it works](https://cruscotto-italia.dati.gov.it/about.html), in Italian).

| Data | Cruscotto Italia | Our index |
|---|---|---|
| Population, waste produced, schools, pharmacies, fuel | Yes | Yes |
| ANAC contracts, receipts and payments, public works, land use | Yes | No, or only a small part |
| Mandatory documents on the municipalities' sites | Not found | Yes, in the municipalities we read |
| What is closed, old or unreadable, and why | Not found | Yes |
| Buses, elections, traffic fines | Not found | Yes |

The comparison rests on its pages, its index of contents and a single file, Cerignola's.

**Decided on 26 December 2026:** we also keep the data we have in common, when we can retrieve it, and we use Cruscotto Italia like the other sources. How to read it
is decided with the data collection, not in this study.

**What follows:** there is no need to build another profile with the figures of each municipality, nor a general AI assistant. The need is to make scattered data easy to find and to help open what is missing.

## The proposed uses, in order

| # | Use | Who it helps | Do we have the data? | Effort |
|---|---|---|---|---|
| 1 | **Find a dataset** | Everyone | Mostly | Medium |
| 2 | **A page for municipalities** | Municipalities and suppliers | Yes, for 3,644 municipalities; for the others, the reason they cannot be read | Medium |
| 3 | **Ask the municipality** | Citizens, journalists | In part | Small, after 2 |
| 4 | **An open waste calendar** | Citizens, small municipalities | For almost none | Medium or large |

### 1. Find a dataset

A search by municipality and by need, in everyday words: "budget", "bus", "pharmacies". Each answer says where the data is, whose it is, how recent and in what format; or why it is not there.

- **From where:** the [file of each municipality](MUNICIPALITY-FILE.md), which already tells closed, missing and not yet read apart, and the addresses of Cruscotto Italia.
- **Without a server:** a static page. A web page can also read the Cruscotto Italia file directly (tried on Cerignola).
- **To study:** which words people use for each dataset of the catalogue.

### 2. A page for municipalities

A page that says what to fix and how, with no score: old data, a file closed to programs, a budget only in PDF. It works by supplier too: one correction can open many municipalities at once.

- **How much it is needed:** in 2,394 municipalities at least one of the budget and the final accounts is found only as a document or a scan, not as a table. Six suppliers hold 3,077 of the 4,250 municipalities not read.
- **Who does it already:** ANAC checks the obligations with TrasparenzAI; we have not found the results as open data.
- **When:** it can be prepared earlier; no contact with municipalities or suppliers before 10 January 2027.

### 3. Ask the municipality

For a mandatory dataset that cannot be found, the text of the request, ready to send. The citizen sends it and we keep nothing. The
[law](https://www.normattiva.it/uri-res/N2Ls?urn:nir:stato:decreto.legislativo:2013-03-14;33~art5) (Legislative Decree 33/2013, art. 5) gives this right to anyone, with no reason needed and an answer within 30 days.

- **The risk:** a reading error of ours would become an unfair accusation. It is offered only for data marked `missing`, after checking a sample by hand.

### 4. An open waste calendar

The municipality fills in a table and gets a page, a calendar for the phone and open data. Today the index has the calendar of a single municipality.

- **Who does it already:** apps such as Junker, which municipalities subscribe to. We have not found a shared open format.
- **First:** wait for the results of the [waste study](../studies/waste-calendar/README.md).

## How this helps Italy go digital

- **The index** shows where the data is and what is wrong (use 1). On its own it does not change how a municipality works.
- **Free tools** do change it (uses 2 and 4). The next one could be for bus timetables.
- **People** can ask for what they are entitled to (use 3).
- **Agreements** are needed for the closed sites: no program can replace them.

## What we leave aside

- **Comparing the accounts of municipalities from our files:** almost all are PDFs. Cruscotto Italia and [Openbilanci](https://fondazione.openpolis.it/en/cosa-facciamo/openbilanci) already exist.
- **National maps of defibrillators, Wi-Fi and parking:** we only have a few areas.
- **Anything that rests on the score**, as long as it is set aside ([roadmap](ROADMAP.md), milestone 6).

## Next steps

1. Redo the counts after the re-reading expected by 28 December: the figures on this page come from the database `data-20261226-1036`.
2. Design "find a dataset" on a single municipality, with ten real questions from a citizen, and see how many it answers.
3. Decide where it lives: applications have their own repository and only read the index.
