using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ItalianOpenData.Survey;
using ItalianOpenData.Web;

namespace ItalianOpenData.Services;

/// <summary>Where the waste calendar of a municipality is, by its own site.</summary>
/// <param name="Year">Null when neither the link nor the title of the page says it.</param>
/// <param name="Items">How many calendars of that year are in the page: a town can have one for each zone.</param>
/// <param name="Failure">Nothing was found, and a page that spoke of the calendar did not open.</param>
/// <param name="Requests">How many addresses were asked for, the home page aside.</param>
public sealed record WasteCalendarFinding(ServiceOutcome Outcome, Uri? Url, int? Year, int? Items, WebPage? Failure, int Requests);

/// <summary>
/// Looks for the waste calendar (B03) on the site of a municipality: it has no fixed place, and can be a page, a news item or a file. It asks the
/// site first for the addresses it lists for programs (its map, or the search of WordPress), then follows only the links that speak of waste.
/// Calendars are never downloaded: what is kept is the address and the year.
/// </summary>
public sealed partial class WasteCalendarSearch(PoliteFetcher web)
{
    private const int MaxRequests = 10;
    private const int MaxMaps = 6;
    private const int MaxDepth = 4;

    /// <summary>Of the pages of somebody else (the operator) a municipality leads to.</summary>
    private const int MaxOutside = 2;

    private const int Sure = 100;
    private const int AboutWaste = 60;

    /// <param name="Page">The page the link is in; for a page that is itself the calendar, the page.</param>
    private sealed record Hit(Uri Url, Uri Page, int? Year, bool Sure, ServiceOutcome Holds, int Zones = 0);

    private sealed record Lead(Uri Url, int Depth, string Text, int Score);

    /// <param name="year">The current year: a calendar of this year, or of the next one, ends the search.</param>
    public async Task<WasteCalendarFinding> FindAsync(WebPage home, int year, CancellationToken cancellationToken)
    {
        var site = home.FinalUrl!;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Key(site) };
        var leads = new PriorityQueue<Lead, int>();
        var hits = new Dictionary<string, Hit>(StringComparer.OrdinalIgnoreCase);
        var (requests, outside, failure) = (0, 0, (WebPage?)null);

        ReadLinks(home.Html!, site, 0, "");
        var pages = 0;
        foreach (var (url, title) in await MapAsync())
        {
            var words = $"{title} {LastPart(url)}";
            if (!MayBe(url, words) || WasteCalendarWords.Notice().IsMatch(words) || !WasteCalendarWords.Waste().IsMatch(words) || !seen.Add(Key(url)))
            {
                continue;
            }

            if (WasteCalendarWords.Calendar().IsMatch(words))
            {
                Add(new Lead(url, 1, words, Sure), 98 + Recent(WasteCalendarWords.Year($"{words} {url.AbsolutePath.Replace('/', ' ')}", year + 1)));
            }
            else if (WasteCalendarWords.Page().IsMatch(words) && pages++ < 4)
            {
                Add(new Lead(url, 1, words, AboutWaste), 55);
            }
        }

        while (requests < MaxRequests && !hits.Values.Any(h => h is { Sure: true, Holds: ServiceOutcome.Found } && h.Year >= year) && leads.TryDequeue(out var lead, out _))
        {
            var own = IsOwn(lead.Url);
            if (!own && outside++ >= MaxOutside)
            {
                continue;
            }

            var page = await web.GetAsync(lead.Url, cancellationToken);
            requests++;
            if (page.IsFile)
            {
                Keep(lead.Url, lead.Url, lead.Text, ServiceOutcome.Found);
                continue;
            }

            if (!page.Ok || page.Html is null)
            {
                failure ??= lead.Score == Sure && !page.RobotsBlocked ? page : null;
                continue;
            }

            // Municipium has a page for them on every site, with a link to the calendar of each zone; without any, the service is switched off.
            if (ZoneListRegex().IsMatch(page.FinalUrl!.AbsolutePath))
            {
                if (HtmlLinks.Anchors(page.Html, page.FinalUrl).Select(l => l.Url.AbsolutePath).Where(p => ZoneRegex().IsMatch(p)).Distinct(StringComparer.Ordinal).Count() is > 0 and var zones)
                {
                    hits.TryAdd(Key(page.FinalUrl), new Hit(page.FinalUrl, page.FinalUrl, null, true, ServiceOutcome.Found, zones));
                }

                continue;
            }

            // A page that is itself the calendar: its title says so.
            var written = TitleRegex().Match(page.Html) is { Success: true } h1 ? Plain(h1.Groups[1].Value) : "";
            var title = WasteCalendarWords.Calendar().IsMatch(written) ? written : lead.Text;
            if (WasteCalendarWords.Calendar().IsMatch(title) && WasteCalendarWords.Waste().IsMatch($"{title} {lead.Text}") && !WasteCalendarWords.Notice().IsMatch(written))
            {
                Keep(page.FinalUrl!, page.FinalUrl!, title, Holds(page.Html, page.FinalUrl!));
            }

            ReadLinks(page.Html, page.FinalUrl!, lead.Depth + 1, title);
        }

        return Best();

        bool IsOwn(Uri url) => HtmlLinks.SameSite(url.Host, site.Host);

        void Add(Lead lead, int priority) => leads.Enqueue(lead, -priority);

        int Recent(int? of) => of is not { } y ? 0 : y > year ? 10 : y == year ? 8 : -2 * (year - y);

        void ReadLinks(string html, Uri page, int depth, string title)
        {
            var aboutWaste = WasteCalendarWords.Waste().IsMatch(title);
            foreach (var link in HtmlLinks.Anchors(html, page))
            {
                var words = $"{Plain(link.Text)} {Uri.UnescapeDataString(link.Url.AbsolutePath).Replace('-', ' ').Replace('_', ' ').Replace('/', ' ')}";
                if (!MayBe(link.Url, words) || WasteCalendarWords.Common().IsMatch(link.Url.Host) || ZoneRegex().IsMatch(link.Url.AbsolutePath))
                {
                    continue;
                }

                var waste = WasteCalendarWords.Waste().IsMatch(words);
                var calendar = WasteCalendarWords.Calendar().IsMatch(words) && (waste || aboutWaste);
                var notice = WasteCalendarWords.Notice().IsMatch(words);
                if (IsFile(link.Url))
                {
                    if (!notice && (calendar || (aboutWaste && WasteCalendarWords.Year(words, year + 1) is not null && WasteCalendarWords.Collection().IsMatch(words))))
                    {
                        Keep(link.Url, page, Plain(link.Text), ServiceOutcome.Found);
                    }

                    continue;
                }

                var score = notice ? 0 : calendar ? Sure : waste ? AboutWaste : 0;
                if (score == 0 && depth == 0 && IsOwn(link.Url) && WasteCalendarWords.Topic().IsMatch(Plain(link.Text)))
                {
                    score = 10;
                }

                if (score > 0 && depth < MaxDepth && seen.Add(Key(link.Url)))
                {
                    Add(new Lead(link.Url, depth, Plain(link.Text), score), score - (depth * 3) - (IsOwn(link.Url) ? 0 : 5) + Recent(WasteCalendarWords.Year(words, year + 1)));
                }
            }
        }

        void Keep(Uri url, Uri page, string text, ServiceOutcome holds)
        {
            var words = $"{text} {LastPart(url)}";
            hits.TryAdd(Key(url), new Hit(url, page, WasteCalendarWords.Year(words, year + 1), WasteCalendarWords.Calendar().IsMatch(words), holds));
        }

        // The newest, but rather one that does not say its year than one that is over; the page, rather than one of its files, when it has several.
        WasteCalendarFinding Best()
        {
            var good = hits.Values.Where(h => h is { Sure: true, Holds: ServiceOutcome.Found }).ToList();
            var of = good.Select(h => h.Year).Max() is { } newest && (newest >= year || good.TrueForAll(h => h.Year is not null)) ? newest : (int?)null;
            if (good.FirstOrDefault(h => h.Year == of) is not { } best)
            {
                return hits.Values.Where(h => h.Holds != ServiceOutcome.Found).OrderByDescending(h => h.Holds).FirstOrDefault() is { } bare ? new WasteCalendarFinding(bare.Holds, bare.Url, null, bare.Holds == ServiceOutcome.Empty ? 0 : null, null, requests)
                    : new WasteCalendarFinding(ServiceOutcome.NoLink, null, null, null, failure, requests);
            }

            var page = good.Find(h => h.Year == of && h.Url == h.Page);
            var files = good.Count(h => h.Year == of && h.Url != h.Page && h.Page == (page ?? best).Page);
            return new WasteCalendarFinding(ServiceOutcome.Found, page?.Url ?? (files > 1 ? best.Page : best.Url), of, Math.Max(Math.Max(files, page?.Zones ?? 0), 1), null, requests);
        }

        // The addresses the site itself lists for programs: the search of WordPress, or its map.
        async Task<List<(Uri Url, string Title)>> MapAsync()
        {
            var found = new List<(Uri, string)>();
            if (home.Html!.Contains("/wp-content/", StringComparison.Ordinal))
            {
                var answers = true;
                foreach (var words in new[] { "calendario raccolta", "calendario rifiuti" })
                {
                    var answer = await web.DownloadAsync(new Uri(site, "/wp-json/wp/v2/search?per_page=50&search=" + Uri.EscapeDataString(words)), 5 << 20, cancellationToken);
                    requests++;
                    answers = answer.Ok && Results(answer.Content!, found);
                    if (!answers)
                    {
                        break; // it can be closed to who is not logged in: then only the map is asked for
                    }
                }

                if (answers)
                {
                    return found;
                }
            }

            var named = SitemapRegex().Match(home.Robots?.Text ?? "");
            var maps = new Queue<Uri>([named.Success && Uri.TryCreate(named.Groups[1].Value, UriKind.Absolute, out var given) && IsOwn(given) ? given : new Uri(site, "/sitemap.xml")]);
            for (var i = 0; i < MaxMaps && maps.TryDequeue(out var map); i++)
            {
                var answer = await web.DownloadAsync(map, 10 << 20, cancellationToken);
                requests++;
                var xml = answer.Ok ? Encoding.UTF8.GetString(answer.Content!) : "";
                var places = PlaceRegex().Matches(xml).Select(m => Uri.TryCreate(WebUtility.HtmlDecode(m.Groups[1].Value), UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? u : null).OfType<Uri>().Where(IsOwn);
                if (xml.Contains("<sitemapindex", StringComparison.Ordinal))
                {
                    foreach (var child in places.Where(u => WasteCalendarWords.Map().IsMatch(u.PathAndQuery)))
                    {
                        maps.Enqueue(child);
                    }
                }
                else
                {
                    found.AddRange(places.Select(u => (u, "")));
                }
            }

            return found;
        }

        bool Results(byte[] answer, List<(Uri, string)> found)
        {
            try
            {
                using var list = JsonDocument.Parse(answer);
                if (list.RootElement.ValueKind != JsonValueKind.Array)
                {
                    return false;
                }

                foreach (var item in list.RootElement.EnumerateArray())
                {
                    if (item.TryGetProperty("url", out var u) && Uri.TryCreate(u.GetString(), UriKind.Absolute, out var url) && IsOwn(url))
                    {
                        found.Add((url, item.TryGetProperty("title", out var t) ? Plain(t.GetString() ?? "") : ""));
                    }
                }

                return true;
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
                return false;
            }
        }
    }

    private static bool MayBe(Uri url, string words) =>
        !WasteCalendarWords.Never().IsMatch(url.AbsoluteUri) && !WasteCalendarWords.Person().IsMatch(words) && !WasteCalendarWords.OtherLanguage().IsMatch(url.AbsolutePath);

    private static bool IsFile(Uri url) => WasteCalendarWords.File().IsMatch(Uri.UnescapeDataString(url.AbsolutePath));

    /// <summary>
    /// Whether there is something under the title: a file, a picture, the days, a link to who has it or to those of each zone. A page without
    /// any is empty when its own title is the calendar; otherwise it can be one that JavaScript fills.
    /// </summary>
    internal static ServiceOutcome Holds(string html, Uri page)
    {
        var body = FrameRegex().Replace(html, " ");
        var titles = TitleRegex().Matches(body);
        var named = titles.FirstOrDefault(m => WasteCalendarWords.Calendar().IsMatch(Plain(m.Groups[1].Value)));
        if ((named ?? titles.FirstOrDefault()) is { } title)
        {
            body = body[title.Index..]; // the dialog of the cookies can have a title of its own
        }

        var under = page.AbsolutePath.TrimEnd('/') + "/";
        return HtmlLinks.Anchors(body, page).Any(l => IsFile(l.Url) || (l.Url.Host == page.Host && l.Url.AbsolutePath.Length > under.Length && l.Url.AbsolutePath.StartsWith(under, StringComparison.OrdinalIgnoreCase) && WasteCalendarWords.Calendar().IsMatch($"{l.Text} {LastPart(l.Url)}")) || (!HtmlLinks.SameSite(l.Url.Host, page.Host) && WasteCalendarWords.Waste().IsMatch($"{l.Text} {l.Url.AbsoluteUri}") && !WasteCalendarWords.Common().IsMatch(l.Url.Host)))
            || DaysRegex().Matches(Plain(body)).Select(m => m.Value.ToLowerInvariant()).Distinct(StringComparer.Ordinal).Count() >= 3
            || ImageRegex().IsMatch(body)
            ? ServiceOutcome.Found : named is null ? ServiceOutcome.Unclear : ServiceOutcome.Empty;
    }

    private static string LastPart(Uri url) => Uri.UnescapeDataString(url.AbsolutePath.TrimEnd('/').Split('/')[^1]).Replace('-', ' ').Replace('_', ' ');

    private static string Plain(string html) => SpaceRegex().Replace(HtmlLinks.VisibleText(html), " ").Trim();

    private static string Key(Uri url) => (url.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? url.Host[4..] : url.Host) + url.PathAndQuery.TrimEnd('/');

    [GeneratedRegex(@"<h1\b[^>]*>(.*?)</h1>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex TitleRegex();

    [GeneratedRegex(@"/garbage-calendars/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ZoneListRegex();

    [GeneratedRegex(@"/garbage-calendar/\d+/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ZoneRegex();

    [GeneratedRegex(@"<(script|style|nav|footer|header)\b.*?</\1>|<!--.*?-->", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex FrameRegex();

    [GeneratedRegex(@"luned|marted|mercoled|gioved|venerd|sabato", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DaysRegex();

    [GeneratedRegex("""<img\b[^>]*src="[^"]*(?:upload|allegat|files|media|calendar)[^"]*\.(?:jpe?g|png|webp)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ImageRegex();

    [GeneratedRegex(@"^\s*sitemap\s*:\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex SitemapRegex();

    [GeneratedRegex(@"<loc>\s*(?:<!\[CDATA\[)?\s*(.*?)\s*(?:\]\]>)?\s*</loc>", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex PlaceRegex();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex SpaceRegex();
}
