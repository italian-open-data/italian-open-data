using ItalianOpenData.Survey;

namespace ItalianOpenData.Tests;

public class IstatAreasTests
{
    // The first lines of the ISTAT file, as published: semicolons, and a header whose quoted names span two lines.
    private const string Sample =
        "Codice Regione;\"Codice dell'Unità territoriale sovracomunale \n(valida a fini statistici)\";Codice Provincia (Storico)(1);Progressivo del Comune (2);Codice Comune formato alfanumerico;Denominazione (Italiana e straniera);Denominazione in italiano;Denominazione altra lingua;Codice Ripartizione Geografica;Ripartizione geografica;Denominazione Regione;\"Denominazione dell'Unità territoriale sovracomunale \n(valida a fini statistici)\";Tipologia di Unità territoriale sovracomunale ;Flag Comune capoluogo di provincia/città metropolitana/libero consorzio;Sigla automobilistica;Codice Comune formato numerico\r\n"
        + "16;071;071;020;071020;Cerignola;Cerignola;;4;Sud;Puglia;Foggia;1;0;FG;71020\r\n"
        + "16;272;072;006;072006;Bari;Bari;;4;Sud;Puglia;Bari;3;1;BA;72006\r\n"
        + "16;272;072;001;072001;Acquaviva delle Fonti;Acquaviva delle Fonti;;4;Sud;Puglia;Bari;3;0;BA;72001\r\n";

    [Fact]
    public void Reads_province_and_region_by_the_historical_province_code()
    {
        var areas = IstatAreas.Parse(Sample);

        Assert.Equal(2, areas.Count);
        var bari = areas["072"]; // the code the municipalities' own codes start with, not the metropolitan city's 272
        Assert.Equal(("072", "Bari", "BA"), (bari.Province.IstatCode, bari.Province.Name, bari.Province.Code));
        Assert.Equal(("16", "Puglia"), (bari.Region.IstatCode, bari.Region.Name));
    }

    [Fact]
    public void Adds_the_new_sardinian_codes_that_IndicePA_uses()
    {
        var areas = IstatAreas.Parse(Sample + "20;090;090;047;090047;Olbia;Olbia;;5;Isole;Sardegna;Sassari;2;0;SS;90047\r\n");

        var gallura = areas["113"];
        Assert.Equal(("113", "Nord-Est Sardegna"), (gallura.Province.IstatCode, gallura.Province.Name));
        Assert.Equal(("20", "Sardegna"), (gallura.Region.IstatCode, gallura.Region.Name));
        Assert.Equal("Sassari", areas["090"].Province.Name); // the old code stays
        Assert.False(IstatAreas.Parse(Sample).ContainsKey("113")); // no Sardinia in the file, nothing added
    }
}
