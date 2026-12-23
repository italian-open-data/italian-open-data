using ItalianOpenData.Loading;
namespace ItalianOpenData.Tests;

public class SlugTests
{
    [Theory]
    [InlineData("Presicce - Acquarica", "presicce-acquarica")]
    [InlineData("Duino Aurisina-Devin Nabrežina", "duino-aurisina-devin-nabrezina")]
    [InlineData("Città di Castello", "citta-di-castello")]
    [InlineData("Sankt Ulrich/Ortisei Straße", "sankt-ulrich-ortisei-strasse")]
    public void Keeps_accented_letters_without_their_accent(string name, string slug) => Assert.Equal(slug, Slugs.Of(name));

    [Theory]
    [InlineData("Valle d'Aosta/Vallée d'Aoste", "valle-d-aosta")]
    [InlineData("Trentino-Alto Adige/Südtirol", "trentino-alto-adige")]
    [InlineData("Bolzano/Bozen", "bolzano")]
    [InlineData("Forlì-Cesena", "forli-cesena")]
    public void Names_areas_by_their_Italian_name(string name, string slug) => Assert.Equal(slug, Slugs.OfArea(name));
}
