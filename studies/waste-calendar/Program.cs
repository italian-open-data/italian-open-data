// Study: where is the waste calendar of a municipality? From the home page, following only links that speak of it; files are never downloaded.
// usage: waste sample.json out.json [max pages per municipality]
using System.Net;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using ItalianOpenData.Survey;
using ItalianOpenData.Web;

var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
var towns = JsonSerializer.Deserialize<List<Town>>(File.ReadAllText(args[0]), json)!;
var maxPages = args.Length > 2 ? int.Parse(args[2]) : 10;
var delay = Environment.GetEnvironmentVariable("STUDY_DELAY") is { } s ? double.Parse(s) : 2;
ThreadPool.SetMinThreads(64, 64);
using var handler = new SocketsHttpHandler { AllowAutoRedirect = true, MaxAutomaticRedirections = 8, AutomaticDecompression = DecompressionMethods.All, ConnectTimeout = TimeSpan.FromSeconds(15) };
using HttpMessageHandler chain = Environment.GetEnvironmentVariable("STUDY_CACHE") is { } dir ? new Remember(dir) { InnerHandler = handler } : handler;
using var client = new HttpClient(chain) { Timeout = Timeout.InfiniteTimeSpan };
var providers = new Providers(new ProviderOptions { Resolve = Providers.ResolveAsync });
var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "italian-open-data-bot/0.1 (+https://github.com/italian-open-data/italian-open-data)", DelayPerHost = TimeSpan.FromSeconds(delay) }, providers);
var gate = new object();
var done = new List<Result>();
await LaneQueue.RunAsync(towns, t => providers.LanesAsync(new Uri(t.Website)), 12, async t =>
{
    var r = await Look(t);
    lock (gate)
    {
        done.Add(r);
        File.WriteAllText(args[1], JsonSerializer.Serialize(done.OrderBy(x => x.Istat), json));
        Console.WriteLine($"{done.Count}/{towns.Count} {r.Istat} {r.Name}: {(r.Problem ?? (r.Best is { } b ? $"{b.Where} {b.Kind} {b.Year} {b.Inside}" : "nothing"))} ({r.Pages} pages)");
    }
    return 0;
});
return 0;

async Task<Result> Look(Town t)
{
    var r = new Result { Istat = t.Istat, Name = t.Name, Region = t.Region, Size = t.Size, Platform = t.Platform };
    var home = await web.GetAsync(new Uri(t.Website), CancellationToken.None);
    r.Pages = 1;
    if (!home.Ok || home.Html is null) { r.Problem = home.RobotsBlocked ? "robots.txt" : home.Problem ?? "no page"; return r; }
    if (home.Html.Contains("__data", StringComparison.Ordinal) && home.Html.Contains("volto", StringComparison.OrdinalIgnoreCase)) { r.Problem = "volto: left to the workflow"; return r; }
    var site = Site(home.FinalUrl!.Host);
    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Key(home.FinalUrl) };
    var queue = new PriorityQueue<(Uri Url, int Depth, bool Outside, string Text), int>();
    var hits = new Dictionary<string, Hit>(StringComparer.OrdinalIgnoreCase);
    var outsidePages = 0;
    var onHome = HtmlLinks.Anchors(home.Html, home.FinalUrl).Where(l => !Words.Waste().IsMatch(l.Text)).Select(l => Site(l.Url.Host)).ToHashSet();
    Read(home.Html, home.FinalUrl, 0, false, "");
    var calendars = new List<(Uri Url, string Words)>();
    var pagesOfMap = 0;
    foreach (var (url, text) in await MapAsync(home))
    {
        var words = text + " " + Slug(url);
        if (Words.Never().IsMatch(url.AbsoluteUri) || Words.Notice().IsMatch(words) || OtherLanguage(url)) { continue; }
        if (Words.Calendar().IsMatch(words) && !Words.Waste().IsMatch(words)) { calendars.Add((url, words)); continue; }
        if (!Words.Waste().IsMatch(words) || !seen.Add(Key(url))) { continue; }
        if (!Words.Calendar().IsMatch(words)) { if (Words.Page().IsMatch(words) && pagesOfMap++ < 4) { queue.Enqueue((url, 1, false, words), -55); } continue; }
        r.InMap++;
        queue.Enqueue((url, 1, false, words), -(98 + Recent(Words.Year(words) ?? Words.Year(url.AbsolutePath.Replace('/', ' ')))));
    }
    // The search for "waste" starts from what speaks of it; a page of services or of the environment only when nothing does.
    while (r.Pages < maxPages && queue.TryDequeue(out var next, out _))
    {
        if (next.Outside && ++outsidePages > 2) { continue; }
        if (hits.Values.Any(h => h.Score >= 100 && h.Year > DateTime.UtcNow.Year)) { break; }
        var page = await web.GetAsync(next.Url, CancellationToken.None);
        r.Pages++;
        if (page.IsFile) { Keep(next.Url, next.Text, next.Outside, page.FileFormat!); continue; }
        if (!page.Ok || page.Html is null) { r.Failed.Add($"{Site(next.Url.Host)}: {(page.RobotsBlocked ? "robots.txt" : page.Problem)}"); continue; }
        var outside = Site(page.FinalUrl!.Host) != site;
        // A page that is itself the calendar: its title says so.
        var title = Regex.Match(page.Html, @"<h1\b[^>]*>(.*?)</h1>", RegexOptions.IgnoreCase | RegexOptions.Singleline) is { Success: true } h1 ? Plain(h1.Groups[1].Value) : next.Text;
        if (!Words.Calendar().IsMatch(title)) { title = next.Text; }
        if (Words.Calendar().IsMatch(title) && (Words.Waste().IsMatch(title) || Words.Waste().IsMatch(next.Text))) { Keep(page.FinalUrl, title, outside, "HTML", Inside(page.Html, page.FinalUrl)); }
        Read(page.Html, page.FinalUrl, next.Depth + 1, outside, title);
    }

    // "Calendario Ecolan 2025": it names the operator, not the waste.
    var operators = r.Operators.Select(o => o.Split('.')[0]).Where(o => o.Length > 3).ToList();
    foreach (var (url, words) in calendars.Where(c => operators.Any(o => c.Words.Replace(" ", "").Contains(o.Replace("-", "").Replace("spa", ""), StringComparison.OrdinalIgnoreCase))).OrderByDescending(c => Words.Year(c.Words) ?? 0).Take(1))
    {
        var page = await web.GetAsync(url, CancellationToken.None);
        r.Pages++;
        if (page.Ok && page.Html is not null) { Keep(url, words, false, page.FileFormat ?? "HTML", page.IsFile ? null : Inside(page.Html, url)); }
    }

    r.Hits = hits.Values.OrderByDescending(h => h.Score).ThenByDescending(h => h.Year ?? 0).ThenBy(h => h.Where == "own" ? 0 : 1).Take(12).ToList();
    r.Count = hits.Count;
    r.Best = r.Hits.Where(h => h.Score >= 100 && h.Inside != "empty").OrderByDescending(h => h.Year ?? 0).FirstOrDefault();
    r.EmptyPage = r.Best is null && r.Hits.Any(h => h.Inside == "empty");
    return r;

    void Read(string html, Uri url, int depth, bool outside, string pageTitle)
    {
        var aboutWaste = Words.Waste().IsMatch(pageTitle);
        foreach (var link in HtmlLinks.Anchors(html, url))
        {
            var text = Plain(link.Text);
            var name = Uri.UnescapeDataString(link.Url.AbsolutePath);
            var both = text + " " + name.Replace('-', ' ').Replace('_', ' ').Replace('/', ' ');
            if (Words.Never().IsMatch(link.Url.AbsoluteUri) || Words.Person().IsMatch(both)) { continue; }
            var linkOutside = Site(link.Url.Host) != site;
            var waste = Words.Waste().IsMatch(both);
            var calendar = Words.Calendar().IsMatch(both);
            var format = FileOf(link.Url);
            if (OtherLanguage(link.Url)) { continue; }
            if (linkOutside && format is null && (waste || aboutWaste) && Words.App().IsMatch(link.Url.Host)) { r.Apps.Add(Site(link.Url.Host)); continue; }
            if (linkOutside && format is null && (waste || (aboutWaste && text.Length > 2 && !onHome.Contains(Site(link.Url.Host)))) && !Words.Common().IsMatch(link.Url.Host)) { r.Operators.Add(Site(link.Url.Host)); }
            if (format is not null)
            {
                if (!Words.Notice().IsMatch(both) && ((calendar && (waste || aboutWaste)) || (aboutWaste && Words.Year(both) is not null && Words.Collection().IsMatch(both)))) { Keep(link.Url, text, linkOutside, format); }
                continue;
            }
            if (Words.Common().IsMatch(link.Url.Host) || !seen.Add(Key(link.Url)) || depth >= 4) { continue; }
            var score = calendar && (waste || aboutWaste) && !Words.Notice().IsMatch(both) ? 100 : waste && !Words.Notice().IsMatch(both) ? 60 : depth == 0 && !linkOutside && Words.Topic().IsMatch(text) ? 10 : 0;
            if (score == 0 || (linkOutside && score < 60)) { continue; }
            queue.Enqueue((link.Url, depth, linkOutside, text), -(score - (depth * 3) - (linkOutside ? 5 : 0) + Recent(Words.Year(both))));
        }
    }

    void Keep(Uri url, string text, bool outside, string format, string? inside = null)
    {
        var words = text + " " + Uri.UnescapeDataString(url.AbsolutePath[(url.AbsolutePath.TrimEnd('/').LastIndexOf('/') + 1)..]);
        var hit = new Hit(url.AbsoluteUri, text.Length > 140 ? text[..140] : text, outside ? "outside" : "own", format, Words.Year(words), Words.Calendar().IsMatch(words.Replace('_', ' ').Replace('-', ' ')) ? 100 : 70, inside);
        hits.TryAdd(Key(url), hit);
    }

    // The addresses the site itself lists for programs: its sitemap, or WordPress's public search. At most 6 requests.
    async Task<List<(Uri Url, string Text)>> MapAsync(WebPage page)
    {
        var found = new List<(Uri, string)>();
        if (page.Html!.Contains("/wp-content/", StringComparison.Ordinal))
        {
            foreach (var words in new[] { "calendario raccolta", "calendario rifiuti" })
            {
                var answer = await web.DownloadAsync(new Uri(page.FinalUrl!, "/wp-json/wp/v2/search?per_page=50&search=" + Uri.EscapeDataString(words)), 5 << 20, CancellationToken.None);
                r.Pages++;
                if (!answer.Ok) { r.Map = "wordpress: " + (answer.RobotsBlocked ? "robots.txt" : answer.Problem); break; }
                r.Map = "wordpress";
                try
                {
                    using var list = JsonDocument.Parse(answer.Content!);
                    foreach (var x in list.RootElement.EnumerateArray())
                    {
                        if (Uri.TryCreate(x.GetProperty("url").GetString(), UriKind.Absolute, out var u)) { found.Add((u, Plain(x.GetProperty("title").GetString() ?? ""))); }
                    }
                }
                catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException) { r.Map = "wordpress: not a list"; }
            }
            if (r.Map == "wordpress") { return found; }
        }

        var named = Regex.Match(page.Robots?.Text ?? "", @"^\s*sitemap\s*:\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
        var first = named.Success && Uri.TryCreate(named.Groups[1].Value, UriKind.Absolute, out var n) && HtmlLinks.SameSite(n.Host, page.FinalUrl!.Host) ? n : new Uri(page.FinalUrl!, "/sitemap.xml");
        var maps = new Queue<Uri>([first]);
        for (var i = 0; i < 6 && maps.TryDequeue(out var map); i++)
        {
            var answer = await web.DownloadAsync(map, 10 << 20, CancellationToken.None);
            r.Pages++;
            var xml = answer.Ok ? System.Text.Encoding.UTF8.GetString(answer.Content!) : "";
            var places = Regex.Matches(xml, @"<loc>\s*(?:<!\[CDATA\[)?\s*(.*?)\s*(?:\]\]>)?\s*</loc>", RegexOptions.Singleline).Select(m => WebUtility.HtmlDecode(m.Groups[1].Value))
                .Where(x => Uri.IsWellFormedUriString(x, UriKind.Absolute)).Select(x => new Uri(x)).ToList();
            if (i == 0) { r.Map = !answer.Ok ? "sitemap: " + (answer.RobotsBlocked ? "robots.txt" : answer.Problem) : places.Count == 0 ? "sitemap: none" : "sitemap"; }
            if (xml.Contains("<sitemapindex", StringComparison.Ordinal))
            {
                foreach (var child in places.Where(x => HtmlLinks.SameSite(x.Host, page.FinalUrl!.Host) && Words.Map().IsMatch(x.PathAndQuery))) { maps.Enqueue(child); }
            }
            else { found.AddRange(places.Select(x => (x, ""))); r.Listed += places.Count; }
        }
        return found;
    }
}

static int Recent(int? year) => year is { } y ? y > DateTime.UtcNow.Year ? 10 : y == DateTime.UtcNow.Year ? 8 : -(2 * (DateTime.UtcNow.Year - y)) : 0;
static string Slug(Uri u) => Uri.UnescapeDataString(u.AbsolutePath[(u.AbsolutePath.TrimEnd('/').LastIndexOf('/') + 1)..]).Replace('-', ' ').Replace('_', ' ');
static bool OtherLanguage(Uri u) => Regex.IsMatch(u.AbsolutePath, @"^/(?:de-de|en-us|en-gb|fr-fr|es-es|en|de|fr|es|sl)(?:/|$)");
static string? FileOf(Uri u) =>
    Words.File().Match(Uri.UnescapeDataString(u.AbsolutePath)) is { Success: true } f ? f.Groups[1].Value.ToUpperInvariant()
    : Regex.IsMatch(u.AbsolutePath, @"/download/[^/]+-\d+-\d+-\d+-[0-9a-f]{32}$") ? "FILE" : null; // ComWeb

// What the page of a calendar holds: files, the days of the week written in it, a link to the operator; or nothing.
static string Inside(string html, Uri url)
{
    var body = Regex.Replace(html, @"<(script|style|nav|footer|header)\b.*?</\1>|<!--.*?-->", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
    var titles = Regex.Matches(body, @"<h1\b[^>]*>(.*?)</h1>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
    if ((titles.FirstOrDefault(m => Words.Calendar().IsMatch(Plain(m.Groups[1].Value))) ?? titles.FirstOrDefault()) is { } h1) { body = body[h1.Index..]; }
    var links = HtmlLinks.Anchors(body, url);
    var files = links.Select(l => FileOf(l.Url)).OfType<string>().Distinct().Order().ToList();
    var days = Regex.Matches(Plain(body), "luned|marted|mercoled|gioved|venerd|sabato", RegexOptions.IgnoreCase).Select(m => m.Value.ToLowerInvariant()).Distinct().Count();
    var elsewhere = links.Where(l => l.Url.Host.Length > 0 && !HtmlLinks.SameSite(l.Url.Host, url.Host) && Words.Waste().IsMatch(l.Text + " " + l.Url.AbsoluteUri) && !Words.Common().IsMatch(l.Url.Host)).Any();
    return files.Count > 0 ? "files " + string.Join('+', files) : days >= 3 ? "days in the text" : Regex.IsMatch(body, @"<img\b[^>]*src=""[^""]*(?:upload|allegat|files|media|calendar)[^""]*\.(?:jpe?g|png|webp)", RegexOptions.IgnoreCase) ? "image" : elsewhere ? "link elsewhere" : "empty";
}

static string Plain(string html) => Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " ")), @"\s+", " ").Trim();
static string Key(Uri u) => u.Host.Replace("www.", "") + u.PathAndQuery.TrimEnd('/');
static string Site(string host)
{
    var p = host.ToLowerInvariant().Split('.');
    if (host.EndsWith("municipiumapp.it", StringComparison.OrdinalIgnoreCase)) { return "own-files"; } // the files of the municipality's own site
    var n = p.Length >= 3 && p[^2].Length == 2 && p[^1] == "it" ? (p.Length >= 4 && p[^4] == "comune" ? 4 : 3) : 2;
    return string.Join('.', p.TakeLast(n));
}

// Pages already read are kept in a directory outside the repository while the rules are being refined: no site is asked twice.
internal sealed class Remember(string dir) : DelegatingHandler
{
    private sealed record Meta(int Status, string Url, string? Type);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = Path.Combine(dir, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(request.RequestUri!.AbsoluteUri)))[..32]);
        if (!File.Exists(path + ".json"))
        {
            var live = await base.SendAsync(request, cancellationToken);
            var type = live.Content.Headers.ContentType?.ToString();
            if (type is not null && !Regex.IsMatch(type, "^text/|xml|json", RegexOptions.IgnoreCase) || (int)live.StatusCode is 429 or >= 500) { return live; }
            var bytes = await live.Content.ReadAsByteArrayAsync(cancellationToken);
            await File.WriteAllBytesAsync(path, bytes, cancellationToken);
            await File.WriteAllTextAsync(path + ".json", JsonSerializer.Serialize(new Meta((int)live.StatusCode, live.RequestMessage!.RequestUri!.AbsoluteUri, type)), cancellationToken);
            live.Dispose();
        }

        var meta = JsonSerializer.Deserialize<Meta>(await File.ReadAllTextAsync(path + ".json", cancellationToken))!;
        var content = new ByteArrayContent(await File.ReadAllBytesAsync(path, cancellationToken));
        if (meta.Type is not null) { content.Headers.TryAddWithoutValidation("Content-Type", meta.Type); }
        return new HttpResponseMessage((HttpStatusCode)meta.Status) { Content = content, RequestMessage = new HttpRequestMessage(request.Method, meta.Url) };
    }
}

internal static partial class Words
{
    [GeneratedRegex(@"rifiut|differenziat|(?:calendari\w*|giorni)\s+(?:di\s+|della\s+|e\s+orari\s+)?raccolta|raccolta\s+(?:dei\s+)?(?:porta|domiciliare|rsu|umido|carta|plastica|vetro)|porta\s+a\s+porta|igiene\s+urbana|nettezza|eco.?calendari|abfall|müll|\brsu\b", RegexOptions.IgnoreCase)] public static partial Regex Waste();
    [GeneratedRegex(@"calendari|eco.?calendari|giorni\s+(?:di|e\s+orari\s+(?:di|della))\s+raccolta|kalender", RegexOptions.IgnoreCase)] public static partial Regex Calendar();
    [GeneratedRegex(@"raccolt|calendar|zona|utenz|opuscol|depliant", RegexOptions.IgnoreCase)] public static partial Regex Collection();
    [GeneratedRegex(@"^(?:servizi|tutti i servizi|ambiente|ambiente e territorio|tutela ambientale|ecologia|vivere .*|aree tematiche)$", RegexOptions.IgnoreCase)] public static partial Regex Topic();
    // Not the calendar: a change for a holiday, the delivery of the bags, the cleaning of the streets, the tax, a photo contest.
    [GeneratedRegex(@"variazion|modific|sospen|festiv|nataliz|consegn|distribuzion|spazza|lavaggio|ingombrant|\btari\b|scadenz|tribut|foto|sangue|funghi|firme|\boli[oi]\b|\braee\b|percentual|differita|sciopero", RegexOptions.IgnoreCase)] public static partial Regex Notice();
    [GeneratedRegex(@"^\W*(?:\S+\s+){0,2}(?:raccolta (?:differenziata|rifiuti|dei rifiuti|porta a porta)|gestione (?:dei )?rifiuti|trasparenza (?:gestione |servizio )?rifiuti|rifiuti|servizio (?:di )?raccolta)", RegexOptions.IgnoreCase)] public static partial Regex Page();
    [GeneratedRegex(@"page|pagin|post-|posts-post|notizi|news|avvis|novit|comunicat|document|servizi|contenuti|articol", RegexOptions.IgnoreCase)] public static partial Regex Map();
    [GeneratedRegex(@"\.(pdf|docx?|xlsx?|ods|csv|ics|jpe?g|png|zip)$", RegexOptions.IgnoreCase)] public static partial Regex File();
    [GeneratedRegex(@"albo.?pretorio|/albo|csv-download|/batch|/login|/wp-admin|logout|/feed/?$|appalt|bandi|gara|delibera|determin", RegexOptions.IgnoreCase)] public static partial Regex Never();
    [GeneratedRegex(@"\bsig\b|\bdott|curricul|graduatori", RegexOptions.IgnoreCase)] public static partial Regex Person();
    [GeneratedRegex(@"junker|riciclario|play\.google|apps\.apple|itunes\.apple|municipium|dizionariorifiuti|differenziapp", RegexOptions.IgnoreCase)] public static partial Regex App();
    [GeneratedRegex(@"facebook|twitter|(?:^|\.)x\.com|instagram|youtube|youtu\.be|whatsapp|t\.me|telegram|linkedin|google\.|goo\.gl|pagopa|agid\.gov|form\.|pinterest|normattiva|arera\.it", RegexOptions.IgnoreCase)] public static partial Regex Common();
    [GeneratedRegex(@"(?<!\d)20([12]\d)(?!\d)")] private static partial Regex Years();
    public static int? Year(string s) => Years().Matches(Regex.Replace(s, @"\b\d{1,2}[./-]\d{1,2}[./-]20\d\d\b", " ")).Select(m => 2000 + int.Parse(m.Groups[1].Value)).Where(y => y <= DateTime.UtcNow.Year + 1).Cast<int?>().Max();
}

internal sealed record Town(string Istat, string Name, string Size, string Region, string Website, string? Platform);
internal sealed record Hit(string Url, string Text, string Where, string Kind, int? Year, int Score, string? Inside);
internal sealed class Result
{
    public required string Istat { get; init; }
    public required string Name { get; init; }
    public string? Region { get; init; }
    public string? Size { get; init; }
    public string? Platform { get; init; }
    public string? Problem { get; set; }
    public int Pages { get; set; }
    public string? Map { get; set; }
    public int Listed { get; set; }
    public int InMap { get; set; }
    public bool EmptyPage { get; set; }
    public Hit? Best { get; set; }
    public int Count { get; set; }
    public List<Hit> Hits { get; set; } = [];
    public SortedSet<string> Operators { get; } = [];
    public SortedSet<string> Apps { get; } = [];
    public List<string> Failed { get; } = [];
}
