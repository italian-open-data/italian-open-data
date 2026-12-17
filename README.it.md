# Italian Open Data

**Un indice indipendente, costruito da cittadini, dei dati pubblici pubblicati dai comuni italiani:
cosa esiste, dove si trova, in che stato è e cosa manca.**

🇬🇧 [Read in English](README.md)

Gli enti pubblici pubblicano molti dati, ma sono sparsi su centinaia di siti, spesso in formati
che nessuno può riutilizzare, e nessuno tiene traccia di ciò che manca. Questo progetto tiene
quella traccia, in modo aperto:

- un **catalogo** dei dati che ogni comune dovrebbe pubblicare;
- per ogni comune, **una scheda per ogni dato**: dove si trova, quali edizioni esistono, in che formato;
- un **controllo automatico** settimanale di ogni link: funziona? il contenuto è cambiato? che
  formato ha davvero il file? è un PDF scansionato, o una pagina web al posto del file?
- un **punteggio trasparente** per ogni comune, con le azioni concrete per migliorarlo;
- una **pagina pubblica di statistiche** con i dati aggregati, e tutti i dati grezzi come open data.

**Indicizziamo, non copiamo**: i dati restano alla loro fonte ufficiale. Conserviamo le
descrizioni, l'esito dei controlli e l'impronta digitale (hash) dei file.

<!-- iod:stats:start -->
## Gli ultimi numeri

*Aggiornati automaticamente dal giro settimanale del 2026-12-17 · metodo di punteggio v0.1*

| | |
|---|---:|
| Comuni indicizzati | **21** |
| Dataset censiti | **249** su 630 (39,5 %) |
| Pubblicati · Mancanti · Non applicabili | 184 · 63 · 2 |
| Link controllati | 835, funzionanti **99,8 %** |
| File leggibili da una macchina | **0,8 %** dei link funzionanti (CSV, JSON, XML, GTFS…) |

| Comune | Indice di pubblicazione | Indice di copertura | Censimento |
|---|---:|---:|---:|
| Biccari | 57,5 | 91,7 | 40 % |
| Carapelle | 40,1 | 66,7 | 30 % |
| Casalvecchio di Puglia | 66,5 | 100 | 36,7 % |
| Castelluccio dei Sauri | 44,2 | 54,5 | 36,7 % |
| Castelnuovo della Daunia | 53,9 | 91,7 | 40 % |
| Celenza Valfortore | 32,9 | 50 | 33,3 % |
| Celle di San Vito | 36,6 | 54,5 | 36,7 % |
| Cerignola | 33,8 | 37,5 | 26,7 % |
| Deliceto | 58 | 90 | 33,3 % |
| Faeto | 44,8 | 63,6 | 36,7 % |
| Foggia | 61,5 | 75 | 66,7 % |
| Manfredonia | 63,6 | 100 | 36,7 % |
| Monte Sant'Angelo | 63,6 | 91,7 | 40 % |
| Motta Montecorvino | 56,7 | 91,7 | 40 % |
| Ordona | 47,9 | 63,6 | 36,7 % |
| Orsara di Puglia | 57,9 | 90,9 | 36,7 % |
| Pietramontecorvino | 47,3 | 75 | 40 % |
| Stornara | 22,7 | 47,4 | 70 % |
| Troia | 62,6 | 100 | 36,7 % |
| Vico del Gargano | 58 | 83,3 | 40 % |
| Volturara Appula | 32,7 | 45,5 | 36,7 % |

In ordine alfabetico: comuni di dimensione diversa, e censiti in misura diversa, non sono confrontabili. 🏆 **[Classifiche](https://italian-open-data.github.io/italian-open-data/rankings.html)**: solo categoria A, stessa dimensione, solo comuni censiti per intero.

**Censimento delle piattaforme** (61 comuni): piattaforma riconosciuta per 60, il robots.txt vieta l'accesso automatico per 21, sito irraggiungibile dal cloud per 12 → [dettagli](survey/README.md)

📊 **[Apri la pagina delle statistiche](https://italian-open-data.github.io/italian-open-data/)**: grafici, storico e tutti i dati in formato aperto.
<!-- iod:stats:end -->

## La sperimentazione

Tre comuni di dimensioni diverse in provincia di Foggia:
**Foggia** (grande), **Cerignola** (medio) e **Stornara** (piccolo).
→ [Sfoglia i territori](territories/)

## Perché in inglese?

Il repository, i file YAML e il codice sono in inglese, per dare al progetto un'impronta
internazionale e permettere a chiunque di riusarlo o di contribuire. La documentazione principale è
tradotta in italiano nella cartella [`docs/it/`](docs/it/):

- [Piano d'azione](docs/it/PIANO.md)
- [Metodologia del punteggio](docs/it/METODOLOGIA.md)
- [Punti aperti](docs/it/PUNTI-APERTI.md): questioni messe da parte per più avanti
- [Come contribuire](docs/it/CONTRIBUIRE.md): per censire un dato bastano un browser e un file YAML

I report dei comuni sono in inglese, ma usano termini semplici e codici stabili (A01, B03…)
che si ritrovano nel catalogo, dove ogni voce ha anche il titolo italiano (`title_it`).

## Licenze

- Codice: [MIT](LICENSE)
- Catalogo, schede, osservazioni e punteggi: [CC BY 4.0](LICENSE-DATA)

I dati collegati da questo archivio appartengono a chi li pubblica e mantengono le loro licenze.

---

*Italian Open Data è un progetto civico e indipendente. Non è affiliato ad alcuna pubblica
amministrazione.*
