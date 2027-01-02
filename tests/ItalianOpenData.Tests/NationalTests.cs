using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ItalianOpenData.Checks;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.National;
using ItalianOpenData.Scoring;
using ItalianOpenData.Site;
using ItalianOpenData.Transit;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

public class NationalTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 24);

    /// <summary>001001 west of longitude 10.1 and 001002 east of it; 001003 is no longer a municipality.</summary>
    private const string Boundaries = """
        {"type":"FeatureCollection","features":[
          {"type":"Feature","properties":{"com_istat_code":"001001","com_catasto_code":"A001"},"geometry":{"type":"Polygon","coordinates":[[[10.0,45.0],[10.1,45.0],[10.1,45.1],[10.0,45.1],[10.0,45.0]]]}},
          {"type":"Feature","properties":{"com_istat_code":"001002","com_catasto_code":"A002"},"geometry":{"type":"Polygon","coordinates":[[[10.1,45.0],[10.2,45.0],[10.2,45.1],[10.1,45.1],[10.1,45.0]]]}},
          {"type":"Feature","properties":{"com_istat_code":"001003","com_catasto_code":"A003"},"geometry":{"type":"Polygon","coordinates":[[[11.0,45.0],[11.1,45.0],[11.1,45.1],[11.0,45.1],[11.0,45.0]]]}}
        ]}
        """;

    private static readonly NationalPlaces Places = new(
        [("001001", "Uno", "Piemonte"), ("001002", "Due", "Piemonte"), ("001004", "Uguale", "Piemonte"), ("017001", "Uguale", "Lombardia")],
        new FormerCodes { Codes = new Dictionary<string, string> { ["001003"] = "001002" }, Names = [("Tre", null, "001002"), ("Livo", "Lombardia", "017001"), ("Livo", "Piemonte", "001001")] },
        MunicipalityMap.Parse(Encoding.UTF8.GetBytes(Boundaries)),
        new Dictionary<string, string> { ["TO"] = "Piemonte", ["CO"] = "Lombardia" });

    private const string PharmacyHeader = "cod_farmacia;indirizzo;cod_comune;comune;data_inizio_validita;data_fine_validita;descrizione_tipologia;latitudine;longitudine";

    private static readonly string Pharmacies = string.Join('\n', PharmacyHeader,
        "1;\"VIA ROMA; 1\";001001;UNO;01/01/2010;-;Ordinaria;45,05;10,05",
        "2;VIA A;001001;UNO;01/01/2010;31/12/2020;Ordinaria;45,05;10,05", // closed
        "2;VIA B;001001;UNO;01/01/2021;-;Ordinaria;45,05;10,05",
        "3;VIA C;001001;UNO;01/01/2027;-;Ordinaria;45,05;10,05", // opens next year
        "4;VIA D;001001;UNO;01/01/2010;-;Dispensario stagionale;-;-",
        "5;VIA E;001003;TRE;01/01/2010;-;-;45,05;10,05", // merged into 001002, and with the position of 001001
        "6;VIA F;090001;DUE;01/01/2010;-;Ordinaria;45,05;10,05", // the code of an old province: its name says where
        "7;VIA G;090002;ALTROVE;01/01/2010;-;Ordinaria;45,05;10,05", // only the position does
        "8;VIA H;090003;ALTROVE;01/01/2010;-;Ordinaria;-;-");

    private const string SchoolHeader = "CODICESCUOLA,INDIRIZZOSCUOLA,CODICECOMUNESCUOLA,DESCRIZIONECOMUNE,DESCRIZIONECARATTERISTICASCUOLA,DESCRIZIONETIPOLOGIAGRADOISTRUZIONESCUOLA,SEDESCOLASTICA";

    private static readonly string Schools = string.Join("\r\n", SchoolHeader,
        "\"A\",\"VIA ROMA, 1\",\"A001\",\"UNO\",\"NORMALE\",\"SCUOLA PRIMARIA\",\"SI\"",
        "\"B\",\"Via Roma 1\",\"A001\",\"UNO\",\"NORMALE\",\"SCUOLA INFANZIA\",\"SI\"",
        "\"C\",\"VIA PO 2\",\"A001\",\"UNO\",\"NORMALE\",\"LICEO SCIENTIFICO\",\"SI\"",
        "\"D\",\"VIA PO, 2\",\"A001\",\"UNO\",\"PERCORSO II LIVELLO\",\"ISTITUTO TECNICO COMMERCIALE\",\"SI\"", // the same place
        "\"E\",\"VIA ROMA, 1\",\"A001\",\"UNO\",\"NORMALE\",\"ISTITUTO COMPRENSIVO\",\"NO\"", // an office
        "\"F\",\"VIA ADDA 3\",\"A001\",\"UNO\",\"NORMALE\",\"SCUOLA PRIMO GRADO\",\"NO\"", // no lessons there
        "\"G\",\"VIA ADDA 4\",\"A001\",\"UNO\",\"SPEC. PER CARCERARI\",\"SCUOLA PRIMARIA\",\"SI\"",
        "\"H\",\"Non Disponibile\",\"A003\",\"TRE\",\"NORMALE\",\"SCUOLA PRIMARIA\",\"SI\"",
        "\"I\",\"Non Disponibile\",\"A003\",\"TRE\",\"NORMALE\",\"SCUOLA PRIMARIA\",\"SI\"", // no address: not the same place
        "\"L\",\"VIA X\",\"Z999\",\"ALTROVE\",\"NORMALE\",\"SCUOLA PRIMARIA\",\"SI\"");

    private static (List<NationalCount> Counts, int Items, int Elsewhere) Count(NationalReader reader, string text) =>
        Count(reader, Encoding.UTF8.GetBytes(text));

    private static (List<NationalCount> Counts, int Items, int Elsewhere) Count(NationalReader reader, byte[] file) =>
        NationalIndexer.Count(NationalReaders.Read(reader, file, Today), Places);

    /// <summary>A ZIP file, as the Ministry of the Interior makes them: every table under its name.</summary>
    private static byte[] Zip(params (string Name, byte[] Content)[] files)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                using var entry = zip.CreateEntry(name).Open();
                entry.Write(content);
            }
        }

        return stream.ToArray();
    }

    [Fact]
    public void Counts_the_pharmacies_open_today_where_they_are()
    {
        var (counts, items, elsewhere) = Count(NationalReader.Pharmacies, Pharmacies);

        Assert.Equal([new("001001", "dispensary", 1), new("001001", "pharmacy", 3), new("001002", "pharmacy", 2)], counts);
        Assert.Equal((7, 1), (items, elsewhere));
    }

    [Fact]
    public void Counts_the_places_with_lessons_level_by_level()
    {
        var (counts, items, elsewhere) = Count(NationalReader.Schools, Schools);

        Assert.Equal([new("001001", "nursery", 1), new("001001", "primary", 1), new("001001", "upper_secondary", 1), new("001002", "primary", 2)], counts);
        Assert.Equal((6, 1), (items, elsewhere));
    }

    [Fact]
    public void The_private_schools_have_fewer_columns()
    {
        const string Text = "CODICESCUOLA,INDIRIZZOSCUOLA,CODICECOMUNESCUOLA,DESCRIZIONECOMUNE,DESCRIZIONETIPOLOGIAGRADOISTRUZIONESCUOLA\nA,VIA 1,A001,UNO,SCUOLA SEC. SECONDO GRADO NON STATALE\nB,VIA 1,A001,UNO,SCUOLA SEC. PRIMO GRADO NON STATALE";
        Assert.Equal([new("001001", "lower_secondary", 1), new("001001", "upper_secondary", 1)], Count(NationalReader.Schools, Text).Counts);
        Assert.Throws<InvalidDataException>(() => Count(NationalReader.Schools, "<html>Benvenuti</html>"));
    }

    [Fact]
    public void Waste_says_whose_the_figures_are_and_not_the_figures()
    {
        const string Text = "\t\tProduzione anno 2025 (ISPRA)\r\nIstatComune;Regione;Comune;Dato riferito a;Totale RU (t)\r\n\t\t01001001;Piemonte;UNO;Comune;  1.362,637\r\n\t\t01001002;Piemonte;DUE;Vedi aggregazione: UNIONE;-\r\n\t\t01001003;Piemonte;TRE;Comune;5\r\n\r\nNote: (1) incluso il compostaggio";

        var (counts, items, elsewhere) = Count(NationalReader.Waste, Text);

        Assert.Equal([new("001001", "own", 1), new("001002", "former", 1), new("001002", "group", 1)], counts); // 001003 merged into 001002
        Assert.Equal((3, 0), (items, elsewhere));
        Assert.Throws<InvalidDataException>(() => Count(NationalReader.Waste, "<html>Benvenuti</html>"));
    }

    [Fact]
    public void The_residents_are_the_total_of_all_ages()
    {
        const string Table = "\uFEFFPopolazione residente al 1° gennaio 2026\r\nCodice comune;Comune;Età;Totale maschi;Totale\r\n001001;Uno;0;3;5\r\n001001;Uno;999;600;1200\r\n090002;Due;999;100;300\r\n001003;Tre;0;1;2\r\n001003;Tre;999;20;50\r\n090009;Altrove;999;1;2\r\n";
        var (counts, items, elsewhere) = Count(NationalReader.Residents, Zip(("POSAS.csv", Encoding.UTF8.GetBytes(Table))));
        Assert.Equal([new("001001", "residents", 1200), new("001002", "residents", 350)], counts); // with those of the municipality that merged into it
        Assert.Equal((4, 1), (items, elsewhere));

        Assert.Throws<InvalidDataException>(() => Count(NationalReader.Residents, Zip(("POSAS.csv", "Codice comune;Comune;Età;Totale\n001001;Uno;999;n.d."u8.ToArray()))));
        Assert.Throws<InvalidDataException>(() => Count(NationalReader.Residents, Zip(("POSAS.csv", "Codice comune;Comune\n001001;Uno"u8.ToArray()))));
        Assert.Throws<InvalidDataException>(() => Count(NationalReader.Residents, Zip(("readme.txt", "nothing"u8.ToArray()))));
    }

    [Fact]
    public void Births_deaths_and_moves_are_only_said_to_be_there()
    {
        var (counts, _, _) = Count(NationalReader.PopulationChanges, Zip(("P2.csv", "Bilancio demografico\nCodice comune;Comune;Nati vivi - Totale\n001001;Uno;7\n090002;Due;8\n001003;Tre;9"u8.ToArray())));
        Assert.Equal([new("001001", "own", 1), new("001002", "former", 1), new("001002", "own", 1)], counts); // the code of an old province is not another municipality
    }

    [Fact]
    public void The_official_residents_come_before_the_ones_of_the_index()
    {
        var input = Inputs("001001", List("population", "C10", read: true, new NationalCount("001001", "residents", 56711)) with { DataDate = new DateOnly(2026, 1, 1), Address = "https://ministry.example/POSAS_2026.zip" });
        var html = Page(input);
        Assert.Contains("56,711 residents (2026)</p>", html, StringComparison.Ordinal);
        Assert.Contains("<b>56,711</b> residents</p><p>Ministry, data of 2026-01-01 ·", html, StringComparison.Ordinal);
        Assert.Contains("The file for all of Italy (ZIP)", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_vote_says_which_municipalities_voted_and_nothing_else()
    {
        const string Table = "\uFEFFREFERENDUM;;\r\nDATAELEZIONE;REG;COM;COGNOME\r\n22/03/2026;PIEMONTE;UNO/EINS;ROSSI\r\n22/03/2026;PIEMONTE;TRE;ROSSI\r\n22/03/2026;LOMBARDIA 2;UGUALE;ROSSI\r\n22/03/2026;LOMBARDIA 2;LIVO;ROSSI\r\n22/03/2026;LAZIO;UNO;ROSSI\r\n;;;";
        var file = Zip(("a/Scrutini.csv", Encoding.UTF8.GetBytes(Table)), ("a/Preferenze_LivComune.csv", "not opened"u8.ToArray()), ("a/Estero.txt", "NAZIONE;VOTI\nFRANCIA;2"u8.ToArray()));

        Assert.All(NationalReaders.Read(NationalReader.Votes, file, Today), i => Assert.DoesNotContain("ROSSI", i.ToString(), StringComparison.Ordinal));
        var (counts, items, elsewhere) = Count(NationalReader.Votes, file);
        Assert.Equal(["001001", "001002", "017001"], counts.Select(c => c.IstatCode).Distinct());
        Assert.Equal((5, 1), (items, elsewhere)); // "Uno" is not in Lazio

        Assert.Throws<InvalidDataException>(() => Count(NationalReader.Votes, Zip(("a.csv", "NAZIONE;VOTI\nFRANCIA;2"u8.ToArray()))));
        Assert.Throws<InvalidDataException>(() => Count(NationalReader.Votes, "<html>Benvenuti</html>"));
    }

    [Fact]
    public void A_vote_can_be_in_an_Excel_file()
    {
        const string Main = "xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"";
        var excel = Zip(
            ("xl/sharedStrings.xml", Encoding.UTF8.GetBytes($"<sst {Main}><si><t>REGIONE</t></si><si><t>COMUNE</t></si><si><r><t>U</t></r><r><t>NO</t></r></si></sst>")),
            ("xl/worksheets/sheet1.xml", Encoding.UTF8.GetBytes($"<worksheet {Main}><sheetData><row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"C1\" t=\"s\"><v>1</v></c></row><row r=\"2\"><c r=\"A2\" t=\"inlineStr\"><is><t>PIEMONTE</t></is></c><c r=\"B2\"><v>7</v></c><c r=\"C2\" t=\"s\"><v>2</v></c></row><row r=\"3\"><c r=\"A3\" t=\"s\"><v>0</v></c></row></sheetData></worksheet>")),
            ("xl/worksheets/sheet2.xml", Encoding.UTF8.GetBytes($"<worksheet {Main}><sheetData><row/><row><c t=\"str\"><v>COMUNE</v></c></row><row><c t=\"str\"><v>DUE</v></c></row></sheetData></worksheet>")));

        Assert.Equal([new("001001", "vote", 1), new("001002", "vote", 1)], Count(NationalReader.Votes, Zip(("Scrutini.xlsx", excel))).Counts);
        Assert.Throws<InvalidDataException>(() => Count(NationalReader.Votes, Zip(("Scrutini.xlsx", Zip(("xl/worksheets/sheet1.xml", "<worksheet><row>"u8.ToArray()))))));
    }

    [Fact]
    public async Task Each_municipality_keeps_its_last_vote()
    {
        static byte[] Vote(params string[] names) => Zip(("Scrutini.csv", Encoding.UTF8.GetBytes("REGIONE;COMUNE\n" + string.Join('\n', names.Select(n => "PIEMONTE;" + n)))));
        var source = Source with { Id = "votes", Reader = NationalReader.Votes, Address = "https://health.example/{version}.zip", VersionPattern = new("(v-\\d{8})\\.zip"), Since = new DateOnly(2021, 1, 1) };
        var site = new Web(new() { ["/list"] = "/v-20260524.zip /v-20200101.zip /v-20210601.zip /v-20260607.zip" }) { Files = { ["/v-20210601.zip"] = Vote("UNO", "DUE"), ["/v-20260524.zip"] = Vote("DUE") } };

        var stopped = await ReadAsync(site, null, source); // the last one is not there
        Assert.Equal(("not_found", 1, new DateOnly(2026, 5, 24)), (stopped.Reason, stopped.Failures, stopped.DataDate));
        Assert.Equal([new("001001", "vote", 1, new DateOnly(2021, 6, 1)), new("001002", "vote", 1, new DateOnly(2026, 5, 24))], stopped.Municipalities);
        Assert.Equal("https://health.example/v-20210601.zip", stopped.AddressOf(new DateOnly(2021, 6, 1)));

        site.Files["/v-20260607.zip"] = Vote("UNO");
        var whole = await ReadAsync(site, stopped, source);
        Assert.Equal((null, 0, "https://health.example/v-20260607.zip", 2), (whole.Problem, whole.Failures, whole.Address, whole.ItemCount));
        Assert.Equal([new DateOnly(2026, 6, 7), new DateOnly(2026, 5, 24)], whole.Municipalities.Select(m => m.Edition!.Value));

        Assert.Equal(whole.ReadAt, (await ReadAsync(site, whole, source)).ReadAt);
        Assert.Equal(["/v-20210601.zip", "/v-20260524.zip", "/v-20260607.zip", "/v-20260607.zip"], site.Requested.Where(p => p.EndsWith(".zip", StringComparison.Ordinal))); // never twice, and never the one of 2020
    }

    [Fact]
    public async Task An_edition_can_be_a_year()
    {
        var source = Source with { Id = "waste", Reader = NationalReader.Waste, Address = "https://health.example/get.php?&aa={version}&p=1", VersionPattern = new("aa=(\\d{4})\\b") };
        var site = new Web(new() { ["/list"] = "<a href='get.php?&aa=2024'></a><a href='get.php?&aa=2025'></a>", ["/get.php?&aa=2025&p=1"] = "IstatComune;Dato riferito a\n01001001;Comune" });

        var state = await ReadAsync(site, null, source);

        Assert.Equal((null, "https://health.example/get.php?&aa=2025&p=1", new DateOnly(2025, 12, 31), 1), (state.Problem, state.Address, state.DataDate, state.ItemCount));
        Assert.Equal(new DateOnly(2025, 1, 1), (await ReadAsync(site, null, source with { YearDay = "0101" })).DataDate);
    }

    private const string ProjectHeader = "ente,comune,cod_comune,regione,avviso,codice_cup,stato_candidatura,data_stato_candidatura\n";

    [Fact]
    public async Task A_file_renewed_at_the_same_address_is_opened_each_time_and_has_its_day_inside()
    {
        var source = Source with { Id = "projects", Reader = NationalReader.Projects, Address = "https://health.example/projects.csv", VersionPage = null, VersionPattern = null };
        const string First = ProjectHeader
            + "Comune di Uno,Uno,001001,Piemonte,Cloud,C1,E,2026-12-22\nComune di Uno,Uno,001001,Piemonte,\"App, IO\",C2,A,2024-01-01\nComune di Uno,Uno,001001,Piemonte,Site,C3,R,2027-01-01\n" // given up
            + "Comune di Livo,Livo,N/D,Lombardia,Cloud,C4,E,2024-01-01\nComune di Uno,Uno,001001,Piemonte,Cloud,C5,E,2024-01-01\nComune di Due,Uno,001001,Piemonte,Cloud,C6,E,2024-01-01\n"; // Due with the code of Uno, as Caines with the one of Rifiano
        var site = new Web(new() { ["/projects.csv"] = First });

        var state = (await ReadAsync(site, null, source));
        Assert.Equal((null, "https://health.example/projects.csv", new DateOnly(2026, 12, 22), 5, 0), (state.Problem, state.Address, state.DataDate, state.ItemCount, state.ItemsElsewhere));
        Assert.Equal([new("001001", "project_paid", 2), new("001001", "project_running", 1), new("001002", "project_paid", 1), new("017001", "project_paid", 1)], state.Municipalities);

        var catalog = new NationalCatalog { Sources = [source] };
        Assert.Empty(NationalIndexer.Due(catalog, new NationalFile { Sources = [state] }, TimeSpan.FromDays(7), Now.AddDays(1)));
        Assert.Single(NationalIndexer.Due(catalog, new NationalFile { Sources = [state] }, TimeSpan.FromDays(7), Now.AddDays(9)));
        await ReadAsync(site, state, source);
        Assert.Equal(2, site.Requested.Count(p => p == "/projects.csv"));

        var changed = await ReadAsync(new Web(new() { ["/projects.csv"] = First.Replace(",E,", ",X,", StringComparison.Ordinal) }), state, source); // a state we do not know: better the old figures
        Assert.Equal(("unreadable", 5), (changed.Reason, changed.ItemCount));
    }

    [Fact]
    public async Task The_fuel_stations_are_found_by_name_and_by_position()
    {
        var source = Source with { Id = "fuel", Reader = NationalReader.FuelStations, Address = "https://health.example/fuel.csv", VersionPage = null, VersionPattern = null };
        const string Header = "idImpianto|Gestore|Bandiera|Tipo Impianto|Nome Impianto|Indirizzo|Comune|Provincia|Latitudine|Longitudine\n";
        const string Rows = "1|X|Y|Stradale|N|\"VIA PO\"|UNO|TO|45.05|10.05\r\n2|X|Y|Autostradale|N | S|A1|UNO|TO|45.05|10.05\n" // a bar in the name
            + "3|X|Y|Stradale|N|V|UGUALE|TO|45.05|10.15\n4|X|Y|Stradale|N|V|ALTROVE|TO|0|0\n5|X|Y|Stradale|N|V|DUE|TO||\n";

        var state = await ReadAsync(new Web(new() { ["/fuel.csv"] = "Estrazione del 2026-12-23\n" + Header + Rows }), null, source);

        Assert.Equal((null, new DateOnly(2026, 12, 23), 5, 1), (state.Problem, state.DataDate, state.ItemCount, state.ItemsElsewhere));
        Assert.Equal([new("001001", "fuel_station", 1), new("001001", "motorway_fuel_station", 1), new("001002", "fuel_station", 2)], state.Municipalities); // two are called Uguale: the position says it is in Due

        Assert.Equal("the file does not begin with its day", (await ReadAsync(new Web(new() { ["/fuel.csv"] = Header + Rows }), null, source)).Problem);
        Assert.Equal("a row of the file is shorter than its header", (await ReadAsync(new Web(new() { ["/fuel.csv"] = "Estrazione del 2026-12-23\n" + Header + Rows + "6|X" }), null, source)).Problem);
        Assert.Contains("<b>1</b> fuel station · <b>1</b> on the motorway", Page(Inputs("001001", state with { Dataset = "C10" })), StringComparison.Ordinal);
    }

    /// <summary>A PDF file with a page of two fonts, whose letters have numbers of their own; the objects that say so are in a packed stream.</summary>
    private static byte[] Pdf(string content, string map)
    {
        var file = new MemoryStream();
        Write("%PDF-1.7\n1 0 obj\n<</Type/Page/Parent 9 0 R/Resources<</ProcSet[/PDF /Text]/Font 3 0 R>>/Contents 2 0 R>>\nendobj\n");
        Stream(2, "", content);
        const string Fonts = "<</F1 4 0 R/F2 5 0 R>>\n";
        const string First = "<</Type/Font/ToUnicode 6 0 R>>\n";
        var index = $"3 0 4 {Fonts.Length} 5 {Fonts.Length + First.Length} ";
        Stream(8, $"/Type/ObjStm/N 3/First {index.Length}", index + Fonts + First + "<</Type/Font>>");
        Stream(6, "", map);
        Write("9 0 obj\n<</Type/Pages/Kids[1 0 R]/Count 1>>\nendobj\n");
        return file.ToArray();

        void Write(string text) => file.Write(Encoding.Latin1.GetBytes(text));

        void Stream(int id, string head, string text)
        {
            Write($"{id} 0 obj\n<<{head}/Filter/FlateDecode/Length 1>>\nstream\r\n");
            using (var zip = new ZLibStream(file, CompressionLevel.Optimal, leaveOpen: true))
            {
                zip.Write(Encoding.Latin1.GetBytes(text));
            }

            Write("\nendstream\nendobj\n");
        }
    }

    // 1 is U, 2 is N, 3 is O, 4 a space, 5 "(", 6 T, 13 ")": as \r, that one.
    private const string Letters = "2 beginbfchar\n<01><0055>\n<04> <0020>\nendbfchar\n3 beginbfrange\n<02><03><004E>\n<05><05><0028>\n<06><06><0054>\nendbfrange\n1 beginbfrange\n<0d><0d><0029>\nendbfrange";

    private const string Zones = "BT /F2 9 Tf 1 0 0 1 50 700 Tm (Elenco \\(aggiornato\\)) Tj /F1 9 Tf 1 0 0 1 50 680 Tm (\\001\\002)Tj <0304>Tj [(\\005\\006) -20 (\\003\\r)] TJ 12 TL "
        + "/F2 9 Tf (TRE \\(CO\\))' 0 -12 Td (UGUALE \\(CO\\))Tj T* (COMUNE DI DUE \\(TO\\))Tj T* (ALTROVE \\(TO\\))Tj ET";

    [Fact]
    public async Task The_traffic_zones_are_the_lines_of_a_PDF_file()
    {
        Assert.Equal(["Elenco (aggiornato)", "UNO (TO)", "TRE (CO)", "UGUALE (CO)", "COMUNE DI DUE (TO)", "ALTROVE (TO)"], PdfText.Lines(Pdf(Zones, Letters)));

        var source = Source with { Id = "zones", Dataset = "B05", Reader = NationalReader.TrafficZones, Address = "https://health.example/{version}.pdf", VersionPattern = new("/(\\d{4}-\\d{2}/zones_\\d{2}_\\d{2}_\\d{4})\\.pdf") };
        var site = new Web(new() { ["/list"] = "<a href='/2026-01/zones_27_01_2026.pdf'></a><a href='/2025-02/zones_28_02_2025.pdf'></a>" }) { Files = new() { ["/2026-01/zones_27_01_2026.pdf"] = Pdf(Zones, Letters) } };
        var state = await ReadAsync(site, null, source);

        Assert.Equal((null, "https://health.example/2026-01/zones_27_01_2026.pdf", new DateOnly(2026, 1, 27), 5, 1), (state.Problem, state.Address, state.DataDate, state.ItemCount, state.ItemsElsewhere));
        Assert.Equal([new("001001", "traffic_cameras", 1), new("001002", "traffic_cameras", 1), new("017001", "traffic_cameras", 1)], state.Municipalities); // Tre is now in Due, and in another province than the list says; of the two called Uguale, the one in the province of Como

        await ReadAsync(site, state, source);
        Assert.Single(site.Requested, p => p.EndsWith("2026.pdf", StringComparison.Ordinal));

        var letter = new Web(new() { ["/list"] = "/2027-01/zones_27_01_2027.pdf" }) { Files = new() { ["/2027-01/zones_27_01_2027.pdf"] = Pdf("BT /F2 9 Tf (Dear) Tj T* (mayors) Tj ET", Letters) } };
        Assert.Contains("it is not the list we know", (await ReadAsync(letter, state, source)).Problem, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => PdfText.Lines("<html>"u8.ToArray()));
        Assert.Empty(PdfText.Lines("%PDF-1.4 1 0 obj <</Type/Page/Contents 2 0 R>> endobj 2 0 obj <<>> stream"u8.ToArray()));
    }

    [Fact]
    public void Not_being_among_the_traffic_zones_is_not_an_answer()
    {
        var list = List("zones", "C10", read: true, new NationalCount("001001", "traffic_cameras", 1)) with { Address = "https://ministry.example/zones.pdf" };
        static string OfTraffic(string html) => html[html.IndexOf("id=\"national\"", StringComparison.Ordinal)..];

        var html = OfTraffic(Page(Inputs("001001", list)));
        Assert.Contains("<b>List &lt;zones&gt;</b></p>", html, StringComparison.Ordinal);
        Assert.Contains("The file for all of Italy (PDF)", html, StringComparison.Ordinal);

        Assert.False(new NationalLists.Answers(new NationalFile { Sources = [list with { Dataset = "B05" }] }).SaysNone("001002", "B05"));
        Assert.True(new NationalLists.Answers(new NationalFile { Sources = [list] }).SaysNone("001002", "C10"));
    }

    [Fact]
    public async Task The_markets_of_a_region_say_nothing_of_the_others()
    {
        var source = Source with { Id = "markets", Reader = NationalReader.Markets, Address = "https://health.example/markets.csv?$limit=9", VersionPage = null, VersionPattern = null, Region = "Piemonte", MunicipalityPage = "https://health.example/markets.csv?istat={istat_number}" };
        const string Markets = "\"codice_id\",\"istat\",\"descom\",\"giorno\"\n\"1\",\"1001\",\"UNO\",\"LUNEDÌ\"\n\"1\",\"1001\",\"UNO\",\"SABATO\"\n\"2\",\"1001\",\"UNO\",\"SABATO\"\n\"3\",\"1001\",\"UNO\",\n\"4\",\"1002\",\"DUE\",\"DOMENICA\"\n";
        var site = new Web(new() { ["/markets.csv?$limit=9"] = Markets }) { LastModified = new(2026, 12, 22, 17, 0, 0, TimeSpan.Zero) };

        var state = await ReadAsync(site, null, source);
        Assert.Equal((null, new DateOnly(2026, 12, 22), 4, "Piemonte"), (state.Problem, state.DataDate, state.ItemCount, state.Region));
        Assert.Equal([new("001001", "market", 2), new("001001", "market_undated", 1), new("001002", "market", 1)], state.Municipalities);
        Assert.Contains("does not say of which day", (await ReadAsync(new Web(new() { ["/markets.csv?$limit=9"] = Markets }), null, source)).Problem, StringComparison.Ordinal);

        var html = Page(Inputs("001001", state));
        Assert.Contains("Pharmacies: <b>2</b> with day and hours · <b>1</b> with no day given · <a href=\"https://health.example/markets.csv?istat=1001\"", html, StringComparison.Ordinal);
        Assert.Contains("The file for all the region (CSV)", html, StringComparison.Ordinal);

        var absent = Inputs("001004", state);
        Assert.Equal('-', States(absent)[0]);
        Assert.Contains(absent.Scores.Municipalities[0].Region == "Piemonte" ? "The list of the region has none" : "We have no list for this area yet", Page(absent), StringComparison.Ordinal);
        Assert.Contains("We have no list for this area yet", Page(Inputs("001004", state with { Region = "Lombardia" })), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_hotspot_is_found_by_its_code_then_by_its_address_then_by_its_position()
    {
        var source = Source with { Id = "wifi", Dataset = "B08", Reader = NationalReader.WifiHotspots, Address = "https://health.example/wifi.csv", VersionPage = null, VersionPattern = null, Region = "Friuli-Venezia Giulia" };
        var places = new NationalPlaces([("001001", "Uno", "Friuli-Venezia Giulia"), ("001002", "Due", "Friuli-Venezia Giulia"), ("001003", "Tre", "Piemonte")], new FormerCodes(), MunicipalityMap.Parse(Encoding.UTF8.GetBytes(Boundaries)));
        const string Header = "\"name\",\"address\",\"device_count\",\"ok_count\",\"problem_count\",\"critical_count\",\"unknown_count\",\"point\"\n";
        const string Hotspots = "\"ap_a001_comu_01\",\"Via Po, 2, 33020, Uno\",\"1\",\"1\",\"0\",\"0\",\"0\",\"POINT (10.15 45.05)\"\n" // the code comes before the position, which is in Due
            + "\"gw-a003-comu-01\",\"Via Po, 2, 33020, Uno\",\"2\",\"1\",\"0\",\"1\",\"0\",\"POINT (10.05 45.05)\"\n" // the code of another region: the address says where
            + "\"Library\",\"Via Po, 2, 33020, Uno\",\"1\",\"0\",\"0\",\"1\",\"0\",\"POINT (10.15 45.05)\"\n"
            + "\"Library\",\"Via Po, 33020, Hamlet\",\"1\",\"0\",\"0\",\"0\",\"1\",\"POINT (10.15 45.05)\"\n\"Library\",\"Via Po, 33020, Hamlet\",\"1\",\"0\",\"1\",\"0\",\"0\",\"\"\n";

        var (counts, items, elsewhere) = NationalIndexer.Count(NationalReaders.Read(NationalReader.WifiHotspots, Encoding.UTF8.GetBytes(Header + Hotspots), Today), places);
        Assert.Equal([new("001001", "hotspot_faulty", 1), new("001001", "hotspot_working", 2), new("001002", "hotspot_unknown", 1)], counts);
        Assert.Equal((5, 1), (items, elsewhere));
        Assert.Throws<InvalidDataException>(() => NationalReaders.Read(NationalReader.WifiHotspots, Encoding.UTF8.GetBytes(Header + "\"a\",\"b\",\"1\",\"x\",\"0\",\"0\",\"0\",\"\"\n"), Today).ToList());

        var state = await ReadAsync(new Web(new() { ["/wifi.csv"] = Header + Hotspots }) { LastModified = new(2026, 12, 24, 7, 0, 0, TimeSpan.Zero) }, null, source);
        Assert.Equal((null, Today, "Friuli-Venezia Giulia"), (state.Problem, state.DataDate, state.Region));
        Assert.Contains("<b>2</b> working · <b>1</b> with problems</p>", Page(Inputs("001001", state with { Dataset = "C10", Municipalities = counts })), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Of_the_parking_areas_it_counts_the_ones_that_still_tell_their_free_places()
    {
        static string Area(string code, string name, string time, double east) =>
            $$"""{"tname":"free","mvalue":57,"mvalidtime":"{{time}} 08:50:00.000+0000","scode":"{{code}}","sname":"{{name}}","scoordinate":{"srid":4326,"x":{{east.ToString(System.Globalization.CultureInfo.InvariantCulture)}},"y":45.05} }""";
        var rows = string.Join(',',
            Area("1", "Piazza", "2026-12-24", 10.05), Area("1", "Piazza", "2026-12-24", 10.05), // free and occupied
            Area("2", "Stazione", "2026-12-18", 10.05), Area("3", "Stazione Privato", "2026-12-24", 10.05), Area("4", "Bagno Duomo", "2026-12-24", 10.05),
            Area("5", "Passo", "2026-12-02", 10.05), Area("6", "Direzionale", "2017-10-22", 10.05), Area("7", "Est", "2026-12-24", 10.15), Area("8", "Zurigo", "2026-12-24", 8.5));
        var source = Source with { Id = "parking", Reader = NationalReader.Parking, Address = "https://health.example/latest?limit=-1", VersionPage = null, VersionPattern = null, Region = "Bolzano" };

        var state = await ReadAsync(new Web(new() { ["/latest?limit=-1"] = $"{{\"offset\":0,\"data\":[{rows}]}}" }), null, source);
        Assert.Equal((null, Today, 4, 1), (state.Problem, state.DataDate, state.ItemCount, state.ItemsElsewhere));
        Assert.Equal([new("001001", "parking", 2), new("001002", "parking", 1)], state.Municipalities);

        var html = Page(Inputs("001001", state));
        Assert.Contains("<b>2</b> areas that tell their free places", html, StringComparison.Ordinal);
        Assert.Contains("The file for all the province (JSON)", html, StringComparison.Ordinal);

        foreach (var wrong in new[] { "{\"data\":[{\"scode\":", "{\"error\":\"no\"}", "[]", "{\"data\":[]}" })
        {
            Assert.Equal("unreadable", (await ReadAsync(new Web(new() { ["/latest?limit=-1"] = wrong }), null, source)).Reason);
        }
    }

    [Fact]
    public async Task Of_the_charging_stations_it_counts_the_places_and_not_being_there_is_no_answer()
    {
        static string Station(string code, string time, double east) =>
            $$"""{"mvalue":1,"mvalidtime":"{{time}} 08:50:00.000+0000","scode":"{{code}}","sname":"{{code}}","scoordinate":{"x":{{east.ToString(System.Globalization.CultureInfo.InvariantCulture)}},"y":45.05} }""";
        var rows = string.Join(',',
            Station("IT*220*1", "2026-12-24", 10.05), Station("IT*220*2", "2026-12-24", 10.05), Station("IT*220*3", "2026-12-24", 10.05001), // one socket each, in the same place
            Station("N:1", "2026-12-20", 10.06), Station("OLD", "2021-07-23", 10.07));
        var source = Source with { Id = "charging", Dataset = "C14", Reader = NationalReader.Charging, Address = "https://health.example/latest?limit=-1", VersionPage = null, VersionPattern = null };

        var state = await ReadAsync(new Web(new() { ["/latest?limit=-1"] = $"{{\"data\":[{rows}]}}" }), null, source);
        Assert.Equal((null, Today, 2), (state.Problem, state.DataDate, state.ItemCount));
        Assert.Equal([new("001001", "charging_station", 2)], state.Municipalities);

        var html = Page(Inputs("001001", state));
        Assert.Contains("<b>2</b> charging stations that tell their free sockets", html, StringComparison.Ordinal);
        Assert.Contains("The file of these networks (JSON)", html, StringComparison.Ordinal);

        var other = Inputs("001002", state);
        Assert.Contains("None of the networks we can read has one here.", Page(other), StringComparison.Ordinal);
        var answers = new NationalLists.Answers(new NationalFile { Sources = [state] });
        Assert.Equal((false, true, false), (answers.SaysNone("001002", "C14"), answers.LeavesOpen("C14"), answers.LeavesOpen("C13")));
    }

    [Fact]
    public async Task The_defibrillators_of_a_province_have_no_day_and_say_nothing_of_the_other_one()
    {
        var source = Source with { Id = "aed", Reader = NationalReader.Defibrillators, Address = "https://health.example/ows?f=csv", VersionPage = null, VersionPattern = null, Region = "Bolzano" };
        const string Rows = "FID,ID,MUNICIPALITY_IT,ACCESSIBILITY,LATITUDE,LONGITUDE\na.1,1,Unesco,IMMER,45.05,10.05\na.2,2,\"Uno \",IMMER,45.05,10.05\na.3,3,Zwei,,45.05,10.15\na.4,4,Zwei,,,\n";

        var state = await ReadAsync(new Web(new() { ["/ows?f=csv"] = Rows }), null, source);
        Assert.Equal((null, null, 4, 1), (state.Problem, state.DataDate, state.ItemCount, state.ItemsElsewhere));
        Assert.Equal([new("001001", "defibrillator_always", 2), new("001002", "defibrillator", 1)], state.Municipalities); // a name that is not ours: the position

        var html = Page(Inputs("001001", state));
        Assert.Contains("<b>2</b> within reach at any hour</p>", html, StringComparison.Ordinal);
        Assert.Contains("Ministry, read on 2026-12-24 ·", html, StringComparison.Ordinal);
        Assert.Contains("The file for all the province (CSV)", html, StringComparison.Ordinal);
        Assert.Contains("We have no list for this area yet", Page(Inputs("001004", state)), StringComparison.Ordinal);
    }

    /// <summary>A search that knows these notices, each with its buyers and what it is, and answers one page at a time.</summary>
    private sealed class Search(params (string[] Buyers, string Form)[] notices) : HttpMessageHandler
    {
        public List<string> Questions { get; } = [];

        public int Missing { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method != HttpMethod.Post)
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request }; // robots.txt
            }

            using var question = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            var query = question.RootElement.GetProperty("query").GetString()!;
            Questions.Add(query);
            var (page, limit) = (question.RootElement.GetProperty("page").GetInt32(), question.RootElement.GetProperty("limit").GetInt32());
            var found = notices.Where(n => n.Buyers.Any(b => query.Contains(b, StringComparison.Ordinal))).ToList();
            var rows = found.SkipLast(Missing).Skip((page - 1) * limit).Take(limit)
                .Select(n => $$"""{"form-type":"{{n.Form}}","links":{},"organisation-identifier-buyer":[{{string.Join(',', n.Buyers.Select(b => $"\"{b}\""))}}]}""");
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($$"""{"notices":[{{string.Join(',', rows)}}],"totalNoticeCount":{{found.Count}},"timedOut":false}""", Encoding.UTF8, "application/json"), RequestMessage = request,
            };
        }
    }

    private static readonly Dictionary<string, string> TaxCodes = new() { ["00000000001"] = "001001", ["00000000002"] = "001002", ["00000000004"] = "001004" };

    private static async Task<NationalSourceState?> SearchAsync(Search search, NationalSourceState? known, bool codes = true)
    {
        using var client = new HttpClient(search, disposeHandler: false);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var source = Source with { Id = "tenders", Reader = NationalReader.Tenders, Address = "https://journal.example/search", VersionPage = null, VersionPattern = null, MunicipalityPage = "https://journal.example/find?buyer={code}&all" };
        var indexer = new NationalIndexer(web, () => Task.FromResult<NationalPlaces?>(null), () => Now, TextWriter.Null, () => Task.FromResult<IReadOnlyDictionary<string, string>?>(codes ? TaxCodes : null));
        return (await indexer.RunAsync([source], new NationalFile { Sources = known is null ? [] : [known] }, () => false, CancellationToken.None)).SingleOrDefault();
    }

    [Fact]
    public async Task The_tenders_of_a_year_are_counted_by_the_tax_code_of_the_buyer()
    {
        (string[], string)[] many = [.. Enumerable.Repeat((new[] { "00000000001" }, "competition"), TenderNotices.PageSize)];
        (string[], string)[] others = [(["00000000001", "00000000002", "00000000002", "09999999999"], "result"), (["09999999999"], "result")]; // several buyers together, one twice
        var search = new Search([.. many, .. others]);

        var state = (await SearchAsync(search, null))!;

        Assert.Equal((null, "https://journal.example/search", Today, 252, 0), (state.Problem, state.Address, state.DataDate, state.ItemCount, state.ItemsElsewhere));
        Assert.Equal(
            [new("001001", "tender_award", 1, Code: "00000000001"), new("001001", "tender_call", 250, Code: "00000000001"), new NationalCount("001002", "tender_award", 1, Code: "00000000002")], state.Municipalities);
        Assert.Equal(2, search.Questions.Count); // two pages
        Assert.Contains("publication-date>=20251224", search.Questions[0], StringComparison.Ordinal);

        Assert.Null(await SearchAsync(new Search(), state, codes: false)); // without the codes it is not even a failure
        Assert.Equal(("unreadable", 252), ((await SearchAsync(new Search([.. many, .. others]) { Missing = 1 }, state)) is var cut ? (cut!.Reason, cut.ItemCount) : default));
        Assert.Equal(("unreadable", 252), ((await SearchAsync(new Search(others), state)) is var few ? (few!.Reason, few.ItemCount) : default));

        var there = Page(Inputs("001001", state with { Dataset = "C10" }));
        Assert.Contains("<b>250</b> calls for tenders · <b>1</b> result · <a href=\"https://journal.example/find?buyer=00000000001&amp;all\"", there, StringComparison.Ordinal);
        Assert.DoesNotContain("https://journal.example/search", there, StringComparison.Ordinal); // it is not a file
        var small = Inputs("001004", state with { Dataset = "C05" }); // it has contracts all the same, only smaller
        Assert.Contains("No notice above the European thresholds", Page(small), StringComparison.Ordinal);
        Assert.Contains("\"id\":\"C05\",\"status\":\"to_verify\"", Encoding.UTF8.GetString(MunicipalityDetail.Json(small, small.Scores.Municipalities[0])), StringComparison.Ordinal);
        Assert.StartsWith("0", States(Inputs("001004", state with { Dataset = "C10" })), StringComparison.Ordinal); // all were asked about: it has none
    }

    [Fact]
    public async Task Reads_the_latest_edition_once()
    {
        var site = new Web(new() { ["/list"] = "<a href='/f_20261223.csv'></a><a href='/f_20261224.csv'></a><a href='/f_20260901.csv'></a>", ["/f_20261224.csv"] = Pharmacies });

        var state = await ReadAsync(site, null);
        Assert.Equal((null, "https://health.example/f_20261224.csv", Today, 7, 1), (state.Problem, state.Address, state.DataDate, state.ItemCount, state.ItemsElsewhere));

        var again = await ReadAsync(site, state with { AttemptedAt = Now.AddDays(-8), ReadAt = Now.AddDays(-8), Failures = 1, Reason = "timeout", Problem = "it took too long" });
        Assert.Equal((null, 0, Now, Now.AddDays(-8), 3), (again.Problem, again.Failures, again.AttemptedAt, again.ReadAt!.Value, again.Municipalities.Count));
        Assert.Single(site.Requested, p => p == "/f_20261224.csv"); // the edition is the same: not downloaded again

        var file = new NationalFile { Sources = [state] };
        Assert.Empty(NationalIndexer.Due(Catalog, file, TimeSpan.FromDays(7), Now.AddDays(1)));
        Assert.Single(NationalIndexer.Due(Catalog, file, TimeSpan.FromDays(7), Now.AddDays(9)));
        Assert.Single(NationalIndexer.Due(Catalog, new NationalFile { Sources = [state with { Address = "https://elsewhere.example/f_20261224.csv" }] }, TimeSpan.FromDays(7), Now.AddDays(1)));
        Assert.Empty(NationalIndexer.Merge(new NationalCatalog { Sources = [] }, file, []).Sources); // what left the catalog leaves the index
    }

    [Fact]
    public async Task A_failure_or_half_a_file_keeps_what_was_known()
    {
        var known = await ReadAsync(new Web(new() { ["/list"] = "/f_20261223.csv", ["/f_20261223.csv"] = Pharmacies }), null);

        var gone = await ReadAsync(new Web([]), known);
        var half = await ReadAsync(new Web(new() { ["/list"] = "/f_20261224.csv", ["/f_20261224.csv"] = string.Join('\n', Pharmacies.Split('\n').Take(2)) }), gone);
        var page = await ReadAsync(new Web(new() { ["/list"] = "<html>Benvenuti</html>" }), half);

        Assert.Equal(("not_found", 1, 7), (gone.Reason, gone.Failures, gone.ItemCount));
        Assert.Equal(("unreadable", 2, 7, "https://health.example/f_20261223.csv"), (half.Reason, half.Failures, half.ItemCount, half.Address));
        Assert.Equal(("the publisher's page names no edition", 3, 3), (page.Problem, page.Failures, page.Municipalities.Count));
    }

    [Fact]
    public void The_catalogs_say_where_they_are_wrong()
    {
        var root = RepoPaths.FindRoot(AppContext.BaseDirectory)!;
        var diagnostics = new Diagnostics();
        var catalog = RepositoryLoader.LoadCatalog(root, diagnostics)!;
        var national = NationalCatalog.Load(root, catalog, diagnostics)!;
        Assert.Empty(diagnostics.Items.Select(i => i.Message));
        Assert.Equal((28, 18, "traffic-fines"), (national.Sources.Count(s => s.Calendars is null), national.Sources.Count(s => s.Calendars is not null), Assert.Single(national.Pages).Id));
        Assert.Equal("024129", FormerCodes.Load(root, diagnostics)!.Codes["024027"]);
        Assert.False(diagnostics.HasErrors);

        const string Source = "version: '1'\nsources:\n  - id: a\n    dataset: Z99\n    reader: schools\n    title: A\n    address: https://a.example/a.csv\n    version_page: https://a.example/\n    version_pattern: '\\d+'\n    publisher: A\n    landing_page: https://a.example/\n";
        Assert.Null(NationalCatalog.Parse(YamlMap.Parse(new StringReader(Source), "test", new Diagnostics())!, catalog));
        var unmarked = Source.Replace("Z99", "C11", StringComparison.Ordinal);
        Assert.Null(NationalCatalog.Parse(YamlMap.Parse(new StringReader(unmarked), "test", new Diagnostics())!, catalog)); // an edition with no place in the address
        unmarked = unmarked.Replace("    version_page: https://a.example/\n    version_pattern: '\\d+'\n", "", StringComparison.Ordinal);
        Assert.Null(NationalCatalog.Parse(YamlMap.Parse(new StringReader(unmarked), "test", new Diagnostics())!, catalog)); // no date at all
        Assert.NotNull(NationalCatalog.Parse(YamlMap.Parse(new StringReader(unmarked.Replace("schools", "projects", StringComparison.Ordinal)), "test", new Diagnostics())!, catalog));
        Assert.Null(FormerCodes.Parse(YamlMap.Parse(new StringReader("municipalities:\n  - { code: '24027', name: Castegnero, into: '024129' }\n"), "test", new Diagnostics())!));
    }

    // ---- A page for each municipality ----

    private static readonly NationalPages Fines = new(
        "fines", "C10", "Reports on fines", "Relazioni sulle multe", "https://interior.example/codes.json", "https://interior.example/e/{code}", new("proventi dell'anno <b>(\\d{4})</b>"), new("Non esistono"), (6, 30),
        "Ministry", null, "https://interior.example/");

    private const string Codes = """{"CO":[{"id":"1010010010","nome":"UNO (TO)"},{"id":"1010010020","nome":"DUE (TO)"},{"id":"1010010030","nome":"DUE (TO), cessato nel 2010"},{"id":"1010010040","nome":"UGUALE (TO)"},{"id":"1030010010","nome":"UGUALE (CO)"}],"AP":[]}""";

    private static string FinesOf(string code, params int[] years) =>
        $"<b>{code}</b>" + (years.Length == 0 ? "Non esistono documenti" : string.Join("", years.Select(y => $"relativa a proventi dell'anno <b>{y}</b>")));

    private static async Task<NationalSourceState?> ReadPagesAsync(Web site, NationalSourceState? known, DateTimeOffset now, int atMost = int.MaxValue)
    {
        using var client = new HttpClient(site, disposeHandler: false);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var reader = new MunicipalityPages(web, new FormerCodes(), [("001001", "Uno", "Piemonte"), ("001002", "Due", "Piemonte"), ("001004", "Uguale", "Piemonte"), ("017001", "Uguale", "Lombardia")], () => now, TextWriter.Null);
        return await reader.RunAsync(Fines, known, () => atMost-- <= 0, CancellationToken.None);
    }

    [Fact]
    public async Task The_page_of_each_municipality_is_read_once_until_the_next_year_is_due()
    {
        var site = new Web(new()
        {
            ["/e/1010010010"] = FinesOf("1010010010", 2025, 2024), ["/e/1010010020"] = FinesOf("1010010020"), ["/e/1010010040"] = FinesOf("1010010040", 2023), ["/e/1030010010"] = FinesOf("9999999999", 2025),
        })
        { Files = { ["/codes.json"] = Encoding.UTF8.GetBytes(Codes) } };

        var first = (await ReadPagesAsync(site, null, Now, atMost: 1))!;
        Assert.Equal((4, 1), (first.Municipalities.Count, site.Requested.Count(p => p.StartsWith("/e/", StringComparison.Ordinal)))); // the rest wait for the next update

        var state = (await ReadPagesAsync(site, first, Now))!;
        Assert.Equal(
            [
                new("001001", "report", 2, new DateOnly(2025, 12, 31), "1010010010", Now), new("001002", "report", 0, null, "1010010020", Now), new("001004", "report", 1, new DateOnly(2023, 12, 31), "1010010040", Now),
                new NationalCount("017001", "report", 0, null, "1030010010"), // the page of another body: not an answer
            ],
            state.Municipalities);
        Assert.Equal((null, 3, new DateOnly(2025, 12, 31)), (state.Problem, state.ItemCount, state.DataDate));
        Assert.Single(site.Requested, "/codes.json");

        bool[] Due(DateTimeOffset at) => state.Municipalities.Select(m => MunicipalityPages.IsDue(Fines, m, at)).ToArray();
        Assert.Equal([false, false, false, true], Due(Now.AddDays(1)));
        Assert.Equal([false, true, true, true], Due(Now.AddDays(46))); // 2025 can still arrive
        Assert.Equal([true, true, true, true], Due(new DateTimeOffset(2027, 7, 1, 0, 0, 0, TimeSpan.Zero))); // 2026 should be there
    }

    [Fact]
    public void A_municipality_keeps_the_code_of_the_region_it_was_in()
    {
        var codes = MunicipalityPages.ReadCodes(
            """{"CO":[{"id":"1110010010","nome":"SAN LEO (PU)"},{"id":"1080010020","nome":"DUE (RN)"},{"id":"1110010030","nome":"DUE (PU)"},{"id":"1110010040","nome":"ALTROVE (PU)"}]}"""u8.ToArray(),
            new FormerCodes(), [("099025", "San Leo", "Emilia-Romagna"), ("099001", "Due", "Emilia-Romagna")]);
        Assert.Equal(new Dictionary<string, string> { ["099025"] = "1110010010", ["099001"] = "1080010020" }, codes);
    }

    [Fact]
    public async Task A_site_that_does_not_answer_is_left_alone_and_keeps_what_was_known()
    {
        var many = string.Join(',', Enumerable.Range(1, 4).Select(n => $"{{\"id\":\"101001{n:0000}\",\"nome\":\"UNO\"}}"));
        Assert.Equal("unreadable", (await ReadPagesAsync(new Web([]) { Files = { ["/codes.json"] = Encoding.UTF8.GetBytes($"{{\"CO\":[{many}]}}") } }, null, Now))!.Reason); // one municipality of four

        var gone = (await ReadPagesAsync(new Web([]), null, Now))!;
        Assert.Equal(("not_found", 1, 0), (gone.Reason, gone.Failures, gone.Municipalities.Count));
        Assert.Null(await ReadPagesAsync(new Web([]), gone, Now.AddMinutes(5)));
        Assert.Equal(2, (await ReadPagesAsync(new Web([]), gone, Now.AddDays(60)))!.Failures);
    }

    [Fact]
    public void A_municipality_leads_to_its_page_and_says_the_last_year()
    {
        NationalSourceState Of(NationalCount count) => List("fines", "C10", read: true, count) with { MunicipalityPage = "https://interior.example/e/{code}" };

        var there = Page(Inputs("001001", Of(new("001001", "report", 5, new DateOnly(2025, 12, 31), "1010010010", Now))));
        Assert.Contains("<a href=\"https://interior.example/e/1010010010\" target=\"_blank\" rel=\"noopener noreferrer\"><b>List &lt;fines&gt;</b></a> <small class=\"sub\">5 years</small>", there, StringComparison.Ordinal);
        Assert.Contains("Ministry, data of 2025 ·", there, StringComparison.Ordinal);
        Assert.Contains("<b>Ministry</b> 2025</a>", there, StringComparison.Ordinal);
        Assert.DoesNotContain("fines.csv", there, StringComparison.Ordinal); // the file has the codes, not the data

        Assert.StartsWith("0", States(Inputs("001001", Of(new("001001", "report", 0, null, "1010010010", Now)))), StringComparison.Ordinal);
        Assert.StartsWith("-", States(Inputs("001001", Of(new("001001", "report", 0, null, "1010010010")))), StringComparison.Ordinal); // not read yet
    }

    // ---- On the site ----

    private static NationalSourceState List(string id, string dataset, bool read, params NationalCount[] counts) => new()
    {
        Id = id, Dataset = dataset, Title = $"List <{id}>", Address = $"https://ministry.example/{id}.csv", Publisher = "Ministry", License = "IODL-2.0", LandingPage = $"https://ministry.example/{id}",
        AttemptedAt = Now, ReadAt = read ? Now : null, DataDate = read ? Today : null, Reason = read ? null : "timeout", Problem = read ? null : "it took too long", Municipalities = [.. counts],
    };

    private static SitePages.Inputs Inputs(string istat, params NationalSourceState[] lists) => Inputs(istat, "Piemonte", lists);

    private static SitePages.Inputs Inputs(string istat, string region, params NationalSourceState[] lists)
    {
        DatasetScore Held(string id, string title) => new() { Id = id, Category = "C", Title = title, Priority = "medium", Frequency = "current", Holder = "other", Status = "to_verify" };
        var m = new MunicipalityScore { IstatCode = istat, Name = "Uno", Province = "Torino", Region = region, SizeClass = "small", Datasets = [Held("C10", "Pharmacies"), Held("C11", "Schools"), .. new[] { ("C05", "Contracts"), ("C12", "Employees"), ("C14", "Charging stations") }.Where(d => lists.Any(l => l.Dataset == d.Item1)).Select(d => Held(d.Item1, d.Item2))] };
        return new SitePages.Inputs(
            new ScoresFile { MethodVersion = "0.2", CatalogVersion = "0.3", GeneratedAt = Now, ReferenceDate = Today, Municipalities = [m] },
            Repository: null, new StateFile(), Survey: null, Discoveries: null, Platforms: null, RepositoryUrl: null, National: new NationalFile { Sources = [.. lists] });
    }

    private static string States(SitePages.Inputs input) => string.Concat(input.Scores.Municipalities.Select(m => string.Concat(input.Readings[m.IstatCode].States.Select(s => (char)s))));

    [Fact]
    public async Task The_file_is_where_the_page_of_the_year_says()
    {
        const string Header = "Anno;Descrizione Regione;Codice struttura;Subcodice;Codice Comune;Comune;Descrizione tipo struttura;Totale posti letto\n";
        const string Beds = "2023;PIEMONTE;010030;01;001001;AGLIE               ;Ospedale a gestione diretta;5\n2023;PIEMONTE;010030;01;001001;AGLIE   ;Ospedale a gestione diretta;9\n2023;PIEMONTE;010030;02;001001;AGLIE;Ospedale a gestione diretta;9\n2023;PIEMONTE;010031;;001001;AGLIE;Casa di cura privata accreditata;9\n";
        var source = Source with
        {
            Id = "hospitals", Dataset = "C19", Reader = NationalReader.Hospitals, Address = "https://health.example/files/{version}.csv", VersionPage = new Uri("https://health.example/sitemap.xml"),
            VersionPattern = new Regex(@"/beds-(\d{4})/"), EditionPage = "https://health.example/beds-{version}/", FilePattern = new Regex("\"/files/([^\"]+)\\.csv\""), YearDay = "0101",
        };
        var files = new Dictionary<string, string> { ["/sitemap.xml"] = "<loc>/beds-2023/</loc><loc>/beds-2022/</loc>", ["/beds-2023/"] = "<a href=\"/files/2025-07/Posti%20letto_2023_0.csv\">", ["/files/2025-07/Posti%20letto_2023_0.csv"] = Header + Beds };
        var state = await ReadAsync(new Web(files), null, source);
        Assert.Equal(("https://health.example/files/2025-07/Posti%20letto_2023_0.csv", new DateOnly(2023, 1, 1), "https://health.example/beds-2023/"), (state.Address, state.DataDate, state.LandingPage));
        Assert.Equal([new NationalCount("001001", "accredited_clinic", 1), new NationalCount("001001", "hospital", 2)], state.Municipalities);

        Assert.Equal(state.ReadAt, (await ReadAsync(new Web(files), state with { ReadAt = Now.AddDays(-9) }, source)).ReadAt?.AddDays(9)); // the same edition is not opened again
        files["/beds-2023/"] = "<html>";
        Assert.Contains("'2023' names no file", (await ReadAsync(new Web(files), state, source)).Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_page_of_an_edition_says_of_which_quarter_the_data_are()
    {
        var root = RepoPaths.FindRoot(AppContext.BaseDirectory)!;
        var source = NationalCatalog.Load(root, RepositoryLoader.LoadCatalog(root, new Diagnostics())!, new Diagnostics())!.Sources.Single(s => s.Id == "broadband");
        const string Page = "/reportistica/ai/ai_2026_14_10_comuni.html", File = "/arcgis/sharing/rest/content/items/e78bb4e1d6c64123a241d522d845daab/data";
        var files = new Dictionary<string, string>
        {
            ["/reportistica/ai/index.html"] = "<a href=\"ai_2026_14_10_province.html\"> <a href=\"ai_2026_14_10_comuni.html\"> <a href=\"ai_2026_16_07_comuni.html\">",
            [Page] = $"<title>Reportistica Comuni 2026 - 3 Quarter</title>\n\"url\": \"https://geo.agcom.it{File}\"",
            [File] = "\uFEFFRegione;Comune;pro_com;\"Celle\nraggiunte\";Copertura FTTH DESI\nPiemonte;Agliè;1001;9;97,1%\nPiemonte;Airasca;1002;9;0,0%\n",
        };
        var state = await ReadAsync(new Web(files), null, source);
        Assert.Equal(("https://geo.agcom.it" + File, new DateOnly(2026, 9, 30), "https://geo.agcom.it" + Page), (state.Address, state.DataDate, state.LandingPage));
        Assert.Equal([new NationalCount("001001", "broadband", 1), new NationalCount("001002", "broadband", 1)], state.Municipalities);

        var again = await ReadAsync(new Web(files), state with { ReadAt = Now.AddDays(-9) }, source); // not opened again
        Assert.Equal((Now.AddDays(-9), state.LandingPage), (again.ReadAt!.Value, again.LandingPage));

        var html = SitePages.Municipality(Inputs("001001", state with { Dataset = "C10" }) is var input ? input : null!, input.Scores.Municipalities[0]);
        Assert.Contains("<b>AGCOM</b> 2026</a>", html, StringComparison.Ordinal);
        Assert.Contains("AGCOM, data of 2026-09-30", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<html>Busy</html>", "(a page of 17 bytes came instead)")]
    [InlineData("{\"error\":1}", "(a message of 11 bytes came instead)")]
    public async Task An_error_in_place_of_the_file_is_tried_again_the_day_after(string sent, string says)
    {
        var state = await ReadAsync(new Web(new Dictionary<string, string> { ["/list"] = "/f_20261224.csv", ["/f_20261224.csv"] = sent }), null);
        Assert.Equal("unreadable", state.Reason);
        Assert.EndsWith(says, state.Problem, StringComparison.Ordinal);

        var file = new NationalFile { Sources = [state with { Address = "https://health.example/f_20261224.csv" }] };
        Assert.Empty(NationalIndexer.Due(Catalog, file, TimeSpan.FromDays(7), Now.AddHours(20)));
        Assert.Single(NationalIndexer.Due(Catalog, file, TimeSpan.FromDays(7), Now.AddHours(25)));
    }

    [Fact]
    public void The_earthquake_zones_keep_only_their_number()
    {
        static string[] Kinds(string zones) => [.. NationalReaders.Read(NationalReader.SeismicZones, Encoding.UTF8.GetBytes("COMUNE;COD_ISTAT_COMUNE;ZONA_SISMICA\n" + zones), Today).Select(i => $"{i.IstatCode} {i.Kind}")];
        Assert.Equal(["001001 seismic_zone_3", "001002 seismic_zone_2", "001003 seismic_zone_2", "001003 seismic_zone_3"], Kinds("Agliè;1001;3S\nAirasca;1002;2A-2b\nAla;1003;2A-3A-3B\n"));
        Assert.Throws<InvalidDataException>(() => Kinds("Agliè;1001;5\n"));
        Assert.Throws<InvalidDataException>(() => Kinds("Agliè;1001;\n"));

        var input = Inputs("001001", List("seismic-zones", "C10", read: true, new NationalCount("001001", "seismic_zone_2", 1), new NationalCount("001001", "seismic_zone_3", 1)));
        Assert.Contains("<b>Civil Protection</b> zone 2-3</a>", Page(input), StringComparison.Ordinal);
        Assert.Contains("</b>: zone 2-3", Page(input), StringComparison.Ordinal);
        Assert.Contains("\"zones\":[2,3]", Encoding.UTF8.GetString(MunicipalityDetail.Json(input, input.Scores.Municipalities[0])), StringComparison.Ordinal);
    }

    [Fact]
    public void Of_the_incomes_only_how_many_declared_them_is_kept()
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var table = new StreamWriter(archive.CreateEntry("incomes.csv").Open());
            table.Write("Codice Istat Comune;Denominazione Comune;Numero contribuenti;Reddito complessivo\n001001;AGLIE;1500;99\n0;0;5305;9\n");
        }

        var item = Assert.Single(NationalReaders.Read(NationalReader.Taxpayers, zip.ToArray(), Today));
        Assert.Equal(("taxpayers", "001001", 1500), (item.Kind, item.IstatCode, item.Amount));

        var html = Page(Inputs("001001", List("incomes", "C10", read: true, new NationalCount("001001", "taxpayers", 1500)) with { DataDate = new DateOnly(2024, 12, 31) }));
        Assert.Contains("<b>MEF</b> 2024</a>", html, StringComparison.Ordinal);
        Assert.Contains("<b>1,500</b> taxpayers", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("4717c6/classificazione-sismica-aggiornata-maggio-2025", "2025-05-31")]
    [InlineData("list-febbraio-2024", "2024-02-29")]
    [InlineData("2026_14_10", "2026-10-14")]
    [InlineData("2027_07_04", "2027-04-07")]
    [InlineData("list-may-2025", null)]
    [InlineData("maggio-20a5", null)]
    public void An_edition_can_end_with_a_month(string name, string? day) => Assert.Equal(day, NationalIndexer.DayOf(name)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    [Fact]
    public void Every_list_has_a_short_name_for_its_label()
    {
        var root = RepoPaths.FindRoot(AppContext.BaseDirectory)!;
        var lists = NationalCatalog.Load(root, RepositoryLoader.LoadCatalog(root, new Diagnostics())!, new Diagnostics())!;
        Assert.All(lists.Sources, s => Assert.InRange(NationalLists.ShortName(s.Id, s.Calendars is null ? "" : s.Publisher).Length, 1, 17));
    }

    private static string Page(SitePages.Inputs input) => SitePages.Municipality(input, input.Scores.Municipalities[0]);

    private const string Bodies = "\uFEFFANNO;CODI_TIPO_ISTITUZIONE;DESC_TIPO_ISTITUZIONE;CODI_ISTITUZIONE;DESC_ISTITUZIONE;CODI_FISCALE\n2024;C;COMUNI;1;COMUNE DI UNO;1\n2024;C;COMUNI;2;COMUNE DI DUE - GEMEINDE ZWEI;2\n"
        + "2024;C;COMUNI;3;COMUNE DI TRE;3\n2024;C;COMUNI;4;COMUNE DI UGUALE;4\n2024;C;COMUNI;5;COMUNE DI LIVO;5\n2024;CV;CONSERVATORIO;6;\"CONSERVATORIO \"\"X\"\" - UNO\";6\n2024;C;COMUNI;7;COMUNE DI ALTROVE;7";

    private const string BodyRegions = "ANNO;CODI_CATASTALE;DESC_CODICE_CATASTALE;CODI_PROVINCIA;DESC_PROVINCIA;CODI_REGIONE;DESC_REGIONE\n2024;A001;UNO;TO;TORINO;R1;PIEMONTE\n2024;A003;TRE;TO;TORINO;R1;PIEMONTE\n2024;B001;UGUALE;CO;COMO;R2;LOMBARDIA";

    private static byte[] Accounts(string staff) => Zip(("2024/OCCUPAZIONE_2024.CSV", "not opened"u8.ToArray()), ("2024/TipoIstituzione_Istituzione_2024.CSV", Encoding.UTF8.GetBytes(Bodies)),
        ("2024/RegioneProvinciaCatasto_2024.CSV", Encoding.UTF8.GetBytes(BodyRegions)), ("2024/DISTRIBUZIONE_GEOGRAFICA_COMPARTO_2024.CSV", Encoding.UTF8.GetBytes("REGIONE;ISTITUZIONE;CONTRATTO;CATEGORIA;QUALIFICA;UOMINI;DONNE\n" + staff)));

    [Fact]
    public void The_employees_of_a_municipality_are_found_by_its_name_and_region()
    {
        var (counts, items, elsewhere) = Count(NationalReader.Employees, Accounts("R1;C1;RALN;IR;0IR000;2;3\nR1;C1;RALN;EQ;0FZEQF;1;0\nR1;C2;RALN;IR;0IR000;4;0\nR1;C3;RALN;IR;0IR000;0;1\nR2;C4;RALN;IR;0IR000;7;\nR2;C5;RALN;IR;0IR000;1;1\nR1;CV6;AFAM;X;X;90;90\nR1;C7;RALN;IR;0IR000;1;0"));
        Assert.Equal([new("001001", "employees", 6), new("001002", "employees", 5), new("017001", "employees", 9)], counts); // 001003 merged into 001002, and in 017001 Uguale and Livo of Lombardy
        Assert.Equal((6, 1), (items, elsewhere));
        Assert.Empty(Count(NationalReader.Employees, Accounts("R1;C1;RALN;IR;0IR000;0;0")).Counts);
        Assert.Throws<InvalidDataException>(() => Count(NationalReader.Employees, Accounts("R1;C1;RALN;IR;0IR000;many;0")));
        Assert.Throws<InvalidDataException>(() => Count(NationalReader.Employees, Zip(("a.csv", "nothing"u8.ToArray()))));
    }

    [Theory]
    [InlineData("COMUNE DI UNO", "UNO")]
    [InlineData("COMUNE  DI  UNO ", "UNO")]
    [InlineData("COMUNE DI DIANO MARINA", "DIANO MARINA")]
    [InlineData("COMUNE DIANO MARINA", "DIANO MARINA")]
    [InlineData("COMUNE DI CHIENES - GEMEINDE KIENS", "CHIENES")]
    [InlineData("ROMA CAPITALE", "ROMA CAPITALE")]
    public void The_name_of_a_municipality_is_taken_from_the_one_of_the_body(string body, string name) => Assert.Equal(name, StaffAccounts.Name(body));

    [Fact]
    public void A_municipality_shows_its_employees_and_the_year_they_are_of()
    {
        var there = List("staff-accounts", "C12", read: true, new NationalCount("001001", "employees", 1500)) with { DataDate = new DateOnly(2025, 12, 31) };
        Assert.Contains("<b>1,500</b> permanent employees</p><p>Ministry, data of 2025 ·", Page(Inputs("001001", there)), StringComparison.Ordinal);

        var absent = Inputs("001001", List("staff-accounts", "C12", read: true)); // it can have not sent them: we do not say it has none
        Assert.Contains("or the figures were not sent", Page(absent), StringComparison.Ordinal);
        Assert.Contains("\"id\":\"C12\",\"status\":\"to_verify\"", Encoding.UTF8.GetString(MunicipalityDetail.Json(absent, absent.Scores.Municipalities[0])), StringComparison.Ordinal);
    }

    [Fact]
    public void A_municipality_shows_how_many_there_are_and_who_says_so()
    {
        var input = Inputs("001001", List("pharmacies", "C10", read: true, new("001001", "pharmacy", 2), new NationalCount("001001", "dispensary", 1)), List("schools", "C11", read: true, new NationalCount("001001", "primary", 1)));
        var html = Page(input);

        Assert.Equal("oo", States(input));
        Assert.Contains("<b>2</b> pharmacies · <b>1</b> dispensary", html, StringComparison.Ordinal);
        Assert.Contains("List &lt;schools&gt;: <b>1</b> primary", html, StringComparison.Ordinal);
        Assert.Contains("Ministry, data of 2026-12-24", html, StringComparison.Ordinal);
        Assert.Contains("<a class=\"chip\" href=\"https://ministry.example/pharmacies\" target=\"_blank\" rel=\"noopener noreferrer\"><b>Health</b> 3</a>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("nursery schools run by this province", html, StringComparison.Ordinal);

        var json = Encoding.UTF8.GetString(MunicipalityDetail.Json(input, input.Scores.Municipalities[0]));
        Assert.Contains("\"id\":\"C10\",\"status\":\"published\"", json, StringComparison.Ordinal);
        Assert.Contains("\"counts\":{\"pharmacy\":2,\"dispensary\":1}", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("own", true, "")]
    [InlineData("group", true, "figures of several municipalities together")]
    [InlineData("former", false, "figures still under the municipality or municipalities it was before")]
    public void Waste_leads_to_the_official_page_of_the_municipality(string kind, bool ownPage, string says)
    {
        var input = Inputs("001001", List("waste", "C10", read: true, new NationalCount("001001", kind, 1)) with { DataDate = new DateOnly(2025, 12, 31), MunicipalityPage = "https://ministry.example/m?c={region}{istat}" });
        var page = ownPage ? "https://ministry.example/m?c=01001001" : "https://ministry.example/waste";

        var html = Page(input);
        Assert.Contains($"<a class=\"chip\" href=\"{page}\" target=\"_blank\" rel=\"noopener noreferrer\"><b>ISPRA</b> 2025</a>", html, StringComparison.Ordinal);
        Assert.Contains("Ministry, data of 2025 ·", html, StringComparison.Ordinal);
        Assert.Contains(says, html, StringComparison.Ordinal);
        Assert.Equal(ownPage, Encoding.UTF8.GetString(MunicipalityDetail.Json(input, input.Scores.Municipalities[0])).Contains("\"municipality_page\"", StringComparison.Ordinal));
    }

    [Fact]
    public void The_votes_lead_to_the_file_of_their_day()
    {
        var municipal = List("votes-municipal", "C10", read: true, new NationalCount("001001", "vote", 1, new DateOnly(2024, 6, 9))) with { Address = "https://ministry.example/m-20261224.zip" };
        var referendum = List("votes-referendum", "C10", read: true, new NationalCount("001001", "vote", 1, Today));

        var input = Inputs("001001", municipal, referendum);
        var html = Page(input);
        Assert.Contains("<a href=\"https://ministry.example/m-20240609.zip\" rel=\"noopener noreferrer\"><b>List &lt;votes-municipal&gt;</b></a> · 2024-06-09", html, StringComparison.Ordinal);
        Assert.Contains("<b>Interior</b> 2026</a>", html, StringComparison.Ordinal);
        Assert.Contains("\"date\":\"2024-06-09\"", Encoding.UTF8.GetString(MunicipalityDetail.Json(input, input.Scores.Municipalities[0])), StringComparison.Ordinal);

        const string Region = "run by the region or the province";
        Assert.DoesNotContain(Region, html, StringComparison.Ordinal);
        Assert.Contains(Region, Page(Inputs("007001", "Valle d'Aosta/Vallée d'Aoste", referendum with { Municipalities = [new("007001", "vote", 1, Today)] })), StringComparison.Ordinal);
    }

    [Fact]
    public void Nothing_in_the_lists_is_an_answer_only_when_they_were_all_read()
    {
        var input = Inputs("001001", List("pharmacies", "C10", read: true), List("state", "C11", read: true), List("private", "C11", read: false));
        Assert.Equal("0-", States(input));
        Assert.Contains("The national list has none in this municipality", Page(input), StringComparison.Ordinal);
        Assert.Contains("We could not read all the lists yet", Page(input), StringComparison.Ordinal);

        var mappano = Inputs("001316", List("pharmacies", "C10", read: true)); // born from Caselle Torinese: the list may not know it
        Assert.Equal("--", States(mappano));
        Assert.Contains("the municipality this one was born from", Page(mappano), StringComparison.Ordinal);

        Assert.DoesNotContain("id=\"national\"", Page(Inputs("001001")), StringComparison.Ordinal);
    }

    // ---- Helpers ----

    private static readonly NationalSource Source = new(
        "pharmacies", "C10", NationalReader.Pharmacies, "Pharmacies", "Farmacie", "https://health.example/f_{version}.csv", new Uri("https://health.example/list"), new("f_(\\d{8})\\.csv"), "Ministry", "IODL-2.0", "https://health.example/list");

    private static readonly NationalCatalog Catalog = new() { Sources = [Source] };

    private static async Task<NationalSourceState> ReadAsync(Web site, NationalSourceState? known, NationalSource? source = null)
    {
        using var client = new HttpClient(site, disposeHandler: false);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var file = new NationalFile { Sources = known is null ? [] : [known] };
        return Assert.Single(await new NationalIndexer(web, () => Task.FromResult<NationalPlaces?>(Places), () => Now, TextWriter.Null).RunAsync([source ?? Source], file, () => false, CancellationToken.None));
    }

    private sealed class Web(Dictionary<string, string> files) : HttpMessageHandler
    {
        public List<string> Requested { get; } = [];

        public Dictionary<string, byte[]> Files { get; init; } = [];

        public DateTimeOffset? LastModified { get; init; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.PathAndQuery;
            Requested.Add(path);
            if (Files.TryGetValue(path, out var file))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(file), RequestMessage = request });
            }

            if (!files.TryGetValue(path, out var text))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request });
            }

            var answer = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, path.Contains(".csv", StringComparison.Ordinal) ? "text/csv" : "text/html"), RequestMessage = request };
            answer.Content.Headers.LastModified = LastModified;
            return Task.FromResult(answer);
        }
    }
}
