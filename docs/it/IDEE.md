# Il cesto delle idee

*Aperto il 31 dicembre 2026. [English](../IDEAS.md)*

> Se un dato è pubblico, lo trovi qui.

Lo scopo è informatizzare l'Italia, senza scopo di lucro: rendere facile l'accesso ai dati per i cittadini e per chi vuole costruire software gratuito.

Qui si raccolgono le idee man mano che vengono, senza impegno. **Entrare nel cesto non vuol dire essere costruita:** un'idea si studia, si prova in piccolo, e solo allora si sceglie.

## Come si legge

| Stato | Vuol dire |
|---|---|
| **Nuova** | Scritta, non ancora studiata |
| **Studiata** | Sappiamo a chi serve, quali dati richiede e se li abbiamo |
| **Provata** | Verificata in piccolo su dati veri |
| **Scelta** | Chi guida il progetto ha deciso di costruirla |
| **In parte fatta** | Una parte esiste già |
| **Da parte** | Non ora, con il motivo |

**Fatica:** P piccola, M media, G grande. Il numero di un'idea non cambia mai, così si può citare.

## Per i cittadini

| N. | Idea | Quale problema risolve | I dati ci sono? | Fatica | Stato |
|---|---|---|---|---|---|
| 1 | [Trova un dato](USI-DEI-DATI.md#1-trova-un-dato): una ricerca con parole di tutti i giorni | «Non so dove cercare» | In parte: risposta diretta a 4,7 domande su 11 | M | **Provata** |
| 2 | [I servizi che mancano](USI-DEI-DATI.md#3-i-servizi-che-mancano): i comuni senza farmacia, scuola o distributore | «Il paese perde servizi» | Sì; mancano le distanze | P–M | Studiata |
| 3 | [Chiedi al comune](USI-DEI-DATI.md#5-chiedi-al-comune): la richiesta di accesso civico già scritta | «Il dato non c'è, e ora?» | In parte | P | Studiata |
| 4 | Che cosa mi serve ogni giorno: rifiuti, autobus, farmacie in una pagina | «Sono in posti diversi» | Link sì, contenuto del calendario no | M | Nuova |
| 5 | Mi sono appena trasferito: che cosa sapere del nuovo comune | «Non conosco i servizi» | In parte | M | Nuova |
| 6 | Aiuti e concorsi del mio comune, con le scadenze | «Me li perdo» | Pochi comuni, senza scadenze | G | Nuova |
| 7 | Avvisi sulle novità di un comune (feed RSS), senza iscrizione | «Non so quando esce qualcosa» | Sì, di solito una volta al mese | P | Nuova |
| 23 | **La pagina del comune**: si cerca solo il comune, e una pagina riassume domande e risposte, compreso ciò che non si trova. È la forma proposta per la 1 e comprende la 4 | «Voglio capire il mio comune a colpo d'occhio» | In parte: in metà dei comuni almeno 26 dati su 64 hanno una fonte; molti numeri si possono leggere in diretta da Cruscotto Italia | M | **Scelta**: prima versione nel repository `pagina-del-comune` |
| 24 | **Punteggio da 0 a 100** nella pagina del comune (23): la parte dei dati cercati che troviamo, da qualunque ente ufficiale. Non è un voto al comune e non fa classifiche | «Quanto è aperto il mio comune?» | Sì | P | **Scelta**, con la 23 |
| 25 | **Traguardi** del comune ([regole](VISIONE.md)), come passo successivo alla 23 | «Qual è il prossimo passo?» | Sì, in gran parte | M | Nuova |
| 8 | Mappa del comune: defibrillatori, Wi-Fi, parcheggi, mercati | «Dov'è il più vicino?» | Solo in poche zone | G | Da parte: mancano i dati |

## Per chi costruisce software gratuito

| N. | Idea | Quale problema risolve | I dati ci sono? | Fatica | Stato |
|---|---|---|---|---|---|
| 9 | Dati facili da prendere: un file per comune e il database completo, documentati | «Devo leggere 7.894 siti» | Sì | M | In parte fatta: [file per comune](FILE-DEL-COMUNE.md) e database nelle release |
| 10 | Esempi pronti e una guida «costruisci la tua prima app» | «Non so da dove partire» | Sì | P | Nuova |
| 11 | Ricerca su tutto l'indice nel browser, senza server | «Voglio incrociare i dati» | Sì | P–M | Nuova |
| 12 | Guida per gli assistenti AI (`llms.txt`) | «L'assistente non trova il link giusto» | Sì | P | Nuova |
| 13 | Copie d'archivio con un codice per citarle (DOI) | «Devo citare i dati in una ricerca» | Sì | P | Nuova |
| 14 | Catalogo dei dati trovati per dati.gov.it (DCAT-AP_IT) | «Il comune non ha un catalogo» | Sì | M | Nuova: dipende da AgID |

## Per i comuni

| N. | Idea | Quale problema risolve | I dati ci sono? | Fatica | Stato |
|---|---|---|---|---|---|
| 15 | [Come hanno fatto gli altri](USI-DEI-DATI.md#2-come-hanno-fatto-gli-altri): cercare i regolamenti di comuni simili | «Ripartiamo da zero» | Sì, nei comuni letti | M | **Provata**: 15 documenti utili su 24 |
| 16 | [Scheda per i comuni](USI-DEI-DATI.md#4-scheda-per-i-comuni): che cosa sistemare e come, anche per fornitore | «Non sappiamo che cosa non va» | Sì | M | Studiata |
| 17 | [Calendario dei rifiuti aperto](USI-DEI-DATI.md#6-calendario-dei-rifiuti-aperto): da una tabella a pagina, telefono e dati | «Il calendario è un PDF» | Lo crea il comune | M–G | Studiata |
| 18 | Guide pratiche: CSV al posto dei PDF, robots.txt aperto alla trasparenza | «Non sappiamo come si fa» | Non servono | P | Nuova |
| 19 | Pubblicatore libero di autobus in tempo reale | «Localizziamo i mezzi ma non pubblichiamo» | Li ha l'azienda | G | Nuova |

## Da parte

| N. | Idea | Perché |
|---|---|---|
| 20 | Avvisi e accesso garantito a pagamento per le aziende | Il progetto è senza scopo di lucro. La regola resta: ciò che serve ai cittadini è [gratis per sempre](USI-DEI-DATI.md#chi-paga) |
| 21 | Mappa e classifiche con i punteggi | Il punteggio è messo da parte ([roadmap](ROADMAP.md), traguardo 6) |
| 22 | Confronto tra i conti dei comuni | I nostri file sono quasi tutti PDF; ci sono già Cruscotto Italia e Openbilanci |

Le idee sul gioco hanno il loro posto in [VISIONE.md](VISIONE.md#il-comune-come-videogioco).

## Come si aggiunge un'idea

Basta una frase. Prende il primo numero libero ed entra come «Nuova». Quando la studiamo rispondiamo a cinque domande:

1. Quale problema risolve, e a chi?
2. Quali dati richiede, e in quanti comuni li abbiamo oggi?
3. Chi lo fa già?
4. Quanta fatica costa, e chi la mantiene?
5. Che cosa può andare storto?
