using ItalianOpenData.Discovery;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.National;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

/// <summary>What the real catalog/transparency-sections.yaml takes and leaves, on titles of the kind municipalities write.</summary>
public class CatalogSectionsTests
{
    [Theory]
    [InlineData("A33", "Costo complessivo del personale non a tempo indeterminato - anno 2025", true)]
    [InlineData("A33", "Dati_personale_a_tempo_determinato_2024", true)]
    [InlineData("A33", "Il Comune non ha personale a tempo determinato", true)]
    [InlineData("A33", "Elenco del personale a tempo determinato 2025", false)]
    [InlineData("A33", "Assunzione a tempo determinato di un istruttore tecnico 2025", false)]
    [InlineData("A33", "Proroga contratto personale a tempo determinato", false)]
    [InlineData("A34", "Ordinanza n. 12 del 03/02/2025", true)]
    [InlineData("A34", "Interventi straordinari e di emergenza", false)]
    [InlineData("A34", "Attestazione assenza interventi straordinari d'emergenza", false)]
    [InlineData("A35", "Consorzio acquedotto - dati 2024", true)]
    [InlineData("A35", "Non esistono enti di diritto privato controllati", true)]
    [InlineData("A35", "Avviso pubblico per la concessione di contributi ad associazioni 2025", false)]
    [InlineData("A35", "Il buono scuola 2025", false)]
    [InlineData("A33", "Approvazione piano dei fabbisogni di personale a tempo determinato 2025", false)]
    [InlineData("A33", "Accordo tra enti per l'uso del personale a tempo determinato", false)]
    [InlineData("A35", "Nomina del rappresentante del Comune nella fondazione", false)]
    [InlineData("A35", "Dichiarazione di insussistenza cause di inconferibilità", false)]
    [InlineData("A13", "Piano degli indicatori e dei risultati attesi di bilancio 2026", true)]
    [InlineData("A13", "Allegato 2-a", true)]
    [InlineData("A13", "Rilevazione della tempestività dei pagamenti", false)]
    [InlineData("A13", "DUP 2026-2028 nota di aggiornamento", false)]
    [InlineData("A13", "Allegato 5 piano indicatori - variazione di bilancio 2025", true)]
    [InlineData("A14", "Servizi erogati anno 2024", true)]
    [InlineData("A14", "Costi contabilizzati 2025", true)]
    [InlineData("A14", "Anno 2024", true)]
    [InlineData("A14", "Impegno di spesa per acquisto titoli di viaggio 2025", false)]
    [InlineData("A15", "Ammontare complessivo dei premi effettivamente distribuiti anno 2025", true)]
    [InlineData("A15", "fondo 2024", true)]
    [InlineData("A15", "Premi performance PO 2024", false)]
    [InlineData("A15", "Liquidazione indennità di risultato anno 2025", false)]
    [InlineData("A15", "Piano della performance 2025", false)]
    [InlineData("A16", "Canoni di locazione percepiti 2025", true)]
    [InlineData("A16", "Contratto di locazione alloggio 2025", false)]
    [InlineData("A16", "Liquidazione mensilità aprile 2025 relative alla locazione di una porzione di immobile", false)]
    [InlineData("A17", "Dati società partecipate 2024", true)]
    [InlineData("A17", "Incarichi di amministratori delle società partecipate", false)]
    [InlineData("A18", "Relazione annuale RPCT 2025", true)]
    [InlineData("A18", "Relazione sulla performance 2025", false)]
    [InlineData("A19", "Ammontare complessivo dei debiti e numero delle imprese creditrici 2025", true)]
    [InlineData("A19", "Indicatore di tempestività dei pagamenti 2025", false)]
    [InlineData("A19", "Elenco fatture da pagare e ammontare complessivo 2025", false)]
    [InlineData("A20", "Parere del revisore sul bilancio di previsione 2027/2029", true)]
    [InlineData("A20", "Relazione al Rendiconto della Gestione Esercizio 2024", true)]
    [InlineData("A20", "2026", true)]
    [InlineData("A20", "Parere su 2^ variazione di bilancio 2026/2028", false)]
    [InlineData("A20", "Parere_sulla_nota_di_aggiornamento_al_DUP_2026_2028", false)]
    [InlineData("A20", "Relazione del segretario comunale sui controlli interni 2023", false)]
    [InlineData("A20", "Verbale n. 3 del 12/06/2026 del Revisore Mario Rossi", false)]
    [InlineData("A20", "Parere del Revisore Unico dei Conti sul rendiconto 2025", true)]
    [InlineData("A20", "PARERE DEL REVISORE UNICO DI REVISIONE SULLA PROPOSTA DI BILANCIO", true)]
    [InlineData("A20", "Parere Revisore Bilancio di previsione 2025", true)]
    [InlineData("A20", "PARERE REVISORE BILANCIO PREVISIONE 2025", true)]
    [InlineData("A20", "RELAZIONE REVISORE SU RENDICONTO 2023", true)]
    [InlineData("A21", "Deliberazione n. 72/2024/PRSE", true)]
    [InlineData("A21", "Decreto di discarico n. 344/2024 relativo al conto giudiziale 18681", false)]
    [InlineData("A21", "Elenco delle spese di rappresentanza anno 2022", false)]
    [InlineData("A22", "Griglia di rilevazione 2025", true)]
    [InlineData("A22", "Attestazione OIV 2024", true)]
    [InlineData("A22", "Validazione relazione performance 2024", false)]
    [InlineData("A23", "Registro degli accessi - 1° semestre 2026", true)]
    [InlineData("A23", "Istituzione del registro delle domande di accesso", false)]
    [InlineData("A24", "Obiettivi di accessibilità 2026", true)]
    [InlineData("A24", "Elenco base dati in gestione", true)]
    [InlineData("A24", "PIAO 2026-2028", false)]
    [InlineData("A25", "Carta dei servizi del nido comunale - anno 2024", true)]
    [InlineData("A25", "Carta della qualità del servizio integrato di gestione dei rifiuti urbani", true)]
    [InlineData("A25", "Costi contabilizzati dei servizi erogati agli utenti", false)]
    [InlineData("A26", "Tabella dei procedimenti con tempi e responsabili", true)]
    [InlineData("A26", "Avvio del procedimento per abbandono di rifiuti", false)]
    [InlineData("A27", "Regolamento per la concessione di contributi", true)]
    [InlineData("A27", "Liquidazione contributo parrocchia", false)]
    [InlineData("A27", "Impegno di spesa per contributo secondo i criteri della delibera 12", false)]
    [InlineData("A28", "Statuto comunale", true)]
    [InlineData("A28", "Regolamento di polizia urbana", true)]
    [InlineData("A28", "PIAO 2025/2027", false)]
    [InlineData("A28", "Regolamento (UE) 2016/679", false)]
    [InlineData("A28", "Statuto · Statuti e leggi regionali", true)]
    [InlineData("A28", "L. R. Sicilia 10 luglio 2015, n. 12 · Statuti e leggi regionali", false)]
    [InlineData("A29", "Organigramma dell'Ente al 01/12/2026", true)]
    [InlineData("A29", "Delega delle funzioni di ufficiale elettorale", false)]
    [InlineData("A30", "Contratto collettivo decentrato integrativo anno 2024", true)]
    [InlineData("A30", "Accordo progressioni orizzontali 2024", false)]
    [InlineData("A30", "Liquidazione fondo risorse decentrate anno 2024", false)]
    [InlineData("A31", "Relazione sulla performance 2025", true)]
    [InlineData("A31", "Relazione sul piano della performance anno 2022", true)]
    [InlineData("A31", "Piano della performance 2024", false)]
    [InlineData("A31", "Schede valutazione performance 2023", false)]
    [InlineData("A31", "Valutazione della performance individuale del personale 2025", false)]
    [InlineData("A32", "Concorso pubblico per esami per la copertura di n. 1 posto di Istruttore tecnico", true)]
    [InlineData("A32", "AVVISO DI MOBILITA' VOLONTARIA ESTERNA PER LA COPERTURA DI UN POSTO DI ISTRUTTORE", true)]
    [InlineData("A32", "Graduatoria finale · Concorso per istruttore tecnico", false)]
    [InlineData("A32", "Elenco ammessi alla prova orale · Bando di concorso pubblico per esami", false)]
    [InlineData("A32", "Diario delle prove · Bando di concorso pubblico per esami", false)]
    [InlineData("A32", "Verbale n. 5 · Bando di concorso pubblico per titoli ed esami", false)]
    [InlineData("A32", "Nomina della commissione · Concorso pubblico istruttore", false)]
    [InlineData("A32", "Concorso di idee per intitolazione nuova scuola primaria", false)]
    [InlineData("A32", "Interpello per il conferimento dell'incarico di Elevata Qualificazione", false)]
    [InlineData("A32", "Concorso pubblico per funzionario dell'area dell'elevata qualificazione", true)]
    [InlineData("A32", "Avviso per la progressione tra le aree riservato al personale interno", false)]
    public void Tells_the_publications_apart(string dataset, string title, bool expected) =>
        Assert.Equal(expected, Sections().Targets.Single(t => t.Dataset == dataset).Accepts(title));

    /// <summary>A call shares its publication with the papers that name the candidates: the file must say itself that it is the call.</summary>
    [Theory]
    [InlineData("Bando istruttore tecnico.pdf", "https://x.it/f/1", 9, true)]
    [InlineData("allegato", "https://x.it/f/bando_concorso_2026.pdf", 9, true)]
    [InlineData("", "https://x.it/getfile?id=12", 1, true)]
    [InlineData("", "https://x.it/getfile?id=12", 2, false)]
    [InlineData("Scan5682", "https://x.it/f/2", 1, false)]
    [InlineData("gradautoria_finale", "https://x.it/f/3", 1, false)]
    [InlineData("Prove concorso", "https://x.it/f/7", 2, false)]
    [InlineData("Graduatoria_concorso.pdf", "https://x.it/f/4", 1, false)]
    [InlineData("AVVISO Elenco Ammessi prova orale", "https://x.it/f/5", 3, false)]
    [InlineData("avviso.pdf", "https://x.it/f/graduatoria-finale.pdf", 3, false)]
    [InlineData("bando-nomina-commissione.pdf", "https://x.it/f/6", 3, false)]
    public void Of_a_competition_only_the_file_of_the_call_is_kept(string name, string url, int files, bool expected) =>
        Assert.Equal(expected, Sections().Targets.Single(t => t.Dataset == "A32").AcceptsFile("Concorso pubblico per istruttore", new DiscoveredDocument(url, name, "PDF"), files));

    [Theory]
    [InlineData("A29", "Curriculum_responsabile.pdf", false)]
    [InlineData("A29", "Organigramma 2026.pdf", true)]
    [InlineData("A10", "dichiarazione_incompatibilita.pdf", false)]
    public void No_dataset_keeps_a_file_about_a_person(string dataset, string name, bool expected) =>
        Assert.Equal(expected, Sections().Targets.Single(t => t.Dataset == dataset).AcceptsFile("Documenti", new DiscoveredDocument("https://x.it/f/1", name, "PDF"), 1));

    [Theory]
    [InlineData("Bando di concorso", "2026-02-01", true)]
    [InlineData("Bando di concorso", "2025-12-23", false)]
    [InlineData("Bando di concorso 2026", null, true)]
    [InlineData("Bando di concorso 2025", null, null)]
    [InlineData("Bando di concorso 2021", null, false)]
    [InlineData("Bando di concorso", null, null)]
    public void A_call_is_kept_for_twelve_months(string title, string? published, bool? expected)
    {
        var target = Sections().Targets.Single(t => t.Dataset == "A32");
        var item = new Publication { Title = title, PublishedOn = published is null ? null : DateOnly.Parse(published, System.Globalization.CultureInfo.InvariantCulture) };
        Assert.Equal(expected, target.IsRecent(item, new DateOnly(2026, 12, 24)));
    }

    [Fact]
    public void Every_mandatory_dataset_has_its_section()
    {
        var (catalog, sections) = Load();
        var national = NationalCatalog.Load(RepoPaths.FindRoot(AppContext.BaseDirectory)!, catalog, new Diagnostics())!.Pages.Select(p => p.Dataset).ToList(); // these are not read on the sites of the municipalities
        Assert.Equal(["A36"], national);
        Assert.Equal(catalog.Datasets.Where(d => d.Category == "A").Select(d => d.Id).Except(national), sections.Targets.Select(t => t.Dataset));
    }

    [Fact]
    public void The_requests_of_a_municipality_are_enough_for_every_dataset()
    {
        // Otherwise the last ones of the catalog lose their files wherever each publication has a page of its own.
        var (catalog, sections) = Load();
        var options = new DiscoveryOptions();
        var needed = sections.Targets.Sum(t => catalog.Dataset(t.Dataset)!.Frequency.ExpectedPeriodKind() is null or PeriodKind.Current
            ? options.MaxDocumentRequestsWithoutPeriods
            : options.MaxDocumentRequestsPerDataset);
        Assert.InRange(options.MaxDocumentRequests, needed, needed * 2);
    }

    private static TransparencySections Sections() => Load().Sections;

    private static (Catalog Catalog, TransparencySections Sections) Load()
    {
        var root = RepoPaths.FindRoot(AppContext.BaseDirectory)!;
        var catalog = RepositoryLoader.LoadCatalog(root, new Diagnostics())!;
        return (catalog, TransparencySections.Load(root, catalog, new Diagnostics())!);
    }
}
