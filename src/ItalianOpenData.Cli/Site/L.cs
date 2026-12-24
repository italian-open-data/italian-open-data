using System.Globalization;
using System.Text.RegularExpressions;
using ItalianOpenData.Scoring;

namespace ItalianOpenData.Site;

/// <summary>
/// The language of the page being written. A site is in one language: ours in Italian; the English words are for a
/// site of its own (<c>iod site --language en</c>, docs/ROADMAP.md). Pages pick their words with <see cref="T"/>; numbers meant for people use <see cref="N"/>,
/// never in attributes the browser parses (CSS widths, SVG coordinates, aria values), which stay invariant.
/// </summary>
public static partial class L
{
    [ThreadStatic]
    private static bool _italian;

    /// <summary>The languages a site can be written in; the first is the one we publish.</summary>
    public static readonly string[] Languages = ["it", "en"];

    private static readonly NumberFormatInfo ItalianNumbers = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

    public static bool It => _italian;

    public static string Code => It ? "it" : "en";

    public static void Set(string code) => _italian = code == "it";

    public static string T(string en, string it) => It ? it : en;

    /// <summary>A number for people: "58.0" in English, "58,0" in Italian; thousands "7,152" and "7.152".</summary>
    public static string N(double value, string format) =>
        It ? value.ToString(format, ItalianNumbers) : value.ToString(format, CultureInfo.InvariantCulture);

    public static string Size(string sizeClass) => sizeClass switch
    {
        "small" => T("small", "piccolo"),
        "medium" => T("medium", "medio"),
        "large" => T("large", "grande"),
        _ => sizeClass,
    };

    public static string Priority(string priority) => priority switch
    {
        "high" => T("high", "alta"),
        "medium" => T("medium", "media"),
        "low" => T("low", "bassa"),
        _ => priority,
    };

    public static string Frequency(string frequency) => frequency switch
    {
        "annual" => T("annual", "annuale"),
        "semiannual" => T("semiannual", "semestrale"),
        "quarterly" => T("quarterly", "trimestrale"),
        "monthly" => T("monthly", "mensile"),
        "on_event" => T("on event", "a evento"),
        "continuous" => T("continuous", "continuo"),
        "current" => T("current", "corrente"),
        _ => frequency.Replace('_', ' '),
    };

    public static string Holder(string holder) => holder switch
    {
        "municipality" => T("the municipality", "il comune"),
        "other" => T("another body", "un altro ente"),
        _ => holder,
    };

    public static string Status(string status) => status switch
    {
        "published" => T("published", "pubblicato"),
        "missing" => T("missing", "mancante"),
        "to_verify" => T("to research", "da censire"),
        "not_applicable" => T("not applicable", "non applicabile"),
        Scorer.Unreadable => T("closed to robots", "chiuso ai robot"),
        _ => status.Replace('_', ' '),
    };

    /// <summary>Why a site was closed to automated clients, in a few words.</summary>
    public static string AccessReason(string reason) => reason switch
    {
        "robots_txt" => T("robots.txt forbids it", "lo vieta il robots.txt"),
        "anti_bot" => T("anti-bot page", "pagina anti-bot"),
        "refused" => T("access denied", "accesso negato"),
        "not_found" => T("address not found", "indirizzo inesistente"),
        "server_error" => T("server error", "errore del server"),
        "rate_limited" => T("too many requests", "troppe richieste"),
        _ => T("does not answer robots", "non risponde ai robot"),
    };

    public static string AccessScope(string scope) => scope switch
    {
        "website" => T("the website", "il sito"),
        _ => T("Amministrazione trasparente", "Amministrazione trasparente"),
    };

    public static string Outcome(string outcome) => outcome switch
    {
        "ok" => T("Working", "Funzionante"),
        "not_modified" => T("Working, unchanged", "Funzionante, invariato"),
        "broken_link" => T("Broken link (4xx)", "Link rotto (4xx)"),
        "server_error" => T("Server error (5xx)", "Errore del server (5xx)"),
        "timeout" => T("No answer (timeout)", "Nessuna risposta (timeout)"),
        "network_error" => T("Unreachable", "Irraggiungibile"),
        "blocked_by_robots" => T("Forbidden by robots.txt", "Vietato dal robots.txt"),
        "too_large" => T("Too large to check", "Troppo grande da controllare"),
        "corrupted" => T("Corrupted or wrong content", "Contenuto corrotto o sbagliato"),
        "not_checked" => T("Not checked yet", "Non ancora controllato"),
        _ => outcome.Replace('_', ' '),
    };

    /// <summary>
    /// A step the scorer suggests (written in English in scores.json), in the page's language. The scorer writes a
    /// fixed set of sentences; one this table does not know is shown as it is.
    /// </summary>
    public static string Action(string action, DatasetScore dataset)
    {
        if (!It)
        {
            return action;
        }

        var title = dataset.TitleIt ?? dataset.Title;
        Match m;
        if ((m = PublishAsRegex().Match(action)).Success)
        {
            return $"Pubblicare \"{title}\" in formato {m.Groups[2].Value.Replace(" or ", " o ", StringComparison.Ordinal)}.";
        }

        if (PublishRegex().IsMatch(action))
        {
            return $"Pubblicare \"{title}\".";
        }

        if ((m = EditionDueRegex().Match(action)).Success)
        {
            return $"Pubblicare l'edizione {m.Groups[1].Value} (attesa da {m.Groups[2].Value}).";
        }

        if ((m = EditionBrokenRegex().Match(action)).Success)
        {
            return $"L'edizione {m.Groups[1].Value} è elencata ma i suoi link non funzionano.";
        }

        if ((m = MachineReadableRegex().Match(action)).Success)
        {
            return $"Pubblicarlo anche in un formato leggibile da macchina ({m.Groups[1].Value.Replace(" or ", " o ", StringComparison.Ordinal)}).";
        }

        return action switch
        {
            "None of the links works: fix or replace them." => "Nessun link funziona: correggerli o sostituirli.",
            "Declare an explicit open license (e.g. CC BY 4.0)." => "Dichiarare una licenza aperta esplicita (es. CC BY 4.0).",
            "Describe the content and the date of the last update on the landing page." => "Descrivere nella pagina il contenuto e la data dell'ultimo aggiornamento.",
            "Allow automated clients in robots.txt: data that a program cannot read cannot be reused." => "Consentire l'accesso automatico nel robots.txt: un dato che un programma non può leggere non si può riusare.",
            "Serve the pages to automated clients too, without an anti-bot challenge." => "Servire le pagine anche ai client automatici, senza verifica anti-bot.",
            "Let automated clients in: the server refuses them (HTTP 401 or 403)." => "Far entrare i client automatici: il server li rifiuta (HTTP 401 o 403).",
            "Fix the address of the site or of its transparency section: it leads nowhere." => "Correggere l'indirizzo del sito o della sua sezione trasparenza: non porta a nulla.",
            "Make the site reachable by automated clients: the server refuses or drops their connections." => "Rendere il sito raggiungibile dai client automatici: il server rifiuta o interrompe le loro connessioni.",
            "Allow automated clients in robots.txt for these files: a program cannot read them today." => "Consentire l'accesso automatico a questi file nel robots.txt: oggi un programma non può leggerli.",
            _ => action,
        };
    }

    [GeneratedRegex(@"^Publish ""(.*)"" as (.*)\.$")]
    private static partial Regex PublishAsRegex();

    [GeneratedRegex(@"^Publish ""(.*)""\.$")]
    private static partial Regex PublishRegex();

    [GeneratedRegex(@"^Publish the (\S+) edition \(due since (\S+)\)\.$")]
    private static partial Regex EditionDueRegex();

    [GeneratedRegex(@"^The (\S+) edition is listed but its links do not work\.$")]
    private static partial Regex EditionBrokenRegex();

    [GeneratedRegex(@"^Also publish it in a machine-readable format \((.*)\)\.$")]
    private static partial Regex MachineReadableRegex();
}
