using ItalianOpenData.Scoring;

namespace ItalianOpenData.Site;

/// <summary>The short names of the datasets, for the lists and the filters, and which of them have a place on the site.</summary>
public static class DatasetNames
{
    private static readonly Dictionary<string, (string En, string It)> Known = new(StringComparer.Ordinal)
    {
        ["A01"] = ("Budget", "Bilancio di previsione"),
        ["A02"] = ("Accounts", "Rendiconto"),
        ["A03"] = ("Payments", "Pagamenti"),
        ["A04"] = ("Payment times", "Tempi di pagamento"),
        ["A05"] = ("Grants", "Contributi"),
        ["A06"] = ("Staff", "Personale"),
        ["A07"] = ("Absences", "Assenze"),
        ["A08"] = ("Real estate", "Immobili"),
        ["A09"] = ("Public works", "Opere pubbliche"),
        ["A10"] = ("Town planning", "Urbanistica"),
        ["A11"] = ("Environment", "Ambiente"),
        ["A12"] = ("PIAO", "PIAO"),
        ["A13"] = ("Budget indicators", "Indicatori di bilancio"),
        ["A14"] = ("Cost of services", "Costo dei servizi"),
        ["A15"] = ("Bonuses", "Premi"),
        ["A16"] = ("Rents", "Affitti"),
        ["A17"] = ("Companies", "Società partecipate"),
        ["A18"] = ("Anti-corruption", "Anticorruzione"),
        ["A19"] = ("Debts", "Debiti"),
        ["A20"] = ("Auditors", "Revisori"),
        ["A21"] = ("Court of Auditors", "Corte dei conti"),
        ["A22"] = ("Transparency check", "Verifica trasparenza"),
        ["A23"] = ("Access requests", "Richieste di accesso"),
        ["A24"] = ("Accessibility and data", "Accessibilità e dati"),
        ["A25"] = ("Service charter", "Carta dei servizi"),
        ["A26"] = ("Procedures", "Procedimenti"),
        ["A27"] = ("Grant criteria", "Criteri contributi"),
        ["A28"] = ("Statute, by-laws", "Statuto e regolamenti"),
        ["A29"] = ("Organisation chart", "Organigramma"),
        ["A30"] = ("Staff agreements", "Accordi sul personale"),
        ["A31"] = ("Performance", "Performance"),
        ["A32"] = ("Job competitions", "Concorsi"),
        ["A33"] = ("Temporary staff", "Personale a termine"),
        ["A34"] = ("Emergencies", "Emergenze"),
        ["A35"] = ("Other bodies", "Altri enti controllati"),
        ["A36"] = ("Traffic fines", "Multe stradali"),
        ["B01"] = ("Buses", "Autobus"),
        ["B02"] = ("Live buses", "Autobus in tempo reale"),
        ["B03"] = ("Waste calendar", "Calendario rifiuti"),
        ["B04"] = ("Facilities", "Strutture"),
        ["B05"] = ("Parking", "Parcheggi e ZTL"),
        ["B06"] = ("Defibrillators", "Defibrillatori"),
        ["B07"] = ("Events", "Eventi"),
        ["B08"] = ("Wi-Fi", "Wi-Fi"),
        ["B09"] = ("Markets", "Mercati"),
        ["C01"] = ("Population", "Popolazione"),
        ["C03"] = ("Receipts and payments", "Incassi e pagamenti"),
        ["C04"] = ("Waste and recycling", "Rifiuti e differenziata"),
        ["C05"] = ("Contracts over the EU thresholds", "Appalti sopra soglia UE"),
        ["C06"] = ("Digital projects (PNRR)", "Progetti digitali PNRR"),
        ["C08"] = ("Elections", "Elezioni"),
        ["C09"] = ("Land consumption", "Consumo di suolo"),
        ["C10"] = ("Pharmacies", "Farmacie"),
        ["C11"] = ("Schools", "Scuole"),
        ["C12"] = ("Employees", "Dipendenti"),
        ["C13"] = ("Fuel stations", "Distributori"),
        ["C14"] = ("Charging stations", "Colonnine di ricarica"),
        ["C15"] = ("Incomes", "Redditi"),
        ["C16"] = ("Road accidents", "Incidenti stradali"),
        ["C17"] = ("Broadband", "Banda larga"),
        ["C18"] = ("Earthquakes, landslides, floods", "Terremoti, frane, alluvioni"),
        ["C19"] = ("Hospitals", "Ospedali"),
    };

    /// <summary>
    /// Whether the dataset has its place, there or not, in every municipality: what the municipality is expected to
    /// publish. What other bodies hold (category C) gets one, and a name above, when we start to look for it, or to lead to a portal that has it.
    /// </summary>
    public static bool HasPlace(DatasetScore d) => d.Holder == "municipality" || Known.ContainsKey(d.Id);

    /// <summary>Whether the law asks every municipality for it (category A); the others are services, published by choice.</summary>
    public static bool IsMandatory(DatasetScore d) => d.Category == "A";

    /// <summary>The short name of a dataset; the title of the catalog for one without.</summary>
    public static string Short(DatasetScore d) => Known.TryGetValue(d.Id, out var k) ? L.T(k.En, k.It) : SitePages.Title(d);
}
