# Richiesta di accesso automatico ai portali "Amministrazione Trasparente" Halley

**A:** Halley Informatica S.r.l. (assistenza / ufficio tecnico)
**Oggetto:** Accesso in sola lettura, a bassa frequenza, alle sezioni "Amministrazione Trasparente" dei comuni clienti, per il progetto open source Italian Open Data

Buongiorno,

vi scrivo per il progetto **Italian Open Data** (https://github.com/italian-open-data/italian-open-data). È un indice pubblico e open source dei dati che i comuni pubblicano in "Amministrazione Trasparente" ai sensi del D.Lgs. 33/2013. Partiamo dalla provincia di Foggia.

Il progetto **indicizza e non copia**. Per ogni dataset (bilanci, indicatore di tempestività dei pagamenti, dotazione organica, opere pubbliche, ecc.) registra soltanto:

- dove è pubblicato, con un link alla pagina del comune;
- il periodo;
- il formato;
- se il link funziona.

Non scarica né ripubblica documenti. Non legge l'albo pretorio. Non memorizza dati personali.

**Il problema.** Molti comuni della provincia usano la vostra piattaforma. Il nostro programma però non riesce a leggerne le pagine, per due motivi:

1. il server che ospita i portali trasparenza (`*.halleyweb.it`, `www.halleyweb.com`, `egov.hseweb.it`, indirizzo 195.78.210.236) chiude le connessioni provenienti da data center cloud, dove gira il nostro controllo settimanale automatico;
2. il `robots.txt` dei siti istituzionali ospitati da voi vieta l'accesso a tutti i bot non elencati per nome.

Rispettiamo entrambe le scelte e non le aggiriamo. Per questo oggi quei comuni risultano nel nostro indice come "non leggibili", anche quando pubblicano tutto correttamente. È un peccato per loro e per i cittadini.

**La richiesta.** Vi chiediamo se è possibile una di queste soluzioni:

- aggiungere al `robots.txt` delle sezioni trasparenza il nostro agente, come già fate per altri (per esempio `WebsiteAssistant`):
  ```
  User-agent: ItalianOpenDataBot
  Allow: /
  ```
  e accettare le sue connessioni anche da indirizzi cloud (GitHub Actions);
- oppure indicarci un canale ufficiale (export, feed o API in sola lettura) da cui leggere gli stessi elenchi di pubblicazioni.

**I nostri impegni.**

| | |
|---|---|
| Identità | User-Agent `ItalianOpenDataBot/0.1 (+https://github.com/italian-open-data/italian-open-data)`; codice pubblico |
| Frequenza | ogni link al massimo una volta a settimana, ogni comune riletto al massimo una volta al mese, distribuiti sulle notti; al massimo una richiesta ogni 2 secondi per host |
| Volume | la ricerca dei dataset legge al massimo circa 60 pagine per comune, una volta al mese; il controllo dei link verifica i link già indicizzati con richieste condizionali (ETag / Last-Modified) |
| Ambito | solo le sezioni di "Amministrazione Trasparente" elencate nell'Allegato 1 della delibera ANAC; mai l'albo pretorio, mai aree riservate |
| Rispetto | seguiamo sempre `robots.txt`; ci fermiamo subito se ce lo chiedete |
| Contatto | issue sul repository GitHub, o rispondendo a questa email |

Siamo disponibili anche ad adeguare frequenza, orari o volumi alle vostre esigenze.

Grazie per l'attenzione,

_[nome e contatto di chi invia]_
