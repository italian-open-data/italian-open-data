using System.Text;

namespace ItalianOpenData.Loading;

/// <summary>Names as they are written in the folders of the repository: "Sant'Agata di Puglia" → "sant-agata-di-puglia".</summary>
public static class Slugs
{
    public static string Of(string title, int length = 40)
    {
        var b = new StringBuilder();
        foreach (var c in title.ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                b.Append(c);
            }
            else if (Plain(c) is { } plain)
            {
                b.Append(plain); // "Vallée" → "vallee", "Südtirol" → "sudtirol", "Nabrežina" → "nabrezina"
            }
            else if (b.Length > 0 && b[^1] != '-')
            {
                b.Append('-');
            }

            if (b.Length >= length)
            {
                break;
            }
        }

        return b.ToString().Trim('-');
    }

    /// <summary>A region's or province's folder: by its Italian name only ("Bolzano/Bozen" → "bolzano").</summary>
    public static string OfArea(string name) => Of(name.Split('/')[0]);

    /// <summary>The letter without its accent, for the accented letters of Italian, German, French and Slovenian names.</summary>
    private static string? Plain(char c) => c switch
    {
        'à' or 'á' or 'â' or 'ä' or 'ã' or 'å' => "a",
        'è' or 'é' or 'ê' or 'ë' => "e",
        'ì' or 'í' or 'î' or 'ï' => "i",
        'ò' or 'ó' or 'ô' or 'ö' or 'õ' or 'ø' => "o",
        'ù' or 'ú' or 'û' or 'ü' => "u",
        'ç' or 'č' or 'ć' => "c",
        'š' => "s",
        'ž' => "z",
        'ñ' => "n",
        'ß' => "ss",
        'æ' => "ae",
        'œ' => "oe",
        _ => null,
    };
}
