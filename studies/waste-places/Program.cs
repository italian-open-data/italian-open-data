// Study: does the site of a municipality say where its recycling centre is and when it opens, and on which days bulky waste is collected?
// From the home page and the addresses the site lists for programs, following only links that speak of it; files are never downloaded.
// usage: wasteplaces sample.json out.json [max pages per municipality]
using System.Net;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using ItalianOpenData.Survey;
using ItalianOpenData.Web;

var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
var towns = JsonSerializer.Deserialize<List<Town>>(File.ReadAllText(args[0]), json)!;
var maxPages = args.Length > 2 ? int.Parse(args[2]) : 10;
ThreadPool.SetMinThreads(64, 64);
using var handler = new SocketsHttpHandler { AllowAutoRedirect = true, MaxAutomaticRedirections = 8, AutomaticDecompression = DecompressionMethods.All, ConnectTimeout = TimeSpan.FromSeconds(15) };
using HttpMessageHandler chain = Environment.GetEnvironmentVariable("STUDY_CACHE") is { } dir ? new Remember(dir, Environment.GetEnvironmentVariable("STUDY_OFFLINE") is not null) { InnerHandler = handler } : handler;
using var client = new HttpClient(chain) { Timeout = Timeout.InfiniteTimeSpan };
var providers = new Providers(new ProviderOptions { Resolve = Providers.ResolveAsync });
var web = new PoliteFetcher(client, new FetcherOptions
{
    UserAgent = "italian-open-data-bot/0.1 (+https://github.com/italian-open-data/italian-open-data)",
    DelayPerHost = TimeSpan.FromSeconds(Environment.GetEnvironmentVariable("STUDY_OFFLINE") is null ? 2 : 0), // never less, when a site is asked
}, providers);
var gate = new object();
var done = new List<Result>();
await LaneQueue.RunAsync(towns, t => providers.LanesAsync(new Uri(t.Website)), 12, async t =>
{
    Result r;
    try { r = await Look(t); }
    catch (Exception e) when (e is HttpRequestException or IOException or UriFormatException or OperationCanceledException) { r = New(t); r.Problem = e.GetType().Name; }
    lock (gate)
    {
        done.Add(r);
        File.WriteAllText(args[1], JsonSerializer.Serialize(done.OrderBy(x => x.Istat), json));
        Console.WriteLine($"{done.Count}/{towns.Count} {r.Istat} {r.Name}: {r.Problem ?? $"centre {Say(r.Centre)} | bulky {Say(r.Bulky)}"} ({r.Requests} requests)");
    }
    return 0;
});
return 0;

static string Say(Hit? h) => h is null ? "-" : $"{h.Where} {h.Kind}{(h.Named ? " named" : "")}{(h.Hours ? " hours" : "")}{(h.Address ? " address" : "")}{(h.Dates ? " dates" : "")}{(h.Booking ? " booking" : "")} {h.Year}";
static Result New(Town t) => new() { Istat = t.Istat, Name = t.Name, Region = t.Region, Size = t.Size, Platform = t.Platform };

async Task<Result> Look(Town t)
{
    var r = New(t);
    var home = await web.GetAsync(new Uri(t.Website), CancellationToken.None);
    r.Requests = 1;
    if (!home.Ok || home.Html is null) { r.Problem = home.RobotsBlocked ? "robots.txt" : home.Problem ?? "no page"; return r; }
    if (home.Html.Contains("__data", StringComparison.Ordinal) && home.Html.Contains("volto", StringComparison.OrdinalIgnoreCase)) { r.Problem = "volto: left to the workflow"; return r; }
    var site = Site(home.FinalUrl!.Host);
    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Key(home.FinalUrl) };
    var queue = new PriorityQueue<Lead, int>();
    var hits = new List<Hit>();
    var outside = 0;
    Links(home.Html, home.FinalUrl, 0, "");
    var perKind = new Dictionary<string, int>();
    foreach (var (url, title) in await MapAsync(home))
    {
        var words = $"{title} {Slug(url)}";
        if (Words.Never().IsMatch(url.AbsoluteUri) || Words.Person().IsMatch(words) || OtherLanguage(url)) { continue; }
        var kind = Words.Centre().IsMatch(words) ? "centre" : Words.Bulky().IsMatch(words) ? "bulky" : Words.WastePage().IsMatch(words) ? "waste" : null;
        if (kind is null) { continue; }
        r.InMap[kind] = r.InMap.GetValueOrDefault(kind) + 1;
        if (!seen.Add(Key(url))) { continue; }
        // Of news that repeat every month, the last three are enough.
        queue.Enqueue(new Lead(url, 1, words, kind), -((kind == "waste" ? 55 : 95) + Recent(Words.Year($"{words} {url.AbsolutePath}")) + (Words.Changed().IsMatch(words) ? -20 : 0)));
    }

    while (r.Requests < maxPages + r.MapRequests + 1 && queue.TryDequeue(out var next, out _))
    {
        // Enough of this kind: three pages each, or one that says it all.
        if (next.Kind != "waste" && (perKind.GetValueOrDefault(next.Kind) >= 3 || hits.Any(h => h.About == next.Kind && h.Named && (next.Kind == "centre" ? h.Hours && h.Address : h.Dates && h.Year >= 2026)))) { continue; }
        var own = Site(next.Url.Host) == site;
        if (!own && outside++ >= 2) { continue; }
        perKind[next.Kind] = perKind.GetValueOrDefault(next.Kind) + 1;
        r.Opened[next.Kind] = perKind[next.Kind];
        var page = await web.GetAsync(next.Url, CancellationToken.None);
        r.Requests++;
        if (page.IsFile) { File_(next.Url, next.Text); continue; }
        if (!page.Ok || page.Html is null) { r.Failed.Add($"{Site(next.Url.Host)}: {(page.RobotsBlocked ? "robots.txt" : page.Problem)}"); continue; }
        var body = Body(page.Html);
        var title = Words.Title().Match(body) is { Success: true } h1 ? Plain(h1.Groups[1].Value) : "";
        var text = Plain(body);
        var named = $"{title} {next.Text}";
        foreach (var (about, words) in new[] { ("centre", Words.Centre()), ("bulky", Words.Bulky()) })
        {
            // A change for a few days, rules, a contract or an opening ceremony name it, and do not say where and when.
            var isNamed = (words.IsMatch(title) || (words.IsMatch(next.Text) && next.Kind == about)) && !Words.Aside().IsMatch(named);
            // Named by its title, the whole page speaks of it; otherwise only what is near the words does.
            var near = isNamed ? text : string.Join(" … ", Near(text, words));
            if (near.Length == 0) { continue; }
            hits.Add(new Hit(about, page.FinalUrl!.AbsoluteUri, Cut(title), own ? "own" : "outside", "page", isNamed, Words.Hours().IsMatch(near) && Words.Day().IsMatch(near), Words.Address().IsMatch(near),
                Words.Date().IsMatch(near) || (about == "bulky" && Words.EveryDay().IsMatch(near)), Words.Booking().IsMatch(near), Words.Year($"{named} {(about == "bulky" ? near : "")}")));
        }
        Links(page.Html, page.FinalUrl!, next.Depth + 1, named);
    }

    r.Centre = hits.Where(h => h.About == "centre").OrderByDescending(h => (h.Hours ? 4 : 0) + (h.Address ? 2 : 0) + (h.Named ? 3 : 0) + (h.Where == "own" ? 1 : 0)).FirstOrDefault(h => h.Named ? h.Hours || h.Address || h.Kind == "file" || Words.Opening().IsMatch(h.Title) : h.Hours && h.Address);
    r.Bulky = hits.Where(h => h.About == "bulky").OrderByDescending(h => (h.Dates ? 4 : 0) + (h.Named ? 4 : 0) + (h.Booking ? 2 : 0) + ((h.Year ?? 2020) - 2020)).FirstOrDefault(h => h.Named || h.Dates || h.Booking);
    r.Hits = hits.Take(12).ToList();
    return r;

    void File_(Uri url, string text)
    {
        var words = $"{text} {Slug(url)}";
        foreach (var (about, pattern) in new[] { ("centre", Words.Centre()), ("bulky", Words.Bulky()) })
        {
            if (pattern.IsMatch(words) && !hits.Exists(h => h.Url == url.AbsoluteUri)) { hits.Add(new Hit(about, url.AbsoluteUri, Cut(text), Site(url.Host) == site ? "own" : "outside", "file", true, false, false, false, false, Words.Year(words))); }
        }
    }

    void Links(string html, Uri url, int depth, string title)
    {
        foreach (var link in HtmlLinks.Anchors(html, url))
        {
            var text = Plain(link.Text);
            var words = $"{text} {Uri.UnescapeDataString(link.Url.AbsolutePath).Replace('-', ' ').Replace('_', ' ').Replace('/', ' ')}";
            if (Words.Never().IsMatch(link.Url.AbsoluteUri) || Words.Person().IsMatch(words) || OtherLanguage(link.Url) || Words.Common().IsMatch(link.Url.Host)) { continue; }
            if (Words.File().IsMatch(Uri.UnescapeDataString(link.Url.AbsolutePath))) { File_(link.Url, text); continue; }
            var own = Site(link.Url.Host) == site;
            var kind = Words.Centre().IsMatch(words) ? "centre" : Words.Bulky().IsMatch(words) ? "bulky" : Words.Waste().IsMatch(words) ? "waste" : depth == 0 && own && Words.Topic().IsMatch(text) ? "topic" : null;
            if (kind is null || depth >= 4 || !seen.Add(Key(link.Url))) { continue; }
            queue.Enqueue(new Lead(link.Url, depth, text, kind), -((kind switch { "topic" => 10, "waste" => 60, _ => 100 }) - (depth * 3) - (own ? 0 : 5) + Recent(Words.Year(words)) + (Words.Changed().IsMatch(words) ? -20 : 0)));
        }
    }

    // The addresses the site itself lists for programs: WordPress's public search, or its map.
    async Task<List<(Uri Url, string Text)>> MapAsync(WebPage page)
    {
        var found = new List<(Uri, string)>();
        // The search of these three is closed to who is not logged in: it was found out in the study of the calendars.
        if (page.Html!.Contains("/wp-content/", StringComparison.Ordinal) && !Regex.IsMatch(page.FinalUrl!.Host, "arcore|lainate|volturaraappula"))
        {
            foreach (var words in new[] { "centro di raccolta", "isola ecologica", "ingombranti" })
            {
                var answer = await web.DownloadAsync(new Uri(page.FinalUrl!, "/wp-json/wp/v2/search?per_page=50&search=" + Uri.EscapeDataString(words)), 5 << 20, CancellationToken.None);
                r.Requests++; r.MapRequests++;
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
                catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException) { r.Map = "wordpress: not a list"; break; }
            }
            if (r.Map == "wordpress") { return found; }
        }

        var given = Words.Sitemap().Match(page.Robots?.Text ?? "");
        var maps = new Queue<Uri>([given.Success && Uri.TryCreate(given.Groups[1].Value, UriKind.Absolute, out var n) && HtmlLinks.SameSite(n.Host, page.FinalUrl!.Host) ? n : new Uri(page.FinalUrl!, "/sitemap.xml")]);
        for (var i = 0; i < 6 && maps.TryDequeue(out var map); i++)
        {
            var answer = await web.DownloadAsync(map, 10 << 20, CancellationToken.None);
            r.Requests++; r.MapRequests++;
            var xml = answer.Ok ? System.Text.Encoding.UTF8.GetString(answer.Content!) : "";
            var places = Words.Place().Matches(xml).Select(m => WebUtility.HtmlDecode(m.Groups[1].Value)).Where(x => Uri.IsWellFormedUriString(x, UriKind.Absolute)).Select(x => new Uri(x)).Where(x => HtmlLinks.SameSite(x.Host, page.FinalUrl!.Host)).ToList();
            if (i == 0) { r.Map = !answer.Ok ? "sitemap: " + (answer.RobotsBlocked ? "robots.txt" : answer.Problem) : places.Count == 0 ? "sitemap: none" : "sitemap"; }
            if (xml.Contains("<sitemapindex", StringComparison.Ordinal)) { foreach (var child in places.Where(x => Words.MapPart().IsMatch(x.PathAndQuery))) { maps.Enqueue(child); } }
            else { found.AddRange(places.Select(x => (x, ""))); }
        }
        return found;
    }
}

// What is within 350 characters of the words, each time they appear.
static IEnumerable<string> Near(string text, Regex words) => words.Matches(text).Take(8).Select(m => text[Math.Max(0, m.Index - 100)..Math.Min(text.Length, m.Index + m.Length + 350)]);
static int Recent(int? year) => year is { } y ? y > DateTime.UtcNow.Year ? 10 : y >= DateTime.UtcNow.Year - 1 ? 8 : -(2 * (DateTime.UtcNow.Year - y)) : 0;
static string Slug(Uri u) => Uri.UnescapeDataString(u.AbsolutePath[(u.AbsolutePath.TrimEnd('/').LastIndexOf('/') + 1)..]).Replace('-', ' ').Replace('_', ' ').Trim('/');
static bool OtherLanguage(Uri u) => Regex.IsMatch(u.AbsolutePath, "^/(?:de-de|en-us|en-gb|fr-fr|es-es|en|de|fr|es|sl)(?:/|$)");
static string Cut(string s) => s.Length > 120 ? s[..120] : s;
static string Body(string html) => Regex.Replace(html, @"<(script|style|nav|footer|header)\b.*?</\1>|<!--.*?-->", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase) is { } body && Words.Title().IsMatch(body) ? body : Regex.Replace(html, @"<(script|style|nav|footer)\b.*?</\1>|<!--.*?-->", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
static string Plain(string html) => Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " ")), @"\s+", " ").Trim();
static string Key(Uri u) => u.Host.Replace("www.", "") + u.PathAndQuery.TrimEnd('/');
static string Site(string host)
{
    var p = host.ToLowerInvariant().Split('.');
    if (host.EndsWith("municipiumapp.it", StringComparison.OrdinalIgnoreCase)) { return "own-files"; }
    return string.Join('.', p.TakeLast(p.Length >= 3 && p[^2].Length == 2 && p[^1] == "it" ? (p.Length >= 4 && p[^4] == "comune" ? 4 : 3) : 2));
}

// Pages already read are kept in a directory outside the repository while the rules are being refined: no site is asked twice.
internal sealed class Remember(string dir, bool offline) : DelegatingHandler
{
    private sealed record Meta(int Status, string Url, string? Type);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = Path.Combine(dir, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(request.RequestUri!.AbsoluteUri)))[..32]);
        if (!File.Exists(path + ".json"))
        {
            if (offline) { return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent(""), RequestMessage = request }; }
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
    private const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    [GeneratedRegex(@"centr[oi]\s+(?:comunal[ei]\s+|intercomunal[ei]\s+)?(?:di\s+|per\s+la\s+|della\s+)?raccolta|isol[ae]\s+ecologic|eco.?centr[oi]\b|eco.?piazzol|piazzol[ae]\s+ecologic|piattaform[ae]\s+ecologic|eco.?stazion|stazion[ei]\s+ecologic|ricicleria|recyclinghof|centr[oi]\s+(?:di\s+)?(?:riciclo|conferimento)", Any)] public static partial Regex Centre();
    [GeneratedRegex(@"ingombrant|sperrmüll", Any)] public static partial Regex Bulky();
    [GeneratedRegex(@"rifiut|differenziat|raccolta\s+(?:porta|domiciliare|rsu|umido)|porta\s+a\s+porta|igiene\s+urbana|nettezza|abfall|müll|\brsu\b", Any)] public static partial Regex Waste();
    [GeneratedRegex(@"^\W*(?:\S+\s+){0,2}(?:raccolta (?:differenziata|rifiuti|dei rifiuti|porta a porta)|gestione (?:dei )?rifiuti|trasparenza (?:gestione |servizio )?rifiuti|rifiuti|servizio (?:di )?raccolta)", Any)] public static partial Regex WastePage();
    [GeneratedRegex(@"^(?:servizi|tutti i servizi|ambiente|ambiente e territorio|tutela ambientale|ecologia|vivere .*|aree tematiche|luoghi)$", Any)] public static partial Regex Topic();
    // A change for a few days is not the rule.
    [GeneratedRegex(@"chius|variazion|modific|sospen|festiv|nataliz|riapertur|lavori", Any)] public static partial Regex Changed();
    [GeneratedRegex(@"chius|variazion|modific|sospen|festiv|feste\b|nataliz|straordinari|inaugur|regolament|disciplinar|indagin|affidament|autorizz|totem|lavori|manutenz|ripresa", Any)] public static partial Regex Aside();
    [GeneratedRegex(@"\b\d{1,2}\s*[:.,]\s*[0-5]\d\b|\bore\s+\d{1,2}\b|\bdalle\s+(?:ore\s+)?\d{1,2}\b", Any)] public static partial Regex Hours();
    [GeneratedRegex(@"\borar|\bapertur", Any)] public static partial Regex Opening();
    [GeneratedRegex(@"luned|marted|mercoled|gioved|venerd|sabato|\b(?:lun|mar|mer|gio|ven|sab)\b", Any)] public static partial Regex Day();
    [GeneratedRegex(@"\b(?:via|viale|piazza|piazzale|corso|strada|str\.|contrada|c\.da|localit[àa]|loc\.|frazione|zona\s+(?:industriale|artigianale|p\.?i\.?p)|s\.?p\.?\s*\d+|s\.?s\.?\s*\d+)\b", Any)] public static partial Regex Address();
    [GeneratedRegex(@"\b\d{1,2}°?\s+(?:gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre)|\b\d{1,2}[/.-]\d{1,2}[/.-](?:20)?2\d\b", Any)] public static partial Regex Date();
    [GeneratedRegex(@"(?:ogni|tutti\s+i|primo|secondo|terzo|quarto|ultimo|1°|2°|3°|4°)\s+(?:e\s+\S+\s+)?(?:luned|marted|mercoled|gioved|venerd|sabat)", Any)] public static partial Regex EveryDay();
    [GeneratedRegex(@"prenota|su\s+(?:chiamata|richiesta|appuntamento)|numero\s+verde|telefon|a\s+domicilio|richied", Any)] public static partial Regex Booking();
    [GeneratedRegex(@"page|pagin|post-|posts-post|notizi|news|avvis|novit|comunicat|document|servizi|contenuti|articol|luogo|luoghi|place", Any)] public static partial Regex MapPart();
    [GeneratedRegex(@"\.(pdf|docx?|xlsx?|ods|csv|ics|jpe?g|png|zip)$", Any)] public static partial Regex File();
    [GeneratedRegex(@"albo.?pretorio|/albo|csv-download|/batch|/login|/wp-admin|logout|/feed/?$|appalt|bandi|gara|delibera|determin|amministrazione.?trasparente|[?&]s=|/auth-service/|/sso\b", Any)] public static partial Regex Never();
    [GeneratedRegex(@"\bsig\b|\bdott|curricul|graduatori", Any)] public static partial Regex Person();
    [GeneratedRegex(@"junker|play\.google|apps\.apple|itunes\.apple|facebook|twitter|(?:^|\.)x\.com|instagram|youtube|youtu\.be|whatsapp|t\.me|telegram|linkedin|google\.|goo\.gl|pagopa|agid\.gov|form\.|pinterest|normattiva|arera\.it|trasparenzatari\.it", Any)] public static partial Regex Common();
    [GeneratedRegex(@"<h1\b[^>]*>(.*?)</h1>", Any | RegexOptions.Singleline)] public static partial Regex Title();
    [GeneratedRegex(@"^\s*sitemap\s*:\s*(\S+)", Any | RegexOptions.Multiline)] public static partial Regex Sitemap();
    [GeneratedRegex(@"<loc>\s*(?:<!\[CDATA\[)?\s*(.*?)\s*(?:\]\]>)?\s*</loc>", Any | RegexOptions.Singleline)] public static partial Regex Place();
    [GeneratedRegex(@"(?<!\d)20([12]\d)(?!\d)")] private static partial Regex Years();
    public static int? Year(string s) => Years().Matches(s).Select(m => 2000 + int.Parse(m.Groups[1].Value)).Where(y => y <= DateTime.UtcNow.Year + 1).Cast<int?>().Max();
}

internal sealed record Town(string Istat, string Name, string Size, string Region, string Website, string? Platform);
internal sealed record Lead(Uri Url, int Depth, string Text, string Kind);
internal sealed record Hit(string About, string Url, string Title, string Where, string Kind, bool Named, bool Hours, bool Address, bool Dates, bool Booking, int? Year);
internal sealed class Result
{
    public required string Istat { get; init; }
    public required string Name { get; init; }
    public string? Region { get; init; }
    public string? Size { get; init; }
    public string? Platform { get; init; }
    public string? Problem { get; set; }
    public int Requests { get; set; }
    public int MapRequests { get; set; }
    public string? Map { get; set; }
    public Dictionary<string, int> InMap { get; } = [];
    public Dictionary<string, int> Opened { get; } = [];
    public Hit? Centre { get; set; }
    public Hit? Bulky { get; set; }
    public List<Hit> Hits { get; set; } = [];
    public List<string> Failed { get; } = [];
}
