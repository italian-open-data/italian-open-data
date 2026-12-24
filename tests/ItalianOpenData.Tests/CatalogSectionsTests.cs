using ItalianOpenData.Discovery;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

/// <summary>What the real catalog/transparency-sections.yaml takes and leaves, on titles of the kind municipalities write.</summary>
public class CatalogSectionsTests
{
    [Theory]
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
    public void Tells_the_publications_apart(string dataset, string title, bool expected) =>
        Assert.Equal(expected, Sections().Targets.Single(t => t.Dataset == dataset).Accepts(title));

    [Fact]
    public void Every_mandatory_dataset_has_its_section()
    {
        var (catalog, sections) = Load();
        Assert.Equal(catalog.Datasets.Where(d => d.Category == "A").Select(d => d.Id), sections.Targets.Select(t => t.Dataset));
    }

    private static TransparencySections Sections() => Load().Sections;

    private static (Catalog Catalog, TransparencySections Sections) Load()
    {
        var root = RepoPaths.FindRoot(AppContext.BaseDirectory)!;
        var catalog = RepositoryLoader.LoadCatalog(root, new Diagnostics())!;
        return (catalog, TransparencySections.Load(root, catalog, new Diagnostics())!);
    }
}
