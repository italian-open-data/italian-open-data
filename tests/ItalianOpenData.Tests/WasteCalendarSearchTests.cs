using System.Net;
using System.Text;
using ItalianOpenData.Services;
using ItalianOpenData.Site;
using ItalianOpenData.Survey;
using ItalianOpenData.Web;

namespace ItalianOpenData.Tests;

/// <summary>The waste calendar on the site of a municipality: found by its map or by its links, never downloaded.</summary>
public class WasteCalendarSearchTests
{
    private const string Site = "https://www.comune.esempio.bt.it";
    private static readonly DateTimeOffset October = new(2026, 10, 25, 12, 0, 0, TimeSpan.Zero);

    private sealed class FakeWeb(Dictionary<string, string> pages) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!;
            var key = url.Host == new Uri(Site).Host ? url.PathAndQuery : url.AbsoluteUri;
            if (!url.AbsolutePath.EndsWith("robots.txt", StringComparison.Ordinal))
            {
                Asked.Add(key);
            }

            var found = pages.TryGetValue(key, out var body);
            var type = key.EndsWith(".pdf", StringComparison.Ordinal) ? "application/pdf" : key.EndsWith(".xml", StringComparison.Ordinal) ? "text/xml" : key.Contains("/wp-json/", StringComparison.Ordinal) ? "application/json" : "text/html";
            return Task.FromResult(new HttpResponseMessage(found ? HttpStatusCode.OK : HttpStatusCode.NotFound) { Content = new StringContent(body ?? "", Encoding.UTF8, type), RequestMessage = request });
        }
    }

    private static async Task<(ServicePage Page, List<string> Asked)> Visit(Dictionary<string, string> pages, ServicePage? known = null, DateTimeOffset? at = null)
    {
        var fake = new FakeWeb(pages);
        using var client = new HttpClient(fake);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var visit = new ServiceVisit("110099", "Esempio", new Uri(Site + "/"), ["B03"], known is null ? [] : [known]);
        return (Assert.Single(await new ServicePageReader(web, () => at ?? October, TextWriter.Null).ReadAsync(visit, CancellationToken.None)), fake.Asked);
    }

    private static string Map(params string[] paths) => $"<urlset>{string.Concat(paths.Select(p => $"<url><loc>{Site}{p}</loc></url>"))}</urlset>";

    private const string Calendar = """<h1>Calendario raccolta rifiuti 2026</h1><a href="/files/zona-a.pdf">Zona A</a>""";

    [Fact]
    public async Task The_map_of_the_site_leads_to_the_newest_one()
    {
        var (page, asked) = await Visit(new()
        {
            ["/"] = "<p>Benvenuti</p>",
            ["/sitemap.xml"] = Map("/news/calendario-raccolta-rifiuti-2025", "/news/calendario-raccolta-rifiuti-2026", "/news/calendario-scolastico-2026", "/bandi/gara-rifiuti-calendario"),
            ["/news/calendario-raccolta-rifiuti-2026"] = Calendar,
        });
        Assert.Equal(("found", Site + "/news/calendario-raccolta-rifiuti-2026", 2026, null), (page.Outcome, page.Url, page.Year, page.Reason));
        Assert.Equal(["/", "/sitemap.xml", "/news/calendario-raccolta-rifiuti-2026"], asked); // the file is linked, not opened
    }

    [Fact]
    public async Task Without_a_map_it_follows_the_links_about_waste()
    {
        var (page, asked) = await Visit(new()
        {
            ["/"] = """<a href="/rifiuti">Raccolta differenziata</a><a href="/albo-pretorio/rifiuti">Rifiuti</a><a href="/auth-service/sso?backUrl=/rifiuti">Rifiuti</a><a href="/sport">Sport</a>""",
            ["/rifiuti"] = """<h1>Raccolta differenziata</h1><a href="/f/consegna-calendari.pdf">Consegna sacchi e calendari 2026</a><a href="/f/calendario-2026.pdf">Calendario 2026</a>""",
        });
        Assert.Equal(("found", Site + "/f/calendario-2026.pdf", 2026), (page.Outcome, page.Url, page.Year));
        Assert.Equal(["/", "/sitemap.xml", "/rifiuti"], asked);
    }

    [Fact]
    public async Task WordPress_is_asked_with_its_search()
    {
        const string search = "/wp-json/wp/v2/search?per_page=50&search=";
        var (page, _) = await Visit(new()
        {
            ["/"] = """<img src="/wp-content/logo.png">""",
            [search + "calendario%20raccolta"] = $$"""[{"title":"Nuovo calendario della raccolta","url":"{{Site}}/avviso-7"}]""",
            [search + "calendario%20rifiuti"] = "[]",
            ["/avviso-7"] = "<h1>Nuovo calendario della raccolta</h1><p>Lunedì umido, martedì carta, venerdì vetro</p>",
        });
        Assert.Equal(("found", Site + "/avviso-7", null), (page.Outcome, page.Url, page.Year));
    }

    [Fact]
    public async Task A_page_with_nothing_in_it_is_empty_and_no_page_is_an_answer()
    {
        var pages = new Dictionary<string, string> { ["/"] = """<a href="/c">Calendario raccolta rifiuti</a>""", ["/c"] = "<h1>Calendario raccolta rifiuti</h1><p>In aggiornamento</p>" };
        Assert.Equal("empty", (await Visit(pages)).Page.Outcome);
        pages["/c"] = "<h1>Ambiente</h1><div id=app></div>";
        Assert.Equal("unclear", (await Visit(pages)).Page.Outcome); // JavaScript can fill it
        pages["/c"] = """<h1>Calendario raccolta rifiuti</h1><a href="/c/calendario-zona-nord">Zona nord</a>""";
        Assert.Equal("found", (await Visit(pages)).Page.Outcome);
        pages["/c"] = """<h1>Ognissanti: sospesa la raccolta dei rifiuti</h1><img src="/upload/a.jpg">""";
        Assert.Equal("no_link", (await Visit(pages)).Page.Outcome); // a notice, not the calendar
        Assert.Equal(("no_link", null, null), ((await Visit(new() { ["/"] = "<p>Benvenuti</p>" })).Page is var none ? none.Outcome : "", none.Url, none.Reason));
    }

    [Fact]
    public async Task Municipium_has_a_page_for_them_that_can_be_switched_off()
    {
        var pages = new Dictionary<string, string>
        {
            ["/"] = """<a href="/it/garbage-calendars">Calendari raccolta rifiuti</a><a href="/it/news/7">Calendario raccolta rifiuti 2023</a>""",
            ["/it/garbage-calendars"] = """<h1>Calendari raccolta rifiuti</h1><a href="/it/garbage-calendar/1">Zona nord</a><a href="/it/garbage-calendar/1">Leggi di più</a><a href="/it/garbage-calendar/2">Zona sud</a>""",
            ["/it/news/7"] = """<h1>Calendario raccolta rifiuti 2023</h1><a href="/c.pdf">Scarica</a>""",
        };
        var (page, asked) = await Visit(pages);
        Assert.Equal(("found", Site + "/it/garbage-calendars", null, 2), (page.Outcome, page.Url, page.Year, page.Items)); // rather than one that is over
        Assert.DoesNotContain("/it/garbage-calendar/1", asked);

        pages["/it/garbage-calendars"] = "<h1>Calendari raccolta rifiuti</h1><p>Il Servizio non è disponibile.</p>";
        Assert.Equal((Site + "/it/news/7", 2023), ((await Visit(pages)).Page is var old ? old.Url : "", old.Year));
    }

    [Fact]
    public async Task A_calendar_that_does_not_open_is_a_failure_not_an_absence()
    {
        var (page, _) = await Visit(new() { ["/"] = """<a href="/c">Calendario raccolta rifiuti</a>""" });
        Assert.Equal((null, "not_found", 1), (page.Outcome, page.Reason, page.Failures));
    }

    [Fact]
    public async Task It_is_searched_again_only_when_the_next_one_can_be_out()
    {
        var pages = new Dictionary<string, string> { ["/"] = "<p>Benvenuti</p>", ["/sitemap.xml"] = Map("/calendario-raccolta-rifiuti-2026"), ["/calendario-raccolta-rifiuti-2026"] = Calendar };
        var first = (await Visit(pages)).Page;
        Assert.Equal(["/calendario-raccolta-rifiuti-2026"], (await Visit(pages, first, October.AddDays(30))).Asked);

        pages["/sitemap.xml"] = Map("/calendario-raccolta-rifiuti-2026", "/calendario-raccolta-rifiuti-2027");
        pages["/calendario-raccolta-rifiuti-2027"] = Calendar.Replace("2026", "2027", StringComparison.Ordinal);
        Assert.Equal(2027, (await Visit(pages, first, October.AddDays(50))).Page.Year);

        pages["/sitemap.xml"] = Map(); // the map forgets it, but the address still answers
        Assert.Equal((2026, first.Url), ((await Visit(pages, first, October.AddDays(50))).Page is var kept ? kept.Year : 0, kept.Url));
    }

    // ---- The recycling centre and bulky waste ----

    private const string Centre = """<h1>Isola ecologica</h1><p>Via dei Mille 4. Martedì 9:00 - 12:00, sabato 9:00 - 13:00</p>""";

    private static (string Kind, string Path, int? Year)[] Services(ServicePage page) => page.Places.Select(p => (p.Kind, p.Url.Replace(Site, "", StringComparison.Ordinal), p.Year)).ToArray();

    [Fact]
    public async Task The_recycling_centre_and_bulky_waste_are_looked_for_beside_the_calendar()
    {
        var pages = new Dictionary<string, string>
        {
            ["/"] = "<p>Benvenuti</p>",
            ["/sitemap.xml"] = Map("/news/calendario-raccolta-rifiuti-2026", "/luoghi/isola-ecologica", "/news/chiusura-isola-ecologica", "/news/rifiuti-ingombranti", "/news/regolamento-ecocentro", "/giovani/ccr"),
            ["/news/calendario-raccolta-rifiuti-2026"] = Calendar,
            ["/luoghi/isola-ecologica"] = Centre,
            ["/news/rifiuti-ingombranti"] = "<h1>Rifiuti ingombranti</h1><p>Data: 3 marzo 2026</p><p>Si ritirano il primo giovedì del mese</p>",
        };
        var (page, asked) = await Visit(pages);
        Assert.Equal(("found", 2026), (page.Outcome, page.Year));
        Assert.Equal([("recycling_centre", "/luoghi/isola-ecologica", null), ("bulky_waste", "/news/rifiuti-ingombranti", 2026)], Services(page));
        Assert.DoesNotContain("/news/chiusura-isola-ecologica", asked); // a closure is not where it is
        Assert.Equal(5, asked.Count);

        // A calendar of this year is only opened again, with them; one that is gone is left out.
        pages.Remove("/news/rifiuti-ingombranti");
        var (again, reopened) = await Visit(pages, page, October.AddDays(30));
        Assert.Equal(["/news/calendario-raccolta-rifiuti-2026", "/luoghi/isola-ecologica", "/news/rifiuti-ingombranti"], reopened);
        Assert.Equal([("recycling_centre", "/luoghi/isola-ecologica", null)], Services(again));
    }

    [Fact]
    public async Task Without_a_calendar_they_are_kept_all_the_same()
    {
        var (page, _) = await Visit(new()
        {
            ["/"] = """<a href="/rifiuti">Raccolta differenziata</a>""",
            ["/rifiuti"] = """<h1>Raccolta differenziata</h1><a href="/eco">Ecocentro</a>""",
            ["/eco"] = Centre,
        });
        Assert.Equal("no_link", page.Outcome);
        Assert.Equal([("recycling_centre", "/eco", null)], Services(page));
    }

    [Theory]
    [InlineData("<h1>Ecocentro</h1><p>In aggiornamento</p>")] // neither where nor when
    [InlineData("<h1>Inaugurazione dell'ecocentro</h1><p>Via Roma, sabato ore 10</p>")]
    [InlineData("<h1>Nuovi orari dell'ecocentro</h1><p>Data: 4 maggio 2019</p><p>Via Roma, sabato 9:00 - 12:00</p>")] // too old
    public async Task A_page_that_does_not_say_where_or_when_is_not_the_centre(string html) =>
        Assert.Empty((await Visit(new() { ["/"] = """<a href="/eco">Ecocentro</a>""", ["/eco"] = html })).Page.Places);

    [Fact]
    public async Task A_page_of_somebody_else_must_name_the_municipality()
    {
        var pages = new Dictionary<string, string>
        {
            ["/"] = """<a href="https://gestore.example/centro-di-raccolta">Centro di raccolta</a>""",
            ["https://gestore.example/centro-di-raccolta"] = Centre,
        };
        Assert.Empty((await Visit(pages)).Page.Places);
        pages["/"] = """<a href="https://gestore.example/comuni/esempio/centro-di-raccolta">Centro di raccolta</a>""";
        pages["https://gestore.example/comuni/esempio/centro-di-raccolta"] = Centre;
        Assert.Equal("recycling_centre", Assert.Single((await Visit(pages)).Page.Places).Kind);
    }

    [Fact]
    public void Their_links_are_in_the_file_of_the_municipality()
    {
        var page = new ServicePage { IstatCode = "110099", Dataset = "B03", Outcome = "no_link", AttemptedAt = October, Places = [new("recycling_centre", Site + "/eco", null), new("bulky_waste", Site + "/ingombranti", null, 2026)] };
        Assert.Equal([("place", null), ("bulky_waste", 2026)], ServiceLists.Places(page).Select(l => (l.Kind, l.Year)));
        Assert.Equal(DatasetState.SectionNotFound, ServiceLists.StateOf(page, new DateOnly(2027, 1, 2))); // they are not the calendar
    }

    [Fact]
    public void It_is_over_a_month_after_its_year()
    {
        var page = new ServicePage { IstatCode = "110099", Dataset = "B03", Outcome = "found", Url = Site + "/c", Items = 3, Year = 2026, AttemptedAt = October };
        Assert.Equal(DatasetState.Available, ServiceLists.StateOf(page, new DateOnly(2027, 1, 15)));
        Assert.Equal(DatasetState.Expired, ServiceLists.StateOf(page, new DateOnly(2027, 3, 1)));
        Assert.Equal(DatasetState.Available, ServiceLists.StateOf(page with { Year = null }, new DateOnly(2027, 3, 1)));
        Assert.Equal("2026", ServiceLists.Link(page)!.Period);
        Assert.Null(ServiceLists.Says(page));
    }
}
