using System.Net;
using System.Text;
using ItalianOpenData.Discovery;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Survey;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

/// <summary>The whole discovery of one municipality against a fake Hypersic portal.</summary>
public class DiscovererTests
{
    private const string Base = "https://portale.example.it/cmsx/portale/trasparenza/";

    private sealed class FakePortal(Dictionary<string, string> pages) : HttpMessageHandler
    {
        public List<string> Requested { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Requested.Add(url);
            var response = pages.TryGetValue(url, out var html)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(html, Encoding.UTF8, "text/html") }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("not found") };
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }

    private static Dictionary<string, string> Portal() => new(StringComparer.Ordinal)
    {
        [Base + "trasparenzaamministrativa.aspx"] = """
            <html><body><div id="x_trasparenza_container"><ul>
            <li><a href="trasparenzaamministrativadocs.aspx?CP=44">Personale</a></li>
            <li><a href="trasparenzaamministrativadocs.aspx?CP=45">Tassi di assenza</a></li>
            </ul></div></body></html>
            """,
        // One publication for all the years: the periods are only in the names of its files.
        [Base + "trasparenzaamministrativadocs.aspx?CP=45"] = """
            <html><body><div id="x_trasparenza_container"><ul class="it-list">
            <li><div class="text-dark fs-6"><p>Tassi di assenza del personale</p></div>
            <span class="chip-label">Aggiornato al 15/07/2026</span>
            <a href="trasparenzaamministrativadettaglio.aspx?CP=45&amp;CDOC=7">Vai alla scheda</a></li>
            </ul></div></body></html>
            """,
        [Base + "trasparenzaamministrativadettaglio.aspx?CP=45&CDOC=7"] = """
            <html><body><div id="x_trasparenza_container"><article id="sidebar_art4_allegati" title="Allegati"><ul>
            <li><a href="getfile.aspx?ref=1"><div class="text-dark fs-6"> Tassi assenza gennaio-marzo 2026.pdf </div></a></li>
            <li><a href="getfile.aspx?ref=2"><div class="text-dark fs-6"> Tassi assenza aprile-giugno 2026.pdf </div></a></li>
            <li><a href="getfile.aspx?ref=3"><div class="text-dark fs-6"> Modulo vuoto.pdf </div></a></li>
            </ul></article></div></body></html>
            """,
    };

    private static TransparencySections Sections(string sections = "\"Personale > Tassi di assenza\"")
    {
        var diagnostics = new Diagnostics();
        var map = YamlMap.Parse(new StringReader($"""
            version: "1"
            datasets:
              - dataset: A07
                sections: [{sections}]
            """), TransparencySections.FileName, diagnostics);
        return TransparencySections.Parse(map!, Fixtures.Catalog())!;
    }

    private static async Task<(MunicipalityDiscovery Result, FakePortal Server)> Discover(
        DiscoveryOptions? options = null, Dictionary<string, string>? pages = null, ITransparencyAdapter? adapter = null, string? sections = null)
    {
        var server = new FakePortal(pages ?? Portal());
        using var client = new HttpClient(server);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var discoverer = new Discoverer(web, [adapter ?? new HypersicAdapter()], sections is null ? Sections() : Sections(sections), Fixtures.Catalog(), options ?? new DiscoveryOptions(),
            () => new DateTimeOffset(2026, 12, 16, 0, 0, 0, TimeSpan.Zero), TextWriter.Null);
        var entry = new SurveyEntry
        {
            IstatCode = "071099",
            Name = "Esempio",
            Result = "known_platform",
            TransparencyPlatform = "apkappa-hypersic",
            TransparencyUrl = Base + "trasparenzaamministrativa.aspx",
        };
        var results = await discoverer.RunAsync([entry], CancellationToken.None);
        return (Assert.Single(results), server);
    }

    /// <summary>Lets the first requests through, then answers "too many requests" to all.</summary>
    private sealed class Tired(HttpMessageHandler portal, int patience) : DelegatingHandler(portal)
    {
        private int _patience = patience;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            request.RequestUri!.AbsolutePath == "/robots.txt" || _patience-- > 0
                ? base.SendAsync(request, cancellationToken)
                : Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests) { RequestMessage = request });
    }

    [Fact]
    public async Task A_provider_that_stops_halfway_does_not_leave_a_reading_that_looks_complete()
    {
        using var client = new HttpClient(new Tired(new FakePortal(Portal()), patience: 1));
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero }, new Providers(new ProviderOptions { Pauses = [TimeSpan.Zero] }));
        var discoverer = new Discoverer(web, [new HypersicAdapter()], Sections(), Fixtures.Catalog(), new DiscoveryOptions { MaxParallel = 1 }, () => default, TextWriter.Null);
        SurveyEntry Entry(string istat) => new() { IstatCode = istat, Name = "Esempio", Result = "known_platform", TransparencyPlatform = "apkappa-hypersic", TransparencyUrl = Base + "trasparenzaamministrativa.aspx" };

        var results = await discoverer.RunAsync([Entry("071098"), Entry("071099")], CancellationToken.None);

        // The first is tried again later as any failure; the second was not asked at all, and is still due.
        var result = Assert.Single(results);
        Assert.Equal("071098", result.IstatCode);
        Assert.Contains("HTTP 429", result.Problem, StringComparison.Ordinal);
        Assert.Empty(result.Datasets);
        Assert.Equal(Util.Reason.RateLimited, MunicipalityDiscovery.ReasonOf(result.Problem));
    }

    [Fact]
    public async Task Reads_periods_from_file_names_when_the_title_has_none()
    {
        var (result, _) = await Discover();
        var a07 = Assert.Single(result.Datasets);
        Assert.Equal("found", a07.Outcome);
        Assert.Equal(["2026-Q2", "2026-Q1"], a07.Editions.Select(e => e.Period));
        Assert.Equal(Base + "getfile.aspx?ref=2", Assert.Single(a07.Editions[0].Items.SelectMany(i => i.Documents)).Url);
        Assert.Empty(a07.WithoutPeriod);
    }

    [Theory]
    [InlineData(null)] // the first address is not found
    [InlineData("<html><body><a href=\"/x\">Servizi online</a></body></html>")] // it is another page of the portal
    public async Task The_other_address_of_the_index_is_read_when_the_first_shows_no_section(string? first)
    {
        var pages = Portal();
        var index = pages[Base + "trasparenzaamministrativa.aspx"];
        pages.Remove(Base + "trasparenzaamministrativa.aspx");
        pages[Base + "indice.aspx"] = index;
        if (first is not null)
        {
            pages[Base + "trasparenzaamministrativa.aspx"] = first;
        }

        var (result, _) = await Discover(pages: pages, adapter: new TwoRoots());

        Assert.Null(result.Problem);
        Assert.Equal(Base + "indice.aspx", result.TransparencyUrl);
        Assert.Equal("found", Assert.Single(result.Datasets).Outcome);
    }

    [Fact]
    public async Task When_neither_address_shows_a_section_the_problem_of_the_first_is_told()
    {
        var pages = Portal();
        pages.Remove(Base + "trasparenzaamministrativa.aspx");

        var (result, _) = await Discover(pages: pages, adapter: new TwoRoots());

        Assert.Contains("HTTP 404", result.Problem, StringComparison.Ordinal);
        Assert.Equal(Base + "trasparenzaamministrativa.aspx", result.TransparencyUrl);
    }

    [Fact]
    public void Platforms_say_the_other_address_of_their_index()
    {
        Assert.Equal("https://x.example.it/web/trasparenza/menu-trasparenza", new JCityGovAdapter().OtherRoot(new Uri("https://x.example.it/"))?.AbsoluteUri);
        Assert.Equal("https://s.example.net/cmsx/portale/trasparenza/trasparenzaamministrativa.aspx", new HypersicAdapter().OtherRoot(new Uri("https://s.example.net/cmsx/listaservizi.aspx?U=1"))?.AbsoluteUri);
        Assert.Null(new HypersicAdapter().OtherRoot(new Uri("https://s.example.net/portale/x.aspx")));
    }

    /// <summary>Hypersic's reading, with a second address for the index.</summary>
    private sealed class TwoRoots : ITransparencyAdapter
    {
        private readonly HypersicAdapter _reader = new();

        public string PlatformId => _reader.PlatformId;

        public Uri Root(Uri transparencyUrl) => transparencyUrl;

        public Uri? OtherRoot(Uri transparencyUrl) => new(transparencyUrl, "indice.aspx");

        public Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken) =>
            _reader.ReadSectionAsync(web, sectionUrl, html, cancellationToken);

        public Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken) =>
            _reader.LoadDocumentsAsync(web, listing, items, cancellationToken);
    }

    /// <summary>Every section lists one file of its own and one all sections share, twice.</summary>
    private sealed class SharedFileAdapter : ITransparencyAdapter
    {
        public string PlatformId => "apkappa-hypersic";

        public Uri Root(Uri transparencyUrl) => transparencyUrl;

        public bool ReadsOffSite(Uri url) => url.Host == "app.example.org";

        public Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
        {
            static Publication Item(string url)
            {
                var item = new Publication { Title = "Tassi di assenza I trimestre 2026" };
                item.Documents.Add(new DiscoveredDocument(url, "file", "PDF"));
                return item;
            }

            return Task.FromResult(new SectionListing { Url = sectionUrl, Recognised = true, Items =
            [
                Item(sectionUrl.AbsoluteUri + "&own"), Item(Base + "shared.pdf"), Item(Base + "shared.pdf"),
                new() { Title = "Tassi di assenza II trimestre 2026", PublishedOn = new DateOnly(2026, 7, 1) }, // its files not loaded yet
                new() { Title = "Tassi di assenza III trimestre 2026" },
            ] });
        }

        public Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Fact]
    public async Task A_file_in_two_sections_of_a_dataset_counts_in_the_first_only()
    {
        var pages = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Base + "trasparenzaamministrativa.aspx"] = """<html><body><ul><li><a href="s.aspx?CP=45">Tassi di assenza</a></li><li><a href="s.aspx?CP=46">Dotazione organica</a></li></ul></body></html>""",
            [Base + "s.aspx?CP=45"] = "<html></html>",
            [Base + "s.aspx?CP=46"] = "<html></html>",
        };

        var (result, _) = await Discover(pages: pages, adapter: new SharedFileAdapter(), sections: "\"Personale > Tassi di assenza\", \"Personale > Dotazione organica\"");

        // I: own and shared twice, then only the other section's own. II: same title and day, once. III: no day, nothing says it is the same.
        Assert.Equal([("2026-Q3", 2), ("2026-Q2", 1), ("2026-Q1", 4)], Assert.Single(result.Datasets).Editions.Select(e => (e.Period, e.ItemCount)));
    }

    [Fact]
    public async Task A_section_on_another_site_counts_only_if_the_adapter_reads_it()
    {
        var pages = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Base + "trasparenzaamministrativa.aspx"] = """<html><body><a href="https://elsewhere.example.org/">Tassi di assenza</a><a href="https://app.example.org/">Tassi di assenza</a></body></html>""",
            ["https://app.example.org/"] = "<html></html>",
        };

        var (result, _) = await Discover(pages: pages, adapter: new SharedFileAdapter());

        Assert.Equal(["https://app.example.org/"], Assert.Single(result.Datasets).SectionUrls);
    }

    [Fact]
    public async Task Without_budget_the_files_are_not_opened()
    {
        var (result, server) = await Discover(new DiscoveryOptions { MaxUnperiodisedItems = 0 });
        var a07 = Assert.Single(result.Datasets);
        Assert.Empty(a07.Editions);
        Assert.Equal(["Tassi di assenza del personale"], a07.WithoutPeriod);
        Assert.DoesNotContain(server.Requested, u => u.Contains("dettaglio", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_root_page_without_any_section_is_a_problem_not_a_dozen_missing_datasets()
    {
        var pages = Portal();
        pages[Base + "trasparenzaamministrativa.aspx"] = "<html><body><p>Servizio momentaneamente non disponibile</p></body></html>";
        var (result, _) = await Discover(pages: pages);
        Assert.NotNull(result.Problem);
        Assert.Contains("none of the sections", result.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unreadable_section_says_why()
    {
        var url = new Uri("https://www.comune.esempio.it/at/bilanci/");
        Assert.Equal(
            "the section page could not be downloaded: HTTP 503; the section is a category (tipi_cat_amm_trasp) that the WordPress API does not publish",
            Discoverer.UnreadableNote(
            [
                new SectionListing { Url = url, Recognised = false, Note = "the section page could not be downloaded: HTTP 503" },
                new SectionListing { Url = url, Recognised = false, Note = "the section is a category (tipi_cat_amm_trasp) that the WordPress API does not publish" },
                new SectionListing { Url = url, Recognised = false, Note = "the section page could not be downloaded: HTTP 503" },
            ]));
        Assert.Equal("the section page is not a listing the adapter knows", Discoverer.UnreadableNote([new SectionListing { Url = url, Recognised = false }]));
    }

    [Fact]
    public void A_municipality_is_read_again_when_a_dataset_was_added_since()
    {
        using var client = new HttpClient(new FakePortal(Portal()));
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var sections = Sections();
        var catalog = Fixtures.Catalog();
        var discoverer = new Discoverer(web, [new HypersicAdapter()], sections, catalog, new DiscoveryOptions(), () => new DateTimeOffset(2026, 12, 16, 0, 0, 0, TimeSpan.Zero), TextWriter.Null);
        var known = sections.Targets.Select(t => t.Dataset).Where(d => catalog.Dataset(d) is not null).ToList();
        MunicipalityDiscovery Previous(IEnumerable<string> datasets, string? problem = null) => new()
        {
            IstatCode = "043003",
            Name = "Esempio",
            Platform = "apkappa-hypersic",
            Problem = problem,
            Datasets = datasets.Select(d => new DatasetDiscovery { Dataset = d, Outcome = "section_not_found" }).ToList(),
        };

        Assert.False(discoverer.MissesDatasets(Previous(known)));
        Assert.True(discoverer.MissesDatasets(Previous(known.Skip(1))));
        Assert.False(discoverer.MissesDatasets(Previous([], "transparency root: HTTP 403"))); // a failure waits as failures do
    }

    [Fact]
    public void Unreadable_sections_are_read_again_once_the_adapter_reads_more()
    {
        using var client = new HttpClient(new FakePortal(Portal()));
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var discoverer = new Discoverer(web, [new HypersicAdapter(), new WordPressPagesAdapter(), new JCityGovAdapter(), new SiscomAdapter()], Sections(), Fixtures.Catalog(), new DiscoveryOptions(),
            () => new DateTimeOffset(2026, 12, 16, 0, 0, 0, TimeSpan.Zero), TextWriter.Null);
        MunicipalityDiscovery Previous(string platform, string outcome, int version) => new()
        {
            IstatCode = "043003",
            Name = "Esempio",
            Platform = platform,
            ReaderVersion = version,
            Datasets = [new DatasetDiscovery { Dataset = "A01", Outcome = outcome }],
        };

        Assert.True(discoverer.ReaderImproved(Previous("wordpress-agid", "section_unreadable", 1)));
        Assert.False(discoverer.ReaderImproved(Previous("wordpress-agid", "section_unreadable", new WordPressPagesAdapter().ReaderVersion))); // already read by this version
        Assert.False(discoverer.ReaderImproved(Previous("wordpress-agid", "found", 1)));              // nothing to gain: its turn as usual
        Assert.False(discoverer.ReaderImproved(Previous("apkappa-hypersic", "section_unreadable", new HypersicAdapter().ReaderVersion))); // that adapter did not change since

        var noneRecognised = Previous("maggioli-jcitygov", "section_not_found", 1);
        noneRecognised.Problem = "transparency root: none of the sections was recognised on the page (it may have been served incomplete); try again later";
        Assert.True(discoverer.ReaderImproved(noneRecognised)); // a whole portal not recognised, and the adapter changed since

        noneRecognised.Problem = "transparency root: HTTP 404";
        Assert.True(discoverer.ReaderImproved(noneRecognised)); // the index may be at the other address

        Assert.False(discoverer.ReaderImproved(Previous("siscom", "section_empty", 4)));
        Assert.False(discoverer.ReaderImproved(Previous("wordpress-agid", "section_empty", 1))); // that adapter reads no more of empty sections

    }

    /// <summary>Everything is a list, and a publication for each word in brackets.</summary>
    private sealed class Lists(bool withoutSubsections) : ITransparencyAdapter
    {
        public string PlatformId => "apkappa-hypersic";

        public Uri Root(Uri transparencyUrl) => transparencyUrl;

        public bool ListsWithoutSubsections(string html, Uri url) => withoutSubsections;

        public Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
        {
            var items = System.Text.RegularExpressions.Regex.Matches(html, @"\[(.*?)\]").Select(m => new Publication { Title = m.Groups[1].Value }).ToList();
            items.ForEach(i => i.Documents.Add(new DiscoveredDocument(Base + Uri.EscapeDataString(i.Title), i.Title, "PDF")));
            return Task.FromResult(new SectionListing { Url = sectionUrl, Recognised = true, Items = items });
        }

        public Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Theory]
    [InlineData(true, "Tassi di assenza", "found", 1)]     // the subsection, when there is one
    [InlineData(true, "Altro", "found", 1)]                // else the list of the whole section, for the titles that name the dataset
    [InlineData(false, "Altro", "section_not_found", 0)]   // on the other portals that page is not a list
    [InlineData(true, "Presenze", "found", 1)]             // names that hold a part of it, before the whole section
    public async Task A_dataset_without_its_subsection_is_looked_for_in_the_whole_section(bool lists, string subsection, string outcome, int periods)
    {
        var map = YamlMap.Parse(new StringReader("""
            version: "1"
            datasets:
              - dataset: A07
                sections: ["Personale > Tassi di assenza"]
                or_else: ["Presenze"]
                in_parent: 'assenz'
            """), TransparencySections.FileName, new Diagnostics());
        var pages = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Base + "trasparenzaamministrativa.aspx"] = """<a href="personale">Personale</a>""",
            [Base + "personale"] = $"""<a href="sub">{subsection}</a> [Tassi di assenza I trimestre 2026] [Dotazione II trimestre 2026]""",
            [Base + "sub"] = "[Dati I trimestre 2026]",
        };
        using var client = new HttpClient(new FakePortal(pages));
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var discoverer = new Discoverer(web, [new Lists(lists)], TransparencySections.Parse(map!, Fixtures.Catalog())!, Fixtures.Catalog(), new DiscoveryOptions(),
            () => new DateTimeOffset(2026, 12, 16, 0, 0, 0, TimeSpan.Zero), TextWriter.Null);

        var result = Assert.Single(await discoverer.RunAsync([new SurveyEntry { IstatCode = "071099", Name = "Esempio", Result = "known_platform", TransparencyPlatform = "apkappa-hypersic", TransparencyUrl = Base + "trasparenzaamministrativa.aspx" }], CancellationToken.None));

        var found = Assert.Single(result.Datasets);
        Assert.Equal((outcome, periods), (found.Outcome, found.Editions.Count));
        Assert.Equal(outcome == "section_not_found" ? [] : [Base + (subsection == "Altro" ? "personale" : "sub")], found.SectionUrls);
    }

    private static readonly DateTimeOffset Today = new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Two sections, A07 and A01, on a portal of lists, and a last reading that found A01 and could not read A07.</summary>
    private static (Discoverer Discoverer, FakePortal Server, SurveyEntry Entry, MunicipalityDiscovery Previous) TwoSections(string index)
    {
        var map = YamlMap.Parse(new StringReader("""
            version: "1"
            datasets:
              - dataset: A07
                sections: ["Personale > Tassi di assenza"]
              - dataset: A01
                sections: ["Bilanci > Bilancio preventivo"]
            """), TransparencySections.FileName, new Diagnostics());
        var server = new FakePortal(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Base + "trasparenzaamministrativa.aspx"] = index,
            [Base + "absences"] = "[Tassi di assenza I trimestre 2026]",
            [Base + "budgets"] = "[Bilancio preventivo 2026]",
        });
        var web = new PoliteFetcher(new HttpClient(server), new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var discoverer = new Discoverer(web, [new Lists(false)], TransparencySections.Parse(map!, Fixtures.Catalog())!, Fixtures.Catalog(), new DiscoveryOptions { MaxParallel = 1 }, () => Today, TextWriter.Null);
        var entry = new SurveyEntry { IstatCode = "071099", Name = "Esempio", Result = "known_platform", TransparencyPlatform = "apkappa-hypersic", TransparencyUrl = Base + "trasparenzaamministrativa.aspx" };
        var previous = new MunicipalityDiscovery
        {
            IstatCode = "071099",
            Name = "Esempio",
            Platform = "apkappa-hypersic",
            TransparencyUrl = entry.TransparencyUrl,
            DiscoveredAt = Today.AddDays(-9),
            ReaderVersion = 0,
            Datasets =
            [
                new DatasetDiscovery { Dataset = "A07", Outcome = "section_unreadable", SectionUrls = [Base + "absences"] },
                new DatasetDiscovery { Dataset = "A01", Outcome = "found", SectionUrls = [Base + "budgets"], Editions = [new DiscoveredEdition { Period = "2026" }] },
            ],
        };
        return (discoverer, server, entry, previous);
    }

    private const string BothSections = """<a href="absences">Tassi di assenza</a> <a href="budgets">Bilancio preventivo</a>""";

    [Theory]
    [InlineData(true)]  // the adapter reads more than it did
    [InlineData(false)] // the dataset was added since
    public async Task What_cannot_change_is_not_read_again(bool unreadable)
    {
        var (discoverer, server, entry, previous) = TwoSections(BothSections);
        var kept = previous.Datasets[1];
        if (!unreadable)
        {
            previous.Datasets.RemoveAt(0);
        }

        Assert.True(discoverer.CanReadInPart(entry, previous));
        var result = Assert.Single(await discoverer.RunAsync([entry], CancellationToken.None, inPart: _ => previous));

        Assert.Null(result.Problem);
        Assert.Contains(Base + "absences", server.Requested);
        Assert.DoesNotContain(Base + "budgets", server.Requested);
        Assert.Equal(("found", Today), (result.Datasets[0].Outcome, result.Datasets[0].ReadAt));
        Assert.Same(kept, result.Datasets[1]);
        Assert.Equal((previous.DiscoveredAt, 1), (result.DiscoveredAt, result.ReaderVersion)); // it is read whole when its turn comes, not later
        Assert.False(discoverer.ReaderImproved(result));
        Assert.False(discoverer.MissesDatasets(result));
    }

    [Fact]
    public async Task A_section_that_left_the_index_makes_the_municipality_due_whole()
    {
        var (discoverer, _, entry, previous) = TwoSections("""<a href="budgets">Bilancio preventivo</a>""");

        var result = Assert.Single(await discoverer.RunAsync([entry], CancellationToken.None, inPart: _ => previous));

        Assert.Contains("none of the sections was recognised", result.Problem);
        Assert.Equal(Today, result.DiscoveredAt);
    }

    [Fact]
    public void Only_a_reading_that_went_well_on_the_same_portal_is_completed_in_part()
    {
        var (discoverer, _, entry, previous) = TwoSections(BothSections);

        entry.TransparencyUrl = "https://new.example.it/trasparenza";
        Assert.False(discoverer.CanReadInPart(entry, previous));

        entry.TransparencyUrl = previous.TransparencyUrl;
        entry.TransparencyPlatform = "siscom";
        Assert.False(discoverer.CanReadInPart(entry, previous));

        entry.TransparencyPlatform = previous.Platform;
        previous.Problem = "transparency root: HTTP 503";
        Assert.False(discoverer.CanReadInPart(entry, previous));
    }

    [Theory]
    [InlineData(-1, 3)] // less time than a reading takes: after the three that say how long, no other whole one starts
    [InlineData(60, 5)]
    public async Task A_long_reading_does_not_start_when_the_time_is_almost_over(int minutesLeft, int whole)
    {
        var (discoverer, _, entry, previous) = TwoSections(BothSections);
        var entries = Enumerable.Range(1, 6).Select(i => new SurveyEntry { IstatCode = $"07109{i}", Name = "Esempio", Result = "known_platform", TransparencyPlatform = entry.TransparencyPlatform, TransparencyUrl = entry.TransparencyUrl }).ToList();

        var results = await discoverer.RunAsync(entries, CancellationToken.None, inPart: e => e.IstatCode == "071096" ? previous : null, left: () => TimeSpan.FromMinutes(minutesLeft));

        Assert.Equal(whole + 1, results.Count); // the one read in part is short: it always starts
        Assert.Contains(results, r => r.IstatCode == "071096");
    }
}
