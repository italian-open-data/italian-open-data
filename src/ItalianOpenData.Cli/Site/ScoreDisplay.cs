using System.Text;

namespace ItalianOpenData.Site;

/// <summary>
/// Whether the pages show scores and rankings. Set aside on 2026-12-24 until there are enough data for a method that makes
/// sense (docs/ROADMAP.md, milestone 6): the scores are still computed and are in the database, and turning this on brings
/// back the podiums, the rankings, the columns and the trend.
/// </summary>
public static class ScoreDisplay
{
    [ThreadStatic]
    private static bool _shown;

    public static bool Shown => _shown;

    public static void Set(bool shown) => _shown = shown;

    /// <summary>What stands at the address of the rankings meanwhile, so that the links to it still lead somewhere.</summary>
    public static string SuspendedPage()
    {
        var b = new StringBuilder();
        SiteLayout.Open(b, L.T("Rankings set aside — Italian Open Data", "Classifiche messe da parte — Italian Open Data"), L.T("Why the scores and the rankings are not shown for now.", "Perché per ora i punteggi e le classifiche non si vedono."), "", null, "rankings.html");
        b.Append($"<h1>{L.T("Rankings set aside", "Classifiche messe da parte")}</h1>");
        b.Append(L.T(
            "<section class=\"card\"><p>A score makes sense when there are the data it measures. Today there are not enough: many municipalities cannot be read yet, and every new kind of data would change all the scores. Meanwhile a low score could speak of our reading, and not of the municipality.</p><p>The scores will come back with a new method, when the data cover most of Italy.</p><p>The facts are all here: <a href=\"municipalities/index.html\">which data each municipality has, what is missing and why</a>.</p></section>",
            "<section class=\"card\"><p>Un punteggio ha senso quando ci sono i dati che misura. Oggi non bastano: molti comuni non si riescono ancora a leggere, e ogni nuovo tipo di dato cambierebbe tutti i punteggi. Nel frattempo un punteggio basso potrebbe parlare della nostra lettura, e non del comune.</p><p>I punteggi torneranno con un metodo nuovo, quando i dati copriranno gran parte d'Italia.</p><p>I fatti ci sono tutti: <a href=\"municipalities/index.html\">quali dati ha ogni comune, che cosa manca e perché</a>.</p></section>"));
        SiteLayout.Close(b);
        return b.ToString();
    }
}
