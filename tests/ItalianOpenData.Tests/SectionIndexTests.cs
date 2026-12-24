using System.Net;
using System.Net.Http.Headers;
using System.Text;
using ItalianOpenData.Discovery;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Survey;
using ItalianOpenData.Web;

namespace ItalianOpenData.Tests;

/// <summary>Sites of no known vendor, read by comparing each section with the index of the sections (December 2026).</summary>
public class SectionIndexTests
{
    private const string Site = "https://www.comune.esempio.it";

    private const string Menu = """
        <ul><li><a href="/trasparenza/tassi-di-assenza">Tassi di assenza</a></li><li><a href="/trasparenza/dotazione-organica/">Dotazione organica</a></li>
        <li><a href="/trasparenza/dati-pagamenti">Dati sui pagamenti</a></li><li><a href="/media/guida.pdf">Guida ai servizi</a></li></ul>
        """;

    private sealed class Pages(Dictionary<string, string> pages) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.PathAndQuery;
            Asked.Add(path);
            var found = pages.TryGetValue(path, out var html);
            var content = new StringContent(html ?? "", Encoding.UTF8, "text/html");
            if (html == "%PDF")
            {
                content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            }

            return Task.FromResult(new HttpResponseMessage(found ? HttpStatusCode.OK : HttpStatusCode.NotFound) { RequestMessage = request, Content = content });
        }
    }

    private static async Task<(SectionListing Listing, List<string> Asked)> Read(string content, Dictionary<string, string>? others = null)
    {
        var handler = new Pages(others ?? []);
        using var client = new HttpClient(handler);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        ITransparencyAdapter adapter = new SectionIndexAdapter();
        var index = new WebPage(true, new Uri(Site + "/trasparenza"), 200, $"<html><body>{Menu}</body></html>", null);
        var listing = await adapter.ReadSectionAsync(web, index, new Uri(Site + "/trasparenza/tassi-di-assenza"), Page(content), CancellationToken.None);
        return (listing, handler.Asked);
    }

    private static string Page(string content) => $"<html><body>{Menu}<h1>Tassi di assenza</h1>{content}<footer><a href=\"/note-legali\">Note legali</a></footer></body></html>";

    private static IEnumerable<(string Title, string Url, string? Format)> Flat(SectionListing listing) =>
        listing.Items.SelectMany(i => i.Documents.Select(d => (i.Title, d.Url.Replace(Site, "", StringComparison.Ordinal), d.Format)));

    [Fact]
    public async Task What_the_index_already_links_is_the_menu_and_the_rest_is_the_section()
    {
        var (listing, asked) = await Read("""<a href="/files/tassi-1-2026.pdf">I trimestre 2026</a> 12/04/2026 <a href="https://cloud.altrosito.it/t2.xlsx?dl=1">II trimestre 2026</a>""");

        Assert.Equal([("I trimestre 2026", "/files/tassi-1-2026.pdf", "PDF"), ("II trimestre 2026", "https://cloud.altrosito.it/t2.xlsx?dl=1", "XLSX")], Flat(listing));
        Assert.Equal(new DateOnly(2026, 4, 12), listing.Items[0].PublishedOn);
        Assert.DoesNotContain(asked, a => a != "/robots.txt"); // neither the menu nor the footer is opened
    }

    [Fact]
    public async Task Subsections_and_publications_give_their_name_to_files_that_only_say_download()
    {
        var (listing, _) = await Read("""<a href="/trasparenza/tassi-di-assenza/anno-2026">Anno 2026</a>""", new()
        {
            ["/trasparenza/tassi-di-assenza/anno-2026"] = Page("""<a href="/trasparenza">Indice</a><a href="/documenti/77">Secondo trimestre</a>"""),
            ["/documenti/77"] = Page("""<a href="/allegati/download/9">Scarica il file</a> (PDF 77 KB)"""),
        });

        Assert.Equal([("Secondo trimestre · Anno 2026", "/allegati/download/9", "PDF")], Flat(listing));
    }

    [Fact]
    public async Task An_address_that_serves_a_file_in_the_place_of_a_page_is_the_file()
    {
        var (listing, _) = await Read("""<a href="/documento/24864595">Tassi di assenza 2025</a>""", new() { ["/documento/24864595"] = "%PDF" });

        Assert.Equal([("Tassi di assenza 2025", "/documento/24864595", "PDF")], Flat(listing));
    }

    [Fact]
    public async Task One_address_that_serves_a_file_tells_of_the_others_like_it()
    {
        var (listing, asked) = await Read(string.Concat(Enumerable.Range(1, 30).Select(n => $"<a href=\"/atto/{n}\">Allegato {n}</a>")), new() { ["/atto/1"] = "%PDF" });

        Assert.Equal(30, listing.Items.Count);
        Assert.Single(asked, a => a.StartsWith("/atto/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Laws_and_guidelines_of_other_institutions_are_not_publications()
    {
        var (listing, _) = await Read("""
            <a href="https://www.anticorruzione.it/docs/Del.1310.2016.pdf">Scarica le linee guida</a><a href="/leggi/dlgs33.pdf">D.Lgs. 33/2013</a>
            <a href="/r/17">Riferimenti (Tassi di assenza)</a><a href="/tassi.pdf">Tassi 2026</a>
            """);

        Assert.Equal(["Tassi 2026"], Flat(listing).Select(f => f.Title));
    }

    [Fact]
    public async Task A_tree_of_documents_loaded_after_the_page_is_read_by_the_request_the_page_makes()
    {
        var (listing, _) = await Read("<div class=\"document-browser-root-40 block\"><h2>Documenti</h2></div>", new()
        {
            ["/folder-content/40"] = """{"path":[{"id":"40","nome":"Tassi di assenza"}],"subfolders":[{"id":"416","nome":"2026","weight":0}],"files":[{"id":"9","nome":"Nota & guida","mime_type":"text/plain"}]}""",
            ["/folder-content/416"] = """{"path":[],"subfolders":[],"files":[{"id":"1201","nome":"III trimestre","mime_type":"application/pdf"}]}""",
        });

        Assert.Equal([("Nota & guida", "/media/9/download", null), ("III trimestre · 2026", "/media/1201/download", "PDF")], Flat(listing));
        Assert.Null(SectionIndexAdapter.FolderLinks("<html>"));
        Assert.Null(SectionIndexAdapter.FolderLinks("""{"message":"too many requests"}"""));
        Assert.Equal(string.Empty, SectionIndexAdapter.FolderLinks("""{"path":[],"subfolders":[],"files":[]}"""));
    }

    [Fact]
    public async Task A_link_named_like_another_section_is_the_menu()
    {
        var (listing, asked) = await Read("""
            <a href="/trasparenza/patrimonio-immobiliare">Patrimonio immobiliare</a><a href="/altro/12">Contrattazione integrativa</a>
            <a href="/trasparenza/tassi-di-assenza/personale">Personale</a><a href="/anno/2026">Anno 2026</a>
            """, new() { ["/trasparenza/tassi-di-assenza/personale"] = Page("<a href=\"/p.pdf\">Assenze 2026</a>"), ["/anno/2026"] = Page("<a href=\"/a.pdf\">Assenze</a>") });

        Assert.Equal(["Assenze 2026 · Personale", "Assenze · Anno 2026"], Flat(listing).Select(f => f.Title));
        Assert.DoesNotContain("/altro/12", asked);
        Assert.DoesNotContain("/trasparenza/patrimonio-immobiliare", asked);
    }

    [Theory]
    [InlineData("<div class=\"document-browser-root-40\"></div>")]
    [InlineData("<a href=\"/anno/2026\">Anno 2026</a>")]
    [InlineData("<span data-big-pipe-placeholder-id=\"x\"></span>", "in pieces")]
    public async Task A_section_whose_pages_do_not_answer_is_never_said_empty(string content, string why = "HTTP 404")
    {
        var (listing, _) = await Read(content);

        Assert.False(listing.Recognised);
        Assert.Contains(why, listing.Note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_section_that_sends_to_another_site_is_not_empty_but_not_read()
    {
        var (listing, _) = await Read("<h1>Pianificazione</h1><a href=\"https://edilizia.example.org/piani.html\">Strumenti urbanistici</a>");

        Assert.False(listing.Recognised);
        Assert.Contains("edilizia.example.org", listing.Note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<h1>Pianificazione</h1><a href=\"https://www.facebook.com/sharer/sharer.php?u=x\">Facebook</a>")]
    [InlineData("<h1>Pianificazione</h1><a href=\"https://www.normattiva.it/uri-res/N2Ls?urn=1\">Il decreto</a>")]
    [InlineData("<h1>Pianificazione</h1><a href=\"https://eur-lex.europa.eu/legal-content/IT/TXT/?uri=x\">Il regolamento</a>")]
    public async Task Share_buttons_and_laws_leave_a_section_empty(string content) => Assert.True((await Read(content)).Listing.Recognised);

    [Fact]
    public async Task A_link_with_the_name_of_the_section_leads_to_its_list()
    {
        var (listing, asked) = await Read("<a href=\"/concessioni\">Tassi di assenza</a>", new()
        {
            ["/concessioni"] = Page("<h1>Concessioni</h1><table><tr><th>Anno</th><th>Importo</th></tr><tr><td>2025</td><td>10 <a href=\"/node/1\">[...]</a></td></tr><tr><td>2024</td><td>20</td></tr></table>"),
        });

        Assert.Contains("/concessioni", asked);
        Assert.DoesNotContain("/node/1", asked);
        Assert.Equal("HTML", Assert.Single(Flat(listing)).Format);
    }

    [Fact]
    public async Task The_export_that_starts_a_job_on_the_server_is_not_asked()
    {
        var (_, asked) = await Read("<a href=\"/csv-download/111/atti/d4y\">Esporta</a><a href=\"/a.pdf\">Atti 2026</a>");

        Assert.Empty(asked);
    }

    [Fact]
    public async Task A_title_with_a_year_above_the_files_says_what_they_are()
    {
        var (listing, _) = await Read("""
            <h2>Bilancio di previsione 2026-2028</h2><a href="/a.pdf">Allegato A) bilancio 2026-2028</a><a href="/b.pdf">Nota integrativa</a><a href="/c.pdf">Delibera n. 50/2025</a>
            <h2>Rendiconto 2025</h2><a href="/atti/12">Relazione</a><h2>Documenti</h2><a href="/d.pdf">Regolamento</a><h3>Obblighi del decreto legislativo 33/2013</h3><a href="/e.pdf">Elenco</a>
            """, new() { ["/atti/12"] = Page("<a href=\"/f.pdf\">Scarica</a>") });

        Assert.Equal(["Allegato A) bilancio 2026-2028 · Bilancio di previsione 2026-2028", "Nota integrativa · Bilancio di previsione 2026-2028", "Delibera n. 50/2025", "Regolamento", "Elenco", "f.pdf · Relazione · Rendiconto 2025"], Flat(listing).Select(f => f.Title));
    }

    [Fact]
    public async Task Small_folders_do_not_use_up_the_pages_of_a_section()
    {
        var others = new Dictionary<string, string> { ["/folder-content/1"] = Tree(string.Join(',', Enumerable.Range(10, 4).Select(i => Folder(i, $"Anno {2010 + i}")))) };
        for (var year = 10; year < 14; year++)
        {
            others[$"/folder-content/{year}"] = Tree(string.Join(',', Enumerable.Range(0, 4).Select(k => Folder((year * 10) + k, $"Documento {k}"))));
            for (var k = 0; k < 4; k++)
            {
                others[$"/folder-content/{(year * 10) + k}"] = Tree(string.Empty, Folder((year * 100) + k, "Atto"));
            }
        }

        var (listing, _) = await Read("<div class=\"document-browser-root-1\"></div>", others);

        Assert.Equal(16, listing.Items.Count);

        static string Folder(int id, string name) => $"{{\"id\":\"{id}\",\"nome\":\"{name}\"}}";
        static string Tree(string folders, string files = "") => $"{{\"subfolders\":[{folders}],\"files\":[{files}]}}";
    }

    [Fact]
    public async Task The_menu_under_another_folder_is_still_the_menu()
    {
        var (listing, asked) = await Read("<a href=\"/altrove/trasparenza/dati-pagamenti\">Dati sui pagamenti</a><a href=\"/altrove/media/guida.pdf\">Guida ai servizi</a><a href=\"/a.pdf\">Tassi 2026</a>");

        Assert.Equal(["Tassi 2026"], Flat(listing).Select(f => f.Title));
        Assert.Empty(asked);
    }

    [Fact]
    public async Task Attachments_and_addresses_of_the_second_asmenet_portal_are_read()
    {
        var (listing, asked) = await Read("<a href=\"&sol;x&sol;&quest;voceamt&equals;9\">Anno 2026</a><a href=\"/x/?event=vediAllegato&id=Jv\">Tabella_2024.pdf</a>");

        Assert.Contains("/x/?voceamt=9", asked);
        Assert.Equal([("Tabella_2024.pdf", "/x/?event=vediAllegato&id=Jv", "PDF")], Flat(listing));
    }

    [Fact]
    public async Task Tools_of_the_site_people_and_pages_of_the_list_are_not_opened()
    {
        var (_, asked) = await Read("""
            <a href="/trasparenza/tassi-di-assenza?print=1">Tassi 2026 da stampare</a><a href="/argomenti/personale">Personale comunale</a>
            <a href="/trasparenza/tassi-di-assenza?page=2">2</a><a href="/albo-pretorio/12">Atti</a><a href="/cv/7">Curriculum Mario Rossi</a>
            """);

        Assert.DoesNotContain(asked, a => a != "/robots.txt");
    }

    [Fact]
    public async Task Figures_written_in_the_page_make_the_page_the_publication()
    {
        var (listing, _) = await Read("""<a href="/t/2026">Assenze 2026</a>""", new()
        {
            ["/t/2026"] = Page("<table><tr><th>Ufficio</th><th>%</th></tr><tr><td>Tributi</td><td>3</td></tr><tr><td>Anagrafe</td><td>4</td></tr></table>"),
        });

        Assert.Equal([("Assenze 2026", "/t/2026", "HTML")], Flat(listing));
    }

    [Fact]
    public async Task Nothing_found_is_empty_unless_the_page_embeds_something()
    {
        var (says, _) = await Read("<p>Non ci sono contenuti in questa sezione.</p>");
        var (title, _) = await Read("<p>Aggiornato il 05/09/2026</p>");
        var (silent, _) = await Read("<iframe src=\"https://app.altrosito.it/assenze\"></iframe>");

        Assert.True(says.Recognised);
        Assert.Empty(says.Items);
        Assert.True(title.Recognised);
        Assert.Empty(title.Items);
        Assert.False(silent.Recognised);
        Assert.Contains("no file", silent.Note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_more_pages_than_the_budget_are_read_and_the_latest_come_first()
    {
        var years = Enumerable.Range(2010, 17).ToList();
        var (listing, asked) = await Read(string.Concat(years.Select(y => $"<a href=\"/anni/{y}\">Anno {y}</a>")),
            years.ToDictionary(y => $"/anni/{y}", y => Page($"<a href=\"/f/{y}.pdf\">Tassi</a>")));

        Assert.Equal(SectionIndexAdapter.MaxFirstPages, asked.Count(a => a.StartsWith("/anni/", StringComparison.Ordinal)));
        Assert.Contains("/anni/2026", asked);
        Assert.DoesNotContain("/anni/2010", asked);
        Assert.Equal("7 older or minor subsections not read", listing.Note);
    }

    [Theory]
    [InlineData("Bilanci|Personale|Performance|Organizzazione|Opere pubbliche", true)]
    [InlineData("Bilanci|Personale|Performance", false)]
    [InlineData("Tassi di assenza|Dotazione organica|Dati sui pagamenti", true)]
    public void An_index_is_told_by_the_sections_it_lists_on_its_own_site(string names, bool index)
    {
        var html = string.Concat(names.Split('|').Select((n, i) => $"<a href=\"/t/{i}\">{n}</a>"));
        Assert.Equal(index, Surveyor.IsLawIndex(html, new Uri(Site)));
        Assert.False(Surveyor.IsLawIndex(html, new Uri("https://altro.esempio.it")) && !index);
        Assert.False(Surveyor.IsLawIndex(html.Replace("/t/", "https://portale.altrosito.it/", StringComparison.Ordinal), new Uri(Site)));
    }

    [Fact]
    public void A_section_is_known_by_its_address_when_the_link_says_more_than_its_name()
    {
        Assert.Equal("tassi di assenza", SectionNames.FromAddress(new Uri(Site + "/amm-trasparente/tassi-di-assenza/")));
        Assert.Equal("bilanci", SectionNames.FromAddress(new Uri(Site + "/it/page/bilanci-11")));
        Assert.Equal("pagamenti dell amministrazione", SectionNames.FromAddress(new Uri(Site + "/section/pagamenti-dellamministrazione/")));
        Assert.True(Surveyor.IsLawIndex("""
            <a href="/s/personale/">04 12 pubblicazioni Personale</a><a href="/s/bilanci/">Bilanci Vai</a><a href="/s/performance/">Vuota</a>
            <a href="/s/organizzazione/">Uffici e organi</a><a href="/s/opere-pubbliche/">17 Opere</a>
            """, new Uri(Site)));
    }

    [Theory]
    [InlineData("Esempio", "/at/esempio")]
    [InlineData("Persico", null)]
    public void On_the_site_of_a_union_only_the_page_of_the_municipality_is_followed(string name, string? expected)
    {
        var page = new Uri(Site + "/trasparenza/");
        var links = HtmlLinks.Anchors("""
            <a href="/trasparenza">Amministrazione trasparente</a><a href="/at/altro">Amministrazione Trasparente del Comune di Altro</a>
            <a href="/at/esempio">Amministrazione Trasparente del Comune di Esempio</a>
            """, page).ToList();

        Assert.Equal(expected, Surveyor.OwnIndexLink(links, page, name)?.AbsolutePath);
    }

    [Fact]
    public void With_and_without_www_a_site_is_the_same_and_a_share_button_leads_nowhere()
    {
        Assert.True(HtmlLinks.SameSite("www.comune.esempio.it", "comune.esempio.it"));
        Assert.False(HtmlLinks.SameSite("trasparenza.comune.esempio.it", "comune.esempio.it"));
        var links = HtmlLinks.Anchors("<a href=\"https://www.facebook.com/sharer.php?u=https://x.it/amministrazione-trasparente\">F</a><a href=\"https://at.esempio.it/trasparenza\">Continua</a>", new Uri(Site)).ToList();
        Assert.Equal([true, false], links.Select(HtmlLinks.IsShare));
    }

    [Fact]
    public void A_script_half_inside_a_comment_does_not_take_the_page_with_it()
    {
        var links = HtmlLinks.Anchors("""
            <!-- script async src="https://www.esempio.it/tag.js"></script><script>var a = 1;</script-->
            <a href="/trasparenza">Amministrazione trasparente</a><!-- <a href="/vecchia">Amministrazione trasparente</a> --><script>var b = 2;</script>
            """, new Uri(Site));

        Assert.Equal("/trasparenza", Assert.Single(links).Url.AbsolutePath);
    }

    [Fact]
    public void Sections_named_after_the_municipality_keep_their_name()
    {
        Assert.Equal("personale", SectionNames.Normalize("Personale del Comune di Persico Dosimo"));
        Assert.Equal("pagamenti dell amministrazione", SectionNames.Normalize("Pagamenti dell'amministrazione Comune di Persico Dosimo"));
        Assert.Equal("comune di esempio", SectionNames.Normalize("Comune di Esempio"));
    }
}
