using System.Globalization;
using System.Text.RegularExpressions;

namespace ItalianOpenData.Services;

/// <summary>How the sites of the municipalities write of the waste calendar, as seen in the study of 100 of them (studies/waste-calendar).</summary>
internal static partial class WasteCalendarWords
{
    [GeneratedRegex(@"rifiut|differenziat|(?:calendari\w*|giorni)\s+(?:di\s+|della\s+|e\s+orari\s+)?raccolta|raccolta\s+(?:dei\s+)?(?:porta|domiciliare|rsu|umido|carta|plastica|vetro)|porta\s+a\s+porta|igiene\s+urbana|nettezza|eco.?calendari|abfall|müll|\brsu\b|garbage", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    public static partial Regex Waste();

    [GeneratedRegex(@"calendari|giorni\s+(?:di|e\s+orari\s+(?:di|della))\s+raccolta|kalender|garbage.calendar", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    public static partial Regex Calendar();

    /// <summary>In a page about waste, a file with a year and one of these is a calendar too.</summary>
    [GeneratedRegex(@"raccolt|calendar|zona|utenz|opuscol|depliant", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    public static partial Regex Collection();

    /// <summary>What leads, from the home page, to a page that speaks of waste.</summary>
    [GeneratedRegex(@"^(?:servizi|tutti i servizi|ambiente|ambiente e territorio|tutela ambientale|ecologia|vivere .*|aree tematiche)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    public static partial Regex Topic();

    /// <summary>Not the calendar: a change for a holiday, the delivery of the bags, the cleaning of the streets, the tax, a photo contest.</summary>
    [GeneratedRegex(@"variazion|modific|sospen|sospes|festiv|nataliz|consegn|distribuzion|spazza|lavaggio|ingombrant|\btari\b|scadenz|tribut|foto|sangue|funghi|firme|\boli[oi]\b|\braee\b|percentual|differita|sciopero", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    public static partial Regex Notice();

    /// <summary>A page of the site that is about the collection as a whole.</summary>
    [GeneratedRegex(@"^\W*(?:\S+\s+){0,2}(?:raccolta (?:differenziata|rifiuti|dei rifiuti|porta a porta)|gestione (?:dei )?rifiuti|trasparenza (?:gestione |servizio )?rifiuti|rifiuti|servizio (?:di )?raccolta)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    public static partial Regex Page();

    /// <summary>The parts of a site map that can have it.</summary>
    [GeneratedRegex(@"page|pagin|post-|posts-post|notizi|news|avvis|novit|comunicat|document|servizi|contenuti|articol", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    public static partial Regex Map();

    /// <summary>Never opened, nor kept: the register of the acts, what starts a job on the server, a login; and what names people.</summary>
    [GeneratedRegex(@"albo.?pretorio|/albo|csv-download|/batch|/login|/auth-service/|/sso\b|/wp-admin|logout|/feed/?$|appalt|bandi|gara|delibera|determin", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    public static partial Regex Never();

    [GeneratedRegex(@"\bsig\b|\bdott|curricul|graduatori", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    public static partial Regex Person();

    /// <summary>Apps, networks and bodies that many sites link: none is the page of the operator.</summary>
    [GeneratedRegex(@"junker|riciclario|play\.google|apple\.com|dizionariorifiuti|differenziapp|facebook|twitter|(?:^|\.)x\.com|instagram|youtube|youtu\.be|whatsapp|t\.me|telegram|linkedin|google\.|goo\.gl|pagopa|agid\.gov|form\.|pinterest|normattiva|arera\.it", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    public static partial Regex Common();

    [GeneratedRegex(@"\.(?:pdf|docx?|xlsx?|ods|csv|ics|jpe?g|png|zip)$|/download/[^/]+-\d+-\d+-\d+-[0-9a-f]{32}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] // the second is ComWeb's
    public static partial Regex File();

    [GeneratedRegex(@"^/(?:de-de|en-us|en-gb|fr-fr|es-es|en|de|fr|es|sl)(?:/|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    public static partial Regex OtherLanguage();

    [GeneratedRegex(@"\b\d{1,2}[./-]\d{1,2}[./-]20\d\d\b", RegexOptions.CultureInvariant)]
    private static partial Regex Day();

    [GeneratedRegex(@"(?<!\d)20[12]\d(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex Years();

    /// <summary>The last year a text names, up to <paramref name="last"/>; the one of a whole date is of the news, not of the calendar.</summary>
    public static int? Year(string text, int last) =>
        Years().Matches(Day().Replace(text, " ")).Select(m => int.Parse(m.Value, CultureInfo.InvariantCulture)).Where(y => y <= last).Select(y => (int?)y).Max();
}
