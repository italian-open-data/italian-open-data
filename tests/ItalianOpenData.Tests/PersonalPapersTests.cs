using ItalianOpenData.Discovery;
using ItalianOpenData.Model;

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
    [InlineData("Permesso di costruire RSSMRA80A01H501U-01022024-1200.pdf", true)]
    [InlineData("Convenzione urbanistica con i Sigg. Rossi e Bianchi", true)]
    [InlineData("Variante richiedente: Rossi Mario", true)]
    [InlineData("Piano di lottizzazione eredi Rossi", true)]
    [InlineData("Permesso in deroga ditta Rossi Mario 2023", true)]
    [InlineData("Accordo pubblico privato ditta Rossi S.r.l. 2023", false)]
    [InlineData("Convenzione ditta ROSSI E FIGLI SPA", false)]
    [InlineData("Elenco delle ditte da espropriare", false)]
    [InlineData("Modulo per i richiedenti", false)]
    [InlineData("ROSSI MARIO_003.pdf", true)]
    [InlineData("Rossi Mario - dotazione organica", true)]
    [InlineData("De Rossi Anna Maria dotazione organica", true)]
    [InlineData("Dotazione organica", false)]
    [InlineData("prot. 1234 del 01-02-2024 osservazione ROSSI Mario", true)]
    [InlineData("AccordoRossiMario.pdf.p7m", true)]
    [InlineData("osservazione-rossi-mario", true)]
    [InlineData("Verbale n. 3 del revisore dei conti Mario Rossi", true)]
    [InlineData("Regolamento stalli rosa", false)]
    [InlineData("Pagamenti primo trimestre 2026", false)]
    [InlineData("PIAO Sant'Angelo", false)]
    [InlineData("Scuola primaria Giovanni Pascoli", false)]
    [InlineData("Lavori in via Mario Rossi", false)]
    [InlineData("Piano di zona Bassano Romano", false)]
    [InlineData("PIAO Fano Adriano", false)]
    [InlineData("Bilancio dell'azienda Mario Rossi", false)]
    [InlineData("Adesione al programma Marco Polo per gli scambi culturali tra gli istituti", false)]
    public void Recognises_papers_about_one_person(string title, bool expected) => Assert.Equal(expected, PersonalPapers.Is(title));

    [Fact]
    public void Records_of_the_program_lose_the_files_about_people()
    {
        const string Paper = "https://e.org/f/Curriculum%20vitae%20Rossi.pdf?x=1", File = "https://e.org/f/dotazione-2024.pdf";
        static DatasetRecord Record(string id, string by, params (string, string, string)[] files) =>
            new() { Expected = id, Status = DatasetStatus.Published, File = "", Editions = Fixtures.Published(id, null, false, files).Editions, Curation = new Curation(by, null, null) };
        var entry = Fixtures.Entry(
            Fixtures.Municipality(),
            Record("A06", DiscoveryApplier.MachineCurator, ("2024", File, "PDF"), ("2023", Paper, "PDF")),
            Record("A10", DiscoveryApplier.MachineCurator, ("2024", Paper, "PDF")),
            Record("A11", "@someone", ("2024", Paper, "PDF")));

        var left = PersonalPapers.RemoveFrom(entry);

        Assert.Equal(["A06", "A11"], left.Datasets.Keys.Order());
        Assert.Equal(File, Assert.Single(Assert.Single(left.Datasets["A06"].Editions).Distributions).Url);
        Assert.Same(left, PersonalPapers.RemoveFrom(left));
    }

    [Fact]
    public void A_file_is_known_by_its_address_too()
    {
        var item = new DiscoveredItem { Title = "Piano di recupero 2024", Documents = [new("https://e.org/f/RSSMRA80A01H501U-01022024.pdf", "Tavola 1", "PDF"), new("https://e.org/f/tavola-2.pdf", "Tavola 2", "PDF")] };
        var dataset = new DatasetDiscovery { Dataset = "A10", Outcome = "found", Editions = [new() { Period = "current", ItemCount = 1, Items = [item] }] };

        PersonalPapers.RemoveFrom(new MunicipalityDiscovery { IstatCode = "110099", Name = "Esempio", Platform = "x", Datasets = [dataset] });

        Assert.Equal("Tavola 2", Assert.Single(Assert.Single(Assert.Single(dataset.Editions).Items).Documents).Name);
    }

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
