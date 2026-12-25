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
var maxPages = args.Length > 2 ? int.Parse(args[2]) : 8;
var delay = Environment.GetEnvironmentVariable("STUDY_DELAY") is { } s ? double.Parse(s) : 2;
ThreadPool.SetMinThreads(64, 64);
using var handler = new SocketsHttpHandler { AllowAutoRedirect = true, MaxAutomaticRedirections = 8, AutomaticDecompression = DecompressionMethods.All, ConnectTimeout = TimeSpan.FromSeconds(15) };
using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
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
        Console.WriteLine($"{done.Count}/{towns.Count} {r.Istat} {r.Name}: {(r.Problem ?? (r.Best is { } b ? $"{b.Where} {b.Kind} {b.Year}" : "nothing"))} ({r.Pages} pages)");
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
    Read(home.Html, home.FinalUrl, 0, false, "");
    // The search for "waste" starts from what speaks of it; a page of services or of the environment only when nothing does.
    while (r.Pages < maxPages && queue.TryDequeue(out var next, out _))
    {
        if (next.Outside && ++outsidePages > 2) { continue; }
        if (hits.Values.Any(h => h.Score >= 100 && h.Year >= DateTime.UtcNow.Year)) { break; }
        var page = await web.GetAsync(next.Url, CancellationToken.None);
        r.Pages++;
        if (page.IsFile) { Keep(next.Url, next.Text, next.Outside, page.FileFormat!); continue; }
        if (!page.Ok || page.Html is null) { r.Failed.Add($"{Site(next.Url.Host)}: {(page.RobotsBlocked ? "robots.txt" : page.Problem)}"); continue; }
        var outside = Site(page.FinalUrl!.Host) != site;
        // A page that is itself the calendar: its title says so.
        var title = Regex.Match(page.Html, @"<h1\b[^>]*>(.*?)</h1>", RegexOptions.IgnoreCase | RegexOptions.Singleline) is { Success: true } h1 ? Plain(h1.Groups[1].Value) : next.Text;
        if (Words.Calendar().IsMatch(title) && (Words.Waste().IsMatch(title) || Words.Waste().IsMatch(next.Text))) { Keep(page.FinalUrl, title, outside, "HTML"); }
        Read(page.Html, page.FinalUrl, next.Depth + 1, outside, title);
    }

    r.Hits = hits.Values.OrderByDescending(h => h.Score).ThenByDescending(h => h.Year ?? 0).ThenBy(h => h.Where == "own" ? 0 : 1).Take(12).ToList();
    r.Count = hits.Count;
    r.Best = r.Hits.FirstOrDefault(h => h.Score >= 100);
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
            var format = Words.File().Match(name) is { Success: true } f ? f.Groups[1].Value.ToUpperInvariant() : null;
            if (linkOutside && format is null && (waste || aboutWaste) && Words.App().IsMatch(link.Url.Host)) { r.Apps.Add(Site(link.Url.Host)); continue; }
            if (linkOutside && format is null && (waste || (aboutWaste && text.Length > 2)) && !Words.Common().IsMatch(link.Url.Host)) { r.Operators.Add(Site(link.Url.Host)); }
            if (format is not null)
            {
                if ((calendar && (waste || aboutWaste)) || (aboutWaste && Words.Year(both) is not null && Words.Collection().IsMatch(both))) { Keep(link.Url, text, linkOutside, format); }
                continue;
            }
            if (Words.Common().IsMatch(link.Url.Host) || !seen.Add(Key(link.Url)) || depth >= 4) { continue; }
            var score = calendar && (waste || aboutWaste) ? 100 : waste ? 60 : depth == 0 && !linkOutside && Words.Topic().IsMatch(text) ? 10 : 0;
            if (score == 0 || (linkOutside && score < 60)) { continue; }
            queue.Enqueue((link.Url, depth, linkOutside, text), -(score - (depth * 3) - (linkOutside ? 5 : 0) + (Words.Year(both) is { } y && y >= DateTime.UtcNow.Year ? 8 : 0)));
        }
    }

    void Keep(Uri url, string text, bool outside, string format)
    {
        var words = text + " " + Uri.UnescapeDataString(url.AbsolutePath[(url.AbsolutePath.TrimEnd('/').LastIndexOf('/') + 1)..]);
        var hit = new Hit(url.AbsoluteUri, text.Length > 140 ? text[..140] : text, outside ? "outside" : "own", format, Words.Year(words), Words.Calendar().IsMatch(words.Replace('_', ' ').Replace('-', ' ')) ? 100 : 70);
        hits.TryAdd(Key(url), hit);
    }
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

internal static partial class Words
{
    [GeneratedRegex(@"rifiut|differenziat|raccolta\s+(?:dei\s+)?(?:porta|domiciliare|rsu|umido|carta|plastica|vetro)|porta\s+a\s+porta|igiene\s+urbana|nettezza|eco.?calendari|abfall|müll|\brsu\b", RegexOptions.IgnoreCase)] public static partial Regex Waste();
    [GeneratedRegex(@"calendari|eco.?calendari|giorni\s+(?:di|e\s+orari\s+(?:di|della))\s+raccolta|kalender", RegexOptions.IgnoreCase)] public static partial Regex Calendar();
    [GeneratedRegex(@"raccolt|calendar|zona|utenz|opuscol|depliant", RegexOptions.IgnoreCase)] public static partial Regex Collection();
    [GeneratedRegex(@"^(?:servizi|tutti i servizi|ambiente|ambiente e territorio|tutela ambientale|ecologia|vivere .*|aree tematiche)$", RegexOptions.IgnoreCase)] public static partial Regex Topic();
    [GeneratedRegex(@"\.(pdf|docx?|xlsx?|ods|csv|ics|jpe?g|png|zip)$", RegexOptions.IgnoreCase)] public static partial Regex File();
    [GeneratedRegex(@"albo.?pretorio|/albo|csv-download|/batch|/login|/wp-admin|logout|/feed/?$|appalt|bandi|gara|delibera|determin", RegexOptions.IgnoreCase)] public static partial Regex Never();
    [GeneratedRegex(@"\bsig\b|\bdott|curricul|graduatori", RegexOptions.IgnoreCase)] public static partial Regex Person();
    [GeneratedRegex(@"junker|riciclario|play\.google|apps\.apple|itunes\.apple|municipium|dizionariorifiuti|differenziapp", RegexOptions.IgnoreCase)] public static partial Regex App();
    [GeneratedRegex(@"facebook|twitter|(?:^|\.)x\.com|instagram|youtube|youtu\.be|whatsapp|t\.me|telegram|linkedin|google\.|goo\.gl|pagopa|agid\.gov|form\.|pinterest|normattiva|arera\.it", RegexOptions.IgnoreCase)] public static partial Regex Common();
    [GeneratedRegex(@"(?<!\d)20([12]\d)(?!\d)")] private static partial Regex Years();
    public static int? Year(string s) => Years().Matches(Regex.Replace(s, @"\b\d{1,2}[./-]\d{1,2}[./-]20\d\d\b", " ")).Select(m => 2000 + int.Parse(m.Groups[1].Value)).Where(y => y <= DateTime.UtcNow.Year + 1).Cast<int?>().Max();
}

internal sealed record Town(string Istat, string Name, string Size, string Region, string Website, string? Platform);
internal sealed record Hit(string Url, string Text, string Where, string Kind, int? Year, int Score);
internal sealed class Result
{
    public required string Istat { get; init; }
    public required string Name { get; init; }
    public string? Region { get; init; }
    public string? Size { get; init; }
    public string? Platform { get; init; }
    public string? Problem { get; set; }
    public int Pages { get; set; }
    public Hit? Best { get; set; }
    public int Count { get; set; }
    public List<Hit> Hits { get; set; } = [];
    public SortedSet<string> Operators { get; } = [];
    public SortedSet<string> Apps { get; } = [];
    public List<string> Failed { get; } = [];
}
