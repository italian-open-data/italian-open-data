using System.Globalization;
using ItalianOpenData.Discovery;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Model;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

public class TitleParserTests
{
    [Theory]
    [InlineData("BILANCIO DI PREVISIONE 2025", "2025")]
    [InlineData("Bilancio di previsione 2025-2027", "2025")]
    [InlineData("conto_del_bilancio_uscite_tabellare_2025", "2025")]
    [InlineData("Delibera C.C. n. 12 del 30/04/2025 - Approvazione rendiconto 2024", "2024")]
    [InlineData("Ammontare complessivo dei debiti al 31.12.2025", "2025")]
    [InlineData("Stock_del_debito_al_31/12/2024", "2024")]
    [InlineData("Dotazione organica 2024 al 31.12.2025", "2024")]
    public void Reads_years(string title, string expected)
    {
        Assert.Equal(expected, TitleParser.Period(title, PeriodKind.Year)?.ToString());
    }

    [Theory]
    [InlineData("Indicatore di tempestivita' dei pagamenti - terzo trimestre 2026", "2026-Q3")]
    [InlineData("Indicatore - IV trimestre 2025", "2025-Q4")]
    [InlineData("pagamenti_quarto_trim_2025", "2025-Q4")]
    [InlineData("Elenco_pagamenti_primo_trimestre_2026", "2026-Q1")]
    [InlineData("Pagamenti 2° trimestre 2024", "2024-Q2")]
    [InlineData("ITP 2025 Q3", "2025-Q3")]
    [InlineData("Pagamenti trimestre 1 2023", "2023-Q1")]
    [InlineData("Dati pagamenti luglio-settembre 2025", "2025-Q3")]
    [InlineData("_indicatore_di_tempestività_dei_pagamenti_2025_3_t_37919504.pdf", "2025-Q3")]
    [InlineData("Ammontare dei debiti al 30/6/2026", "2026-Q2")]
    [InlineData("Debiti al 31.12.2025", "2025-Q4")]
    [InlineData("Debiti al 31-03-2026", "2026-Q1")]
    public void Reads_quarters(string title, string expected)
    {
        Assert.Equal(expected, TitleParser.Period(title, PeriodKind.Quarter)?.ToString());
    }

    [Theory]
    [InlineData("Riferimento normativo: Art. 16, c. 2, d.lgs. n. 33/2013")]
    [InlineData("Tassi Assenza art.16, comma 3 del D.Lgs. 33/2013")]
    [InlineData("Delibera C.C. n. 9/2022")]
    [InlineData("Obblighi ex l. 190/2012")]
    [InlineData("Misure ex art. 9 decreto legge 1° luglio 2009, n. 78, convertito dalla legge 3 agosto 2009, n. 102")]
    [InlineData("Certificazione ai sensi del DPCM 22 settembre 2014")]
    [InlineData("D.Lgs. 14 marzo 2013")]
    public void Law_and_act_numbers_are_not_periods(string title)
    {
        Assert.Null(TitleParser.Period(title, PeriodKind.Year));
    }

    [Fact]
    public void A_period_next_to_a_law_reference_is_still_read()
    {
        Assert.Equal("2026-Q1", TitleParser.Period("Tassi di assenza gennaio-marzo 2026 (art. 16 d.lgs. 33/2013)", PeriodKind.Quarter)?.ToString());
        Assert.Equal("2025", TitleParser.Period("Programma triennale 2025-2027 - delibera n. 12/2024", PeriodKind.Year)?.ToString());
        Assert.Equal("2026-Q3", TitleParser.Period("Tempestività dei pagamenti (D.L. 1° luglio 2009, n. 78) III° trimestre 2026", PeriodKind.Quarter)?.ToString());
        Assert.Equal("2025-Q2", TitleParser.Period("Delibera del 3 luglio 2025: dati di aprile-giugno 2025", PeriodKind.Quarter)?.ToString());
    }

    [Fact]
    public void Falls_back_to_the_whole_year_when_a_quarter_is_expected()
    {
        var period = TitleParser.Period("PAGAMENTI ANNO 2025", PeriodKind.Quarter, out var coarser);
        Assert.Equal("2025", period?.ToString());
        Assert.True(coarser);

        TitleParser.Period("pagamenti terzo trimestre 2025", PeriodKind.Quarter, out coarser);
        Assert.False(coarser);
    }

    [Theory]
    [InlineData("Inventario beni immobili")]
    [InlineData("Avviso pubblico")]
    public void No_year_no_period(string title)
    {
        Assert.Null(TitleParser.Period(title, PeriodKind.Year));
        Assert.Null(TitleParser.Period(title, PeriodKind.Quarter));
    }

    [Fact]
    public void Datasets_without_periods_are_current()
    {
        Assert.Equal("current", TitleParser.Period("Piano regolatore generale", PeriodKind.Current)?.ToString());
    }

    [Theory]
    [InlineData("https://x.it/repo/docs/A854/59/4094186_bilancio_2025.pdf", "PDF")]
    [InlineData("tabellare_2025.xlsx", "XLSX")]
    [InlineData("atto.pdf.p7m", "P7M")]
    [InlineData("https://x.it/download?id=3", null)]
    [InlineData("https://x.it/getfile.aspx?ref=12", null)]
    [InlineData("https://x.it/Media/Delibera-n.-141-del-10.03.2026", null)]
    [InlineData("https://x.it/Media/Scheda-norma-C.37", null)]
    public void Reads_formats(string name, string? expected)
    {
        Assert.Equal(expected, TitleParser.Format(name));
    }
}

public class SectionNamesTests
{
    [Theory]
    [InlineData("PAGAMENTI DELL'AMMINISTRAZIONE", "pagamenti dell amministrazione")]
    [InlineData("Pagamenti dell’amministrazione", "pagamenti dell amministrazione")]
    [InlineData("Indicatore di tempestività dei pagamenti", "indicatore di tempestivita dei pagamenti")]
    [InlineData("Dati sui pagamenti (Del. ANAC 495/2024)", "dati sui pagamenti")]
    [InlineData("ATTIVITA' E PROCEDIMENTI", "attivita e procedimenti")]
    [InlineData("Atti di concessione  (Apre il link in una nuova scheda)", "atti di concessione")]
    public void Normalizes_names(string text, string expected)
    {
        Assert.Equal(expected, SectionNames.Normalize(text));
    }

    [Theory]
    [InlineData("tassi di assenza", "tassi di assenza", true)]
    [InlineData("dati sui pagamenti del servizio sanitario nazionale", "dati sui pagamenti", false)]
    [InlineData("bilanci", "bilancio preventivo e consuntivo", false)]
    [InlineData("", "", false)]
    public void Matches_names(string link, string name, bool expected)
    {
        Assert.Equal(expected, SectionNames.Matches(link, name));
    }
}

public class TransparencySectionsTests
{
    private static Catalog Catalog() => Fixtures.Catalog();

    private static (TransparencySections? Map, Diagnostics Diagnostics) Parse(string yaml)
    {
        var diagnostics = new Diagnostics();
        var map = YamlMap.Parse(new StringReader(yaml), TransparencySections.FileName, diagnostics);
        return (map is null ? null : TransparencySections.Parse(map, Catalog()), diagnostics);
    }

    [Fact]
    public void Parses_targets_and_filters_with_underscores()
    {
        var known = Catalog().Datasets[0].Id;
        var (map, diagnostics) = Parse($"""
            version: "1"
            datasets:
              - dataset: {known}
                sections: ["Bilanci > Bilancio preventivo e consuntivo"]
                include: 'conto del bilancio'
                exclude: 'previsione'
                personal_data: true
            """);
        Assert.Empty(diagnostics.Items);
        var target = Assert.Single(map!.Targets);
        Assert.Equal(new SectionPath("bilanci", "bilancio preventivo e consuntivo"), target.Sections[0]);
        Assert.True(target.Accepts("conto_del_bilancio_uscite_2025"));
        Assert.False(target.Accepts("bilancio di previsione 2025"));
        Assert.True(target.PersonalData);
    }

    [Fact]
    public void Rejects_unknown_datasets_bad_regex_and_duplicates()
    {
        var known = Catalog().Datasets[0].Id;
        var (map, diagnostics) = Parse($$"""
            version: "1"
            datasets:
              - { dataset: Z99, sections: ["X"] }
              - { dataset: {{known}}, sections: ["X"], include: '(' }
              - { dataset: {{known}}, sections: ["X"] }
            """);
        Assert.Null(map);
        Assert.Contains(diagnostics.Items, d => d.Message.Contains("unknown dataset 'Z99'", StringComparison.Ordinal));
        Assert.Contains(diagnostics.Items, d => d.Message.Contains("invalid regular expression", StringComparison.Ordinal));
        Assert.Contains(diagnostics.Items, d => d.Message.Contains("listed twice", StringComparison.Ordinal));
    }
}

public class ParsecAdapterTests
{
    // Synthetic pages with the structure of the real ones (no real content).
    private const string WordPressSection = """
        <script>
        function visualizzaDocumenti(pubblicazioneId, sezioneId, operazione, urlCurriculum, urlDichiarazioneInsussistenzaConflittoInteressi) {
            if (operazione == 'apri') {
                jQuery.ajax({
                    url: '/wp-content/themes/design-comuni-wordpress-theme-main/ws-amministrazione-trasparente/ws-documenti-sep.php?pubblicazioneId='+pubblicazioneId+'&sezioneId='+sezioneId+'&url_dominio_parsec='+'https://trasparenza.parsec326.it'+'&urlCurriculum='+urlCurriculum,
                    success:function(response){ }
                });
            }
        }
        </script>
        <table id="atti" class="display"><tbody>
        <tr>
            <td style="display:none">2026-06-15T13:43:08.000Z</td>
            <td>
                <strong>Titolo:</strong> BILANCIO DI PREVISIONE 2025<br />
                <strong>Contenuto:</strong> BILANCIO DI PREVISIONE 2025<br />
                <strong>Data pubblicazione:</strong> 15/06/2026<br />
                <strong>Data ultima modifica:</strong> 16/06/2026<br />
                <div id="apri_130201"><a href="javascript:visualizzaDocumenti('130201', '59', 'apri')"><strong>Documenti allegati</strong></a></div>
            </td>
        </tr>
        <tr>
            <td style="display:none">2026-06-15T13:46:50.000Z</td>
            <td>
                <strong>Titolo:</strong> CONTO DEL BILANCIO 2025<br />
                <strong>Data pubblicazione:</strong> 15/06/2026<br />
            </td>
        </tr>
        </tbody></table>
        """;

    private const string LiferaySection = """
        <div class="ui-datatable" id="A1:form:elencoPubblicazioni"><table><tbody>
        <tr class=" ui-datatable-even tabella-even-row " id="r0"><td class="tabella-cell"></td><td class="tabella-cell" style="text-align:left;"><span id="a">conto_del_bilancio_uscite_tabellare_2025</span></td><td class="tabella-cell" style="text-align:left;"><span id="b">conto_del_bilancio_uscite_tabellare_2025</span></td><td class="tabella-cell"><span id="c">05/05/2026</span></td><td class="tabella-cell"><span id="d">06/05/2026</span></td><td class="tabella-cell"><a href="#" onclick="jsf.util.chain(this,event,'window.open(\'http://trasparenza.parsec326.it//repo/docs/D459/59/4037739_conto_uscite_2025.xlsx\',\'doc\',\'\');return false;')">x</a></td></tr>
        <tr class=" ui-datatable-odd tabella-odd-row " id="r1"><td class="tabella-cell"></td><td class="tabella-cell"><span>Bilancio di previsione 2026</span></td><td class="tabella-cell"><span></span></td><td class="tabella-cell"><span>30/03/2026</span></td><td class="tabella-cell"><span>30/03/2026</span></td><td class="tabella-cell"></td></tr>
        </tbody></table></div>
        """;

    [Fact]
    public void Reads_the_wordpress_listing()
    {
        var listing = ParsecAdapter.Read(new Uri("https://www.comune.x.fg.it/amministrazione-trasparente/bilanci/bilancio-preventivo-e-consuntivo/"), WordPressSection);
        Assert.True(listing.Recognised);
        Assert.Equal(2, listing.Items.Count);
        var first = listing.Items[0];
        Assert.Equal("BILANCIO DI PREVISIONE 2025", first.Title);
        Assert.Equal(new DateOnly(2026, 6, 15), first.PublishedOn);
        Assert.Equal(new DateOnly(2026, 6, 16), first.ModifiedOn);
        Assert.Equal("130201,59", first.DocumentsKey);
        Assert.Null(listing.Items[1].DocumentsKey);
        Assert.NotNull(listing.State);
    }

    [Fact]
    public void Builds_the_documents_address_as_the_page_script_does()
    {
        var listing = ParsecAdapter.Read(new Uri("https://www.comune.x.fg.it/at/"), WordPressSection);
        var url = ParsecAdapter.Evaluate(listing.State!, new Dictionary<string, string>
        {
            ["pubblicazioneId"] = "130201",
            ["sezioneId"] = "59",
            ["urlCurriculum"] = "",
        });
        Assert.Equal(
            "/wp-content/themes/design-comuni-wordpress-theme-main/ws-amministrazione-trasparente/ws-documenti-sep.php?pubblicazioneId=130201&sezioneId=59&url_dominio_parsec=https://trasparenza.parsec326.it&urlCurriculum=",
            url);
    }

    [Fact]
    public void Refuses_expressions_with_unknown_variables()
    {
        Assert.Null(ParsecAdapter.Evaluate("'/x.php?a='+document", new Dictionary<string, string>()));
    }

    [Fact]
    public void Reads_the_liferay_listing_with_its_files()
    {
        var listing = ParsecAdapter.Read(new Uri("https://trasparenza.parsec326.it/it/web/faeto/bilancio-preventivo-e-consuntivo"), LiferaySection);
        Assert.True(listing.Recognised);
        Assert.Equal(2, listing.Items.Count);
        var first = listing.Items[0];
        Assert.Equal("conto_del_bilancio_uscite_tabellare_2025", first.Title);
        Assert.Equal(new DateOnly(2026, 5, 5), first.PublishedOn);
        var document = Assert.Single(first.Documents);
        Assert.Equal("https://trasparenza.parsec326.it/repo/docs/D459/59/4037739_conto_uscite_2025.xlsx", document.Url);
        Assert.Equal("XLSX", document.Format);
        Assert.Null(listing.Items[1].Content);
        Assert.Null(listing.Note); // fewer than 25 rows: not paged
    }

    [Fact]
    public void Pages_of_another_kind_are_not_recognised()
    {
        Assert.False(ParsecAdapter.Read(new Uri("https://x.it/"), "<p>Testo libero</p>").Recognised);
        var empty = ParsecAdapter.Read(new Uri("https://x.it/"), "<table id=\"atti\"><tbody></tbody></table>");
        Assert.True(empty.Recognised);
        Assert.Empty(empty.Items);
    }

    [Theory]
    [InlineData("https://trasparenza.parsec326.it/en/web/celenza-valfortore/atti-generali", "https://trasparenza.parsec326.it/it/web/celenza-valfortore/amministrazione-trasparente")]
    [InlineData("https://www.comune.biccari.fg.it/amministrazione-trasparente/", "https://www.comune.biccari.fg.it/amministrazione-trasparente/")]
    public void Starts_from_the_transparency_root(string surveyed, string expected)
    {
        Assert.Equal(expected, new ParsecAdapter().Root(new Uri(surveyed)).AbsoluteUri);
    }
}

public class DiscoveryApplierTests
{
    private static DiscoveredDocument Doc(string name) => new($"https://example.org/repo/{name}", name, "PDF");

    private static DiscoveredEdition Edition(string period, bool wholeYear, DateOnly? published, params string[] files) => new()
    {
        Period = period,
        WholeYear = wholeYear,
        ItemCount = 1,
        Items = [new DiscoveredItem { Title = "t", PublishedOn = published, Documents = files.Select(Doc).ToList() }],
    };

    private static List<(string Period, List<string> Files)> Editions(PeriodKind kind, params DiscoveredEdition[] editions)
    {
        var found = new DatasetDiscovery { Dataset = "A04", Outcome = "found", Editions = editions.ToList() };
        return DiscoveryApplier.Editions(found, kind, personalData: false)
            .Select(e => (e.Period, e.Files.Select(f => f.Url[(f.Url.LastIndexOf('/') + 1)..]).ToList()))
            .ToList();
    }

    [Fact]
    public void Splits_a_whole_year_publication_by_the_quarters_its_files_name()
    {
        var result = Editions(PeriodKind.Quarter,
            Edition("2025", true, new DateOnly(2025, 10, 20), "itp_2025_1_t.pdf", "itp_2025_2_t.pdf", "itp_2025_3_t.pdf"));
        Assert.Equal(["2025-Q3", "2025-Q2", "2025-Q1"], result.Select(r => r.Period));
        Assert.Equal(["itp_2025_3_t.pdf"], result[0].Files);
    }

    [Fact]
    public void Monthly_files_go_to_their_quarter()
    {
        var result = Editions(PeriodKind.Quarter,
            Edition("2023-Q1", false, null, "ASSENZE_GENNAIO_2023.pdf", "ASSENZE_GIUGNO_2023.pdf"));
        Assert.Equal(["2023-Q2", "2023-Q1"], result.Select(r => r.Period));
    }

    [Fact]
    public void A_whole_year_without_quarters_becomes_the_last_quarter_it_can_cover()
    {
        Assert.Equal("2024-Q4", Editions(PeriodKind.Quarter, Edition("2024", true, new DateOnly(2025, 1, 30), "pagamenti.pdf"))[0].Period);
        Assert.Equal("2025-Q2", Editions(PeriodKind.Quarter, Edition("2025", true, new DateOnly(2025, 8, 1), "pagamenti.pdf"))[0].Period);
    }

    [Fact]
    public void A_whole_year_is_dropped_where_months_are_expected_and_files_of_another_year_stay_put()
    {
        Assert.Empty(Editions(PeriodKind.Month, Edition("2025", true, null, "x.pdf")));
        var result = Editions(PeriodKind.Quarter, Edition("2025-Q1", false, null, "allegato_I_trim_2024.pdf"));
        Assert.Equal("2025-Q1", Assert.Single(result).Period);
    }

    [Fact]
    public void Keeps_the_three_latest_periods_and_three_files_each()
    {
        var result = Editions(PeriodKind.Year,
            Edition("2022", false, null, "a.pdf"),
            Edition("2025", false, null, "a.pdf", "b.pdf", "c.pdf", "d.pdf"),
            Edition("2024", false, null, "a.pdf"),
            Edition("2023", false, null, "a.pdf"));
        Assert.Equal(["2025", "2024", "2023"], result.Select(r => r.Period));
        Assert.Equal(3, result[0].Files.Count);
    }

    [Fact]
    public void Reads_the_population_from_cruscotto_italia()
    {
        using var json = System.Text.Json.JsonDocument.Parse("""{"popolazione_totale": 1234, "_anno_riferimento": 2025, "_stima": true}""");
        var figure = DiscoveryApplier.ParsePopulation(json);
        Assert.Equal(1234, figure?.Value);
        Assert.Equal(2025, figure?.Year);
        Assert.Contains("estimate", figure?.Source, StringComparison.Ordinal);

        using var empty = System.Text.Json.JsonDocument.Parse("""{"errore": "non trovato"}""");
        Assert.Null(DiscoveryApplier.ParsePopulation(empty));
    }

    [Fact]
    public void A_quarter_that_has_not_ended_is_never_proposed()
    {
        var edition = Edition("2026", true, null, "indicatore III trimestre 2026.pdf", "delibera n. 235 risultati indici al 30.06.2026.pdf", "relazione.pdf");
        var found = new DatasetDiscovery { Dataset = "A04", Outcome = "found", Editions = [edition] };
        var result = DiscoveryApplier.Editions(found, PeriodKind.Quarter, personalData: false, new DateOnly(2026, 12, 17)).ToList();
        Assert.Equal(["2026-Q3", "2026-Q2"], result.Select(r => r.Period)); // relazione.pdf: Q4 has not ended, so Q3
        // In February 2026 no quarter of 2026 has ended: the file that names none is left out, those that name one stay.
        Assert.Equal(["2026-Q3", "2026-Q2"], DiscoveryApplier.Editions(found, PeriodKind.Quarter, personalData: false, new DateOnly(2026, 2, 10)).Select(r => r.Period));
        var monthly = Edition("2026", true, null, "Tassi Assenze Novembre 2026.pdf", "Tassi Assenze Settembre 2026.pdf");
        var absences = new DatasetDiscovery { Dataset = "A07", Outcome = "found", Editions = [monthly] };
        Assert.Equal(["2026-Q4", "2026-Q3"], DiscoveryApplier.Editions(absences, PeriodKind.Quarter, personalData: false, new DateOnly(2026, 12, 17)).Select(r => r.Period));
        Assert.Equal("2026-Q2", DiscoveryApplier.OwnQuarter("risultati al 30.06.2026")?.ToString());
        Assert.Null(DiscoveryApplier.OwnQuarter("delibera del 29.09.2026"));
    }
}

public class ParsecFileUrlTests
{
    [Theory]
    [InlineData("http://trasparenza.parsec326.it//repo/docs/G604/67/1_tempestività_2025.pdf", "https://trasparenza.parsec326.it/repo/docs/G604/67/1_tempestivit%E0_2025.pdf")]
    [InlineData("https://trasparenza.parsec326.it/repo/docs/G604/67/1_tempestivit%C3%A0_2025.pdf", "https://trasparenza.parsec326.it/repo/docs/G604/67/1_tempestivit%E0_2025.pdf")]
    [InlineData("https://trasparenza.parsec326.it/repo/docs/G125/37/1_2%C2%B0_TRIMESTRE_2025.pdf", "https://trasparenza.parsec326.it/repo/docs/G125/37/1_2%B0_TRIMESTRE_2025.pdf")]
    [InlineData("https://trasparenza.parsec326.it/repo/docs/C429/84/1_OO._PP._e_B&amp;S_2025.pdf", "https://trasparenza.parsec326.it/repo/docs/C429/84/1_OO._PP._e_B&S_2025.pdf")]
    [InlineData("https://trasparenza.parsec326.it/repo/docs/C222/84/1_Archivio_23%2F05%2F2024_13%3A20.zip", "https://trasparenza.parsec326.it/repo/docs/C222/84/1_Archivio_23%2F05%2F2024_13%3A20.zip")]
    [InlineData("https://trasparenza.parsec326.it/repo/docs/F777/84/1_AVVISO DI ADOZIONE.pdf", "https://trasparenza.parsec326.it/repo/docs/F777/84/1_AVVISO%20DI%20ADOZIONE.pdf")]
    public void Writes_file_names_as_the_repository_expects(string raw, string expected)
    {
        Assert.Equal(expected, ParsecAdapter.FileUrl(raw));
    }

    [Fact]
    public void Finding_the_same_thing_again_changes_no_record_but_a_new_file_does()
    {
        var before = Record("2026-12-16", "https://e.org/a.pdf");
        Assert.True(DiscoveryApplier.SameButForDates(before, Record("2026-12-17", "https://e.org/a.pdf")));
        Assert.False(DiscoveryApplier.SameButForDates(before, Record("2026-12-17", "https://e.org/b.pdf")));

        static DatasetRecord Record(string date, string url) => new()
        {
            Expected = "A01",
            Status = DatasetStatus.Published,
            File = "071020/A01",
            Editions = [new Edition { Period = new Period(PeriodKind.Year, 2026, 0), Distributions = [new Distribution(url, "PDF")] }],
            Curation = new Curation(DiscoveryApplier.MachineCurator, DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture), $"Found. Proposed by iod discover on {date}: not reviewed by a person yet."),
        };
    }

    [Theory]
    [InlineData("2027", null)] // a new edition: the record is rewritten
    [InlineData("2026", null)] // the same: rewritten (or left alone when only dates differ)
    [InlineData("2025", "goes up to 2025")] // less than before: a page that failed for a moment must not undo it
    [InlineData(null, "found no period")] // the section failed or moved
    public void An_unattended_reading_never_takes_away_what_an_earlier_one_found(string? found, string? held)
    {
        var record = new DatasetRecord
        {
            Expected = "A01",
            Status = DatasetStatus.Published,
            File = "a01.yaml",
            Editions = [new Edition { Period = new Period(PeriodKind.Year, int.Parse("2024", CultureInfo.InvariantCulture), 0) }, new Edition { Period = new Period(PeriodKind.Year, int.Parse("2026", CultureInfo.InvariantCulture), 0) }],
        };
        var why = DiscoveryApplier.Shrinks(record, found is null ? null : new Period(PeriodKind.Year, int.Parse(found, CultureInfo.InvariantCulture), 0));
        if (held is null)
        {
            Assert.Null(why);
        }
        else
        {
            Assert.Contains(held, why, StringComparison.Ordinal);
        }

        Assert.Null(DiscoveryApplier.Shrinks(new DatasetRecord { Expected = "A01", Status = DatasetStatus.ToVerify, File = "a01.yaml" }, null));
    }

}
