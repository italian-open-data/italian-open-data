# The basket of ideas

*Opened on 31 December 2026. [Italiano](it/IDEE.md)*

> If a piece of data is public, you find it here.

The purpose is to help Italy go digital, not for profit: to make data easy to reach for citizens and for whoever wants to build free software.

Ideas are collected here as they come, with no commitment. **Being in the basket does not mean being built:** an idea is studied, tried on a small scale, and only then chosen.

## How to read it

| State | It means |
|---|---|
| **New** | Written down, not studied yet |
| **Studied** | We know who it helps, what data it needs and whether we have it |
| **Tried** | Checked on a small scale with real data |
| **Chosen** | The project's owner has decided to build it |
| **Partly done** | Part of it already exists |
| **Set aside** | Not now, with the reason |

**Effort:** S small, M medium, L large. The number of an idea never changes, so it can be cited.

## For citizens

| No. | Idea | Which problem it solves | Do we have the data? | Effort | State |
|---|---|---|---|---|---|
| 1 | [Find a dataset](DATA-USES.md#1-find-a-dataset): a search in everyday words | "I don't know where to look" | In part: a direct answer to 4.7 questions out of 11 | M | **Tried** |
| 2 | [The services that are missing](DATA-USES.md#3-the-services-that-are-missing): municipalities with no pharmacy, school or filling station | "The village is losing its services" | Yes; distances are missing | S–M | Studied |
| 3 | [Ask the municipality](DATA-USES.md#5-ask-the-municipality): the access request already written | "The data is not there, now what?" | In part | S | Studied |
| 4 | What I need every day: waste, buses, pharmacies on one page | "They are in different places" | Links yes, what the calendar says no | M | New |
| 5 | I have just moved: what to know about the new municipality | "I don't know the services" | In part | M | New |
| 6 | Benefits and job competitions of my municipality, with deadlines | "I miss them" | Few municipalities, no deadlines | L | New |
| 7 | Alerts on what is new in a municipality (RSS feed), without signing up | "I don't know when something comes out" | Yes, usually once a month | S | New |
| 23 | **The page of a municipality**: you search only for the municipality, and one page sums up questions and answers, including what cannot be found. It is the form proposed for 1 and includes 4 | "I want to understand my municipality at a glance" | In part: in half of the municipalities at least 26 datasets out of 64 have a source; many figures can be read live from Cruscotto Italia | M | **Chosen**: first version in the repository `pagina-del-comune` |
| 24 | **A score from 0 to 100** on the page of a municipality (23): the share of the data we look for that we find, from any official body. It is not a mark for the municipality and makes no rankings | "How open is my municipality?" | Yes | S | **Chosen**, with 23 |
| 25 | **Achievements** of the municipality ([rules](VISION.md)), as the step after 23 | "What is the next step?" | Yes, mostly | M | New |
| 8 | Map of the municipality: defibrillators, Wi-Fi, parking, markets | "Where is the nearest?" | Only in a few areas | L | Set aside: the data is missing |

## For those who build free software

| No. | Idea | Which problem it solves | Do we have the data? | Effort | State |
|---|---|---|---|---|---|
| 9 | Data that is easy to take: a file for each municipality and the whole database, documented | "I would have to read 7,894 sites" | Yes | M | Partly done: [file of each municipality](MUNICIPALITY-FILE.md) and database in the releases |
| 10 | Ready-made examples and a guide, "build your first app" | "I don't know where to start" | Yes | S | New |
| 11 | A search over the whole index in the browser, without a server | "I want to cross the data" | Yes | S–M | New |
| 12 | A guide for AI assistants (`llms.txt`) | "The assistant doesn't find the right link" | Yes | S | New |
| 13 | Archive copies with a code to cite them (DOI) | "I have to cite the data in a study" | Yes | S | New |
| 14 | A catalogue of the data found, for dati.gov.it (DCAT-AP_IT) | "The municipality has no catalogue" | Yes | M | New: it depends on AgID |

## For municipalities

| No. | Idea | Which problem it solves | Do we have the data? | Effort | State |
|---|---|---|---|---|---|
| 15 | [How others did it](DATA-USES.md#2-how-others-did-it): search the by-laws of similar municipalities | "We start from scratch" | Yes, in the municipalities we read | M | **Tried**: 15 useful documents out of 24 |
| 16 | [A page for municipalities](DATA-USES.md#4-a-page-for-municipalities): what to fix and how, by supplier too | "We don't know what is wrong" | Yes | M | Studied |
| 17 | [An open waste calendar](DATA-USES.md#6-an-open-waste-calendar): from a table to a page, the phone and data | "The calendar is a PDF" | The municipality creates it | M–L | Studied |
| 18 | Practical guides: CSV in place of PDF, a robots.txt open to transparency | "We don't know how it is done" | Not needed | S | New |
| 19 | A free publisher of real-time bus data | "We locate the vehicles but don't publish" | The operator has it | L | New |

## Set aside

| No. | Idea | Why |
|---|---|---|
| 20 | Paid alerts and guaranteed access for companies | The project is not for profit. The rule stays: what serves citizens is [free for good](DATA-USES.md#who-pays) |
| 21 | A map and rankings with the scores | The score is set aside ([roadmap](ROADMAP.md), milestone 6) |
| 22 | Comparing the accounts of municipalities | Our files are almost all PDFs; Cruscotto Italia and Openbilanci already exist |

The ideas about the game have their own place in [VISION.md](VISION.md#the-municipality-as-a-video-game).

## How to add an idea

One sentence is enough. It takes the first free number and comes in as "New". When we study it we answer five questions:

1. Which problem does it solve, and for whom?
2. What data does it need, and in how many municipalities do we have it today?
3. Who does it already?
4. How much effort does it take, and who maintains it?
5. What can go wrong?
