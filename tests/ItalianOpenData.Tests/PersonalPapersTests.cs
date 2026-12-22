using ItalianOpenData.Discovery;

namespace ItalianOpenData.Tests;

public class PersonalPapersTests
{
    [Theory]
    [InlineData("CURRICULUM_VITAE ROSSI MARIO - ANNO 2024", true)]
    [InlineData("Dichiarazione sostitutiva dell'atto di notorietà Dip. ROSSI Mario", true)]
    [InlineData("Dichiarazione di insussistenza cause di incompatibilità", true)]
    [InlineData("Dichiarazione insussistenza debiti fuori bilancio 2024", false)]
    [InlineData("Graduatoria istruttore contabile cat C1", true)]
    [InlineData("Decreto nomina Segretario reggente a scavalco dott.ssa Rossi Maria dal 15/05/2026", true)]
    [InlineData("dott..ssa Rossi Maria dal 20/05/2025 al 18/07/2025", true)]
    [InlineData("Variante chiesta dal Sig. Bianchi", true)]
    [InlineData("Relazione geologica arch. Rossi", true)]
    [InlineData("Approvazione del programma triennale dei lavori pubblici 2026-2028 e nomina del RUP", false)]
    [InlineData("Denominazione e nominativi degli uffici", false)]
    [InlineData("Dott. n. 5 del 2025", false)]
    [InlineData("Piano di Governo del Territorio", false)]
    public void Recognises_papers_about_one_person(string title, bool expected) => Assert.Equal(expected, PersonalPapers.Is(title));

    [Fact]
    public void Papers_found_before_the_rule_are_dropped()
    {
        static DiscoveredEdition Edition(string period, params string[] titles) =>
            new() { Period = period, ItemCount = titles.Length, Items = titles.Select(t => new DiscoveredItem { Title = t }).ToList() };
        var both = new DatasetDiscovery { Dataset = "A06", Outcome = "found", Editions = [Edition("2024", "Curriculum vitae Rossi", "Dotazione organica 2024"), Edition("2023", "Curriculum vitae Rossi")] };
        var only = new DatasetDiscovery { Dataset = "A10", Outcome = "found", WithoutPeriod = ["Dichiarazione sostitutiva Rossi"] };
        var withheld = new DatasetDiscovery { Dataset = "A05", Outcome = "found", Editions = [new() { Period = "2024", ItemCount = 7, Withheld = true }] };

        PersonalPapers.RemoveFrom(new MunicipalityDiscovery { IstatCode = "110099", Name = "Esempio", Platform = "x", Datasets = [both, only, withheld] });

        var left = Assert.Single(both.Editions);
        Assert.Equal((1, "Dotazione organica 2024"), (left.ItemCount, Assert.Single(left.Items).Title));
        Assert.Equal("no_matching_items", only.Outcome);
        Assert.Equal(("found", 7), (withheld.Outcome, Assert.Single(withheld.Editions).ItemCount));
    }
}
