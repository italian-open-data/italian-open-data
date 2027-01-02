using System.Globalization;
using System.Text.RegularExpressions;
using ItalianOpenData.Loading;
using ItalianOpenData.National;
using ItalianOpenData.Survey;

namespace ItalianOpenData.Services;

/// <summary>
/// Where a site says where the recycling centre is and when it opens, and how bulky waste is collected: told by the pages that the search of the
/// calendar opens, with the rules of the study of 100 municipalities (studies/waste-places). Only the address is kept, with the year of a notice:
/// the hours are for who opens the page.
/// </summary>
internal sealed partial class WasteServices(string town, int year)
{
    public const string BulkyWaste = "bulky_waste";

    /// <summary>In the order they are shown.</summary>
    public static readonly IReadOnlyList<string> Kinds = [WasteCalendars.RecyclingCentre, BulkyWaste];

    /// <summary>A notice older than this says nothing of today; some lasting pages carry the day they were first written, so it is not less.</summary>
    private const int MaxYears = 5;

    private sealed record Hit(string Kind, Uri Url, int Score, bool IsWhole, int? Year);

    private readonly List<Hit> _hits = [];

    private readonly string _town = $"-{Slugs.Of(town, int.MaxValue)}-";

    /// <summary>What a link, or an address of the map, is about; null for the others, and for what only names it: a closure, rules, a contract.</summary>
    public static string? KindOf(string words) => AsideRegex().IsMatch(words) ? null : CentreRegex().IsMatch(words) ? WasteCalendars.RecyclingCentre : BulkyRegex().IsMatch(words) ? BulkyWaste : null;

    /// <summary>Whether a page was found that says all there is to say.</summary>
    public bool Has(string kind) => _hits.Exists(h => h.Kind == kind && h.IsWhole);

    public bool HasAny(string kind) => _hits.Exists(h => h.Kind == kind);

    /// <param name="link">The words of the link that led here.</param>
    /// <param name="isOwn">On the site of the municipality; a page of somebody else must name it.</param>
    public void Read(string html, Uri page, string link, bool isOwn)
    {
        var body = FrameRegex().Replace(html, " ");
        var heading = TitleRegex().Match(body);
        if (!heading.Success)
        {
            body = InnerFrameRegex().Replace(html, " "); // some platforms have the title, and more, in the header
            heading = TitleRegex().Match(body);
        }

        var title = heading.Success ? Plain(heading.Groups[1].Value) : "";
        var text = Plain(body);
        var path = Uri.UnescapeDataString(page.AbsolutePath);
        var isHere = isOwn || $"-{Slugs.Of($"{page.Host} {path} {title}", int.MaxValue)}-".Contains(_town, StringComparison.Ordinal);
        var isList = PagedRegex().IsMatch(page.Query); // what it names is of the items it lists
        var isAside = AsideRegex().IsMatch($"{title} {link}");
        var said = WasteCalendarWords.Year(title, year + 1) ?? Published(text, title) ?? WasteCalendarWords.Year(path.Replace('/', ' '), year + 1);

        // Named by its title, the whole page speaks of it; otherwise only what is near the words does.
        var isCentre = !isAside && (CentreRegex().IsMatch(title) || CentreRegex().IsMatch(link));
        var (hours, address) = isCentre ? (HasHours(text), AddressRegex().IsMatch(text)) : (false, false);
        if (!isCentre && !isList && !CentreRegex().IsMatch(title) && Near(text, CentreRegex()).Any(n => HasHours(n) && AddressRegex().IsMatch(n)))
        {
            (hours, address) = (true, true);
        }

        if (isHere && (isCentre ? hours || address || OpeningRegex().IsMatch(title) : hours && address))
        {
            Add(WasteCalendars.RecyclingCentre, (isCentre ? 3 : 0) + (hours ? 4 : 0) + (address ? 2 : 0), isCentre && hours && address);
        }

        var isBulky = !isAside && (BulkyRegex().IsMatch(title) || BulkyRegex().IsMatch(link));
        var days = isBulky ? EveryRegex().IsMatch(text) : !isList && Near(text, BulkyRegex()).Any(EveryRegex().IsMatch);
        if (isBulky ? isHere || BulkyRegex().IsMatch(path) : isHere && days)
        {
            Add(BulkyWaste, (isBulky ? 4 : 0) + (days ? 3 : 0), isBulky && (days || said is null || said >= year - 1));
        }

        void Add(string kind, int score, bool isWhole)
        {
            if (said is null || said >= year - MaxYears)
            {
                _hits.Add(new Hit(kind, page.Fragment.Length == 0 ? page : new Uri(page.GetLeftPart(UriPartial.Query)), score + (isOwn ? 1 : 0) + (said is null ? 2 : said >= year - 1 ? 1 : 0), isWhole, said));
            }
        }
    }

    /// <summary>A file is never opened: it counts when its name says that it has the hours, or the days.</summary>
    public void File(Uri url, string words)
    {
        var said = WasteCalendarWords.Year(words, year + 1);
        if (KindOf(words) is { } kind && (OpeningRegex().IsMatch(words) || WasteCalendarWords.Calendar().IsMatch(words)) && (said is null || said >= year - MaxYears))
        {
            _hits.Add(new Hit(kind, url, 2, IsWhole: false, said));
        }
    }

    /// <summary>One page for each: the one that says most; of two that say as much, the newest.</summary>
    public IReadOnlyList<PlaceSheet> Best() => Kinds
        .Select(k => _hits.Where(h => h.Kind == k).OrderByDescending(h => h.Score).ThenByDescending(h => h.Year ?? 0).FirstOrDefault())
        .OfType<Hit>()
        .Select(h => new PlaceSheet(h.Kind, h.Url.AbsoluteUri, null, h.Year))
        .ToList();

    /// <summary>The year of the day a news item shows under its title ("Data: 30 marzo 2026"); a page that lasts shows only when it was last changed.</summary>
    private int? Published(string text, string title)
    {
        var from = title.Length > 0 ? Math.Max(text.LastIndexOf(title, StringComparison.Ordinal), 0) : 0;
        var match = PublishedRegex().Match(text) is { Success: true } said ? said : DateRegex().Match(text[from..Math.Min(text.Length, from + title.Length + 60)]);
        return match.Success && int.Parse(match.Groups["year"].Value, CultureInfo.InvariantCulture) is var of && of <= year + 1 ? of : null;
    }

    /// <summary>What is around the words, each time they appear.</summary>
    private static IEnumerable<string> Near(string text, Regex words) =>
        words.Matches(text).Take(8).Select(m => text[Math.Max(0, m.Index - 100)..Math.Min(text.Length, m.Index + m.Length + 350)]);

    private static bool HasHours(string text) => HoursRegex().IsMatch(text) && DayRegex().IsMatch(text);

    private static string Plain(string html) => SpaceRegex().Replace(HtmlLinks.VisibleText(html), " ").Trim();

    // "CCR" is not here: it is also the town council of the children.
    [GeneratedRegex(@"centr[oi]\s+(?:comunal[ei]\s+|intercomunal[ei]\s+)?(?:di\s+|per\s+la\s+|della\s+)?raccolta|isol[ae]\s+ecologic|eco.?centr[oi]\b|eco.?piazzol|piazzol[ae]\s+ecologic|piattaform[ae]\s+ecologic|eco.?stazion|stazion[ei]\s+ecologic|ricicleria|recyclinghof|centr[oi]\s+(?:di\s+)?(?:riciclo|conferimento)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CentreRegex();

    [GeneratedRegex(@"ingombrant|sperrmüll", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BulkyRegex();

    /// <summary>What names it and does not say where, when or how; the centre for blood, for refugees and for lost animals are something else.</summary>
    [GeneratedRegex(@"chius|variazion|modific|sospen|sospes|festiv|feste\b|nataliz|straordinari|inaugur|regolament|disciplinar|indagin|affidament|autorizz|totem|lavori|manutenz|ripresa|sangue|sfollat|emergenz|alluvion|animal", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AsideRegex();

    [GeneratedRegex(@"\borar|\bapertur", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OpeningRegex();

    [GeneratedRegex(@"\b\d{1,2}\s*[:.,]\s*[0-5]\d\b|\bore\s+\d{1,2}\b|\bdalle\s+(?:ore\s+)?\d{1,2}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HoursRegex();

    [GeneratedRegex(@"luned|marted|mercoled|gioved|venerd|sabato|\b(?:lun|mar|mer|gio|ven|sab)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DayRegex();

    [GeneratedRegex(@"\b(?:via|viale|piazza|piazzale|corso|strada|str\.|contrada|c\.da|localit[àa]|loc\.|frazione|zona\s+(?:industriale|artigianale|p\.?i\.?p))\s", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AddressRegex();

    [GeneratedRegex(@"(?:ogni|tutti\s+i|primo|secondo|terzo|quarto|ultimo|1°|2°|3°|4°)\s+(?:e\s+\S+\s+)?(?:luned|marted|mercoled|gioved|venerd|sabat)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EveryRegex();

    [GeneratedRegex(@"(?<!aggiornamento\s*:?\s*)\bdata(?:\s+(?:di\s+)?pubblicazione)?\s*:?\s*(?:\p{L}+,?\s+)?\d{1,2}(?:\s*[/.-]\s*\d{1,2}\s*[/.-]\s*|\s+\p{L}{3,10}\s+)(?<year>20\d\d)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PublishedRegex();

    [GeneratedRegex(@"\b\d{1,2}(?:[/.-]\d{1,2}[/.-]|\s+(?:gen|feb|mar|apr|mag|giu|lug|ago|set|ott|nov|dic)\p{L}*\s+)(?<year>20\d\d)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DateRegex();

    [GeneratedRegex(@"<h1\b[^>]*>(.*?)</h1>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex TitleRegex();

    [GeneratedRegex(@"<(script|style|nav|footer|header)\b.*?</\1>|<!--.*?-->", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex FrameRegex();

    [GeneratedRegex(@"<(script|style|nav|footer)\b.*?</\1>|<!--.*?-->", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex InnerFrameRegex();

    [GeneratedRegex(@"[?&]page=", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PagedRegex();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex SpaceRegex();
}
