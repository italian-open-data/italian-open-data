using System.Net;
using System.Text;
using ItalianOpenData.Discovery;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Loading;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Tests;

public class ComWebAdapterTests
{
    private const string Site = "https://www.comune.esempio.to.it";
    private const string Root = "/it-it/amministrazione-trasparente";
    private const string Budgets = Root + "/bilanci/bilancio-preventivo-e-consuntivo";

    // Excerpts of the two themes (December 2026).
    private static string New(string body) => $"""
        <html><head><meta name="generator" content="ComWeb - www.epublic.it"></head><body><a href="/it-it/download/menu-1">menu</a>
        <div class="container" id="main-container"><h1 data-element="page-name">Sezione</h1>{body}</div>
        <h2>Quanto sono chiare le informazioni su questa pagina?</h2><a href="/it-it/download/piede-2">piede</a></body></html>
        """;

    private static string Old(string body) => $"""
        <html><head><meta name="generator" content="ComWeb - www.epublic.it"></head><body>
        <main id="content" tabindex="-1"><h2 class="page-title">Sezione</h2>{body}<aside><h2 class="nav-title">Amministrazione trasparente</h2>
        <a href="{Root}/bilanci">Bilanci</a></aside></main></body></html>
        """;

    private static string Menu(string path, int active, params int[] years) =>
        string.Concat(years.Select(y => $"""<a class="dropdown-item list-item {(y == active ? " active" : "")}" href="{path}/{y}/#"><span>{y}</span></a>"""));

    private static string Documents(string cards) => $"""<section id="documenti"><h2 class="title-xlarge mb-3">Documenti</h2>{cards}</section>""";

    private static string NewCard(string heading, params string[] files) =>
        $"""<div class="card"><h3 class="card-header card-header-bg"><a id="1"></a>{heading}</h3><ul>{string.Concat(files)}</ul></div>""";

    private static string NewFile(string slug, string name, string info) =>
        $"""<li><a class="list-item border-0" href="/it-it/download/{slug}" title="download di {name}"><span class="ico-pdf"></span><span class="text">{name}</span><span class="font-xs text-muted">[{info}]</span></a></li>""";

    private static string On(string date) => $"""<abbr title="data pubblicazione">{date}</abbr>""";

    private static ComWebAdapter.Page Read(string path, string html, bool wholePage = false) => ComWebAdapter.Read(new Uri(Site + path), html, wholePage)!;

    [Fact]
    public void Reads_files_formats_and_dates_in_both_themes_and_only_from_the_section()
    {
        var recent = Read(Root + "/personale/tassi-di-assenza", New(Documents(NewCard("Tassi di assenza 1° trimestre 2025", NewFile("tassi-1", "Tassi.x", $".xls 12,5 Kb - {On("28/04/2025")} ")))));
        var older = Read(Root + "/personale/tassi-di-assenza", Old($"""
            <h3 class="detail-title">Documenti</h3><div class="card"><h4 class="card-header">Tassi di assenza 2025</h4><ul><li >
            <a href="/it-it/download/tassi-2" title="x"><span class="ico"></span>Prospetto</a><span class="ext">[.pdf 1,2 Mb - {On("02/01/2026")} - {On("03/02/2026")}]</span></li></ul></div>
            """));

        Assert.Equal(new ComWebAdapter.File($"{Site}/it-it/download/tassi-1", "Tassi.x", "XLS", new DateOnly(2025, 4, 28)), Assert.Single(Assert.Single(recent.Cards).Files));
        Assert.Equal(new ComWebAdapter.File($"{Site}/it-it/download/tassi-2", "Prospetto", "PDF", new DateOnly(2026, 1, 2)), Assert.Single(Assert.Single(older.Cards).Files));
        Assert.Equal("Prospetto · Tassi di assenza 2025", Assert.Single(ComWebAdapter.Publications([older])).Title);
        Assert.Null(ComWebAdapter.Read(new Uri(Site), "<html><body><div id=\"content\"><h2>Documenti</h2></div></body></html>"));
    }

    [Fact]
    public void The_menu_year_completes_a_title_without_one_unless_the_file_is_listed_under_many()
    {
        const string Path = Root + "/personale/tassi-di-assenza";
        ComWebAdapter.Page Of(int year, params string[] files) => Read(Path, New(Menu(Path, year, 2025, 2024) + Documents(NewCard("I TRIMESTRE", files))));

        var titles = ComWebAdapter.Publications([
            Of(2025, NewFile("a", "Prospetto", ".pdf 1 Kb"), NewFile("b", "Dati 2023", ".pdf 1 Kb"), NewFile("c", "Regolamento", ".pdf 1 Kb")),
            Of(2024, NewFile("c", "Regolamento", ".pdf 1 Kb"))]).Select(p => p.Title);

        Assert.Equal(["Prospetto · I TRIMESTRE · 2025", "Dati 2023 · I TRIMESTRE", "Regolamento · I TRIMESTRE"], titles);
    }

    [Fact]
    public void A_menu_that_reaches_years_to_come_says_nothing_about_the_data()
    {
        const string Path = Root + "/pagamenti-dell-amministrazione/dati-sui-pagamenti";
        var page = Read(Path, New(Menu(Path, 2025, DateTime.UtcNow.Year + 4, 2025) + Documents(NewCard("Pagamenti", NewFile("a", "Elenco", ".pdf 1 Kb")))));

        Assert.Equal("Elenco · Pagamenti", Assert.Single(ComWebAdapter.Publications([page])).Title);
    }

    [Fact]
    public void A_budget_card_is_one_publication_of_the_year_its_files_say()
    {
        var page = Read(Budgets, New(Menu(Budgets, 2026, 2026, 2025) + Documents(
            NewCard("Bilancio di Previsione", NewFile("a", "Bilancio_di_previsione_2026_2028", $".pdf 1 Kb - {On("03/01/2026")} "), NewFile("b", "All.b - fondo pluriennale vincolato 2027", ".pdf 1 Kb"))
            + NewCard("Conto Consuntivo", NewFile("c", "All. d) Entrate", $".pdf 1 Kb - {On("06/05/2026")} ")))));

        var items = ComWebAdapter.Publications([page]);

        Assert.Equal(["Bilancio di Previsione 2026", "Conto Consuntivo 2025"], items.Select(i => i.Title.Replace(" ·", "")));
        Assert.Equal(2, items[0].Documents.Count);
    }

    [Theory]
    [InlineData("Conto Consuntivo", "Rendiconto 2025 Approvato con D.C.C. n. 10/2026", "19/06/2026", 2026, 2025)]
    [InlineData("Conto Consuntivo", "Allegato", "19/06/2026", 2025, 2025)] // published after the menu's year: the menu is the year of the accounts
    [InlineData("Conto Consuntivo", "Allegato", "19/06/2026", 2026, 2025)] // within it: the menu is the year of publication
    [InlineData("Conto Economico", "Allegato", "19/06/2026", 2026, 2025)]
    [InlineData("Bilancio di Previsione", "Bilancio 2026/2028", "20/12/2025", 2025, 2026)]
    [InlineData("Bilancio di Previsione", "Parere Revisore", "11/02/2025", 2025, 2025)]
    public void The_year_of_a_budget(string heading, string file, string published, int menu, int expected) =>
        Assert.Equal(expected, ComWebAdapter.BudgetYear(heading, [new("u", file, "PDF", DateOnly.ParseExact(published, "dd/MM/yyyy"))], menu));

    [Fact]
    public void Grants_are_counted_and_never_named()
    {
        const string Path = Root + "/sovvenzioni-contributi-sussidi-vantaggi-economici/atti-di-concessione";
        var page = Read(Path, New(Menu(Path, 2025, 2025) + $"""
            <section id="tabella"><h2>Tabella</h2><table id="table-AttiConcessione" class="table"><thead><tr><th>Beneficiario</th></tr></thead><tbody>
            <tr><th>ROSSI MARIO</th><td><a href="{Path}/contributo-rossi-1">CONTRIBUTO ROSSI</a></td></tr><tr><th>VERDI ANNA</th><td></td></tr></tbody></table></section>
            """));

        var items = ComWebAdapter.Publications([page]);

        Assert.Equal(["Atti di concessione 2025", "Atti di concessione 2025"], items.Select(i => i.Title));
        Assert.All(items, i => Assert.Equal(("Atti di concessione 2025", "HTML"), (Assert.Single(i.Documents).Name, i.Documents[0].Format)));
    }

    [Fact]
    public async Task Reads_other_years_subsections_and_the_town_plan_page()
    {
        const string Payments = Root + "/pagamenti-dell-amministrazione/indicatore-di-tempestivita-dei-pagamenti";
        const string Plan = Root + "/pianificazione-e-governo-del-territorio";
        var site = new FakeSite(new()
        {
            [Payments] = New($"""<h2>Obblighi normativi</h2><ul><li><a href="{Payments}/itp">Indicatore di tempestivit&#224;</a></li><li><a href="https://www.mite.gov.it/">Ministero</a></li></ul>"""),
            [Payments + "/itp"] = New(Menu(Payments + "/itp", 2025, 2025, 2024) + Documents(NewCard("III trimestre", NewFile("a", "ITP", ".pdf 1 Kb")))),
            [Payments + "/itp/2024/"] = New(Menu(Payments + "/itp", 2024, 2025, 2024) + Documents(NewCard("IV trimestre", NewFile("b", "ITP", ".pdf 1 Kb")))),
            [Plan] = Old($"""<h3 class="detail-title">Sezioni collegate</h3><ul><li><a href="/it-it/servizi/prgc-1">Piano Regolatore (PRGC) <span>(Apre il link in una nuova scheda)</span></a></li></ul>"""),
            ["/it-it/servizi/prgc-1"] = Old("""<h3>Documenti - Normativa</h3><a href="/it-it/download/tav">Tavola 1</a> <span class="ext">[.zip 3 Mb]</span><a href="/it-it/download/ter">Termini e condizioni di servizio</a> <span class="ext">[.pdf 3 Mb]</span>"""),
        });
        using var client = new HttpClient(site);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var adapter = new ComWebAdapter();

        var payments = await adapter.ReadSectionAsync(web, new Uri(Site + Payments), site.Pages[Payments], CancellationToken.None);
        var plan = await adapter.ReadSectionAsync(web, new Uri(Site + Plan), site.Pages[Plan], CancellationToken.None);

        Assert.Equal(["ITP · III trimestre · Indicatore di tempestività · 2025", "ITP · IV trimestre · Indicatore di tempestività · 2024"], payments.Items.Select(i => i.Title));
        Assert.Equal(("Tavola 1 · Piano Regolatore (PRGC)", "ZIP"), (Assert.Single(plan.Items).Title, plan.Items[0].Documents[0].Format));
        Assert.Null(payments.Note);
    }

    [Theory]
    [InlineData(Root, "#elencoDocumenti")]
    [InlineData("/it-it/amministrazione/amministrazione-trasparente", "#2026")]
    public async Task Job_competitions_are_read_from_the_list_of_each_year(string root, string mark)
    {
        const string Header = "Data di pubblicazione;Data di scadenza;Oggetto;Tipologia;Categoria;Stato;CIG;Link BDNCP;Note;Gara deserta;Esito;Allegati;Link\r\n", Ids = "-128878-2-896-f10f5fcd3f648648d8f8911bab93874a";
        var calls = root + "/bandi-di-concorso";
        var site = new FakeSite(new()
        {
            [calls] = New($"""<h2>Elenco bandi di concorso</h2>{string.Concat(new[] { 2026, 2025, 2021 }.Select(y => $"<a class=\"dropdown-item\" href=\"{calls}/{y}{mark}\"><span>{y}</span></a>"))}<p>Nessun bando di concorso in pubblicazione</p>"""),
            ["/it-it/csv/concorsi/2026"] = Header,
            ["/it-it/csv/concorsi/2025"] = Header + $"07/03/2025;22/03/2025 ore 12:00;\"Bando di concorso, per esami, per l&#39;assunzione\r\n\";Bandi di concorso;;Terminato;;;;NO;{Site}/it-it/download/esito{Ids};\"{Site}/it-it/download/bando-di-concorso{Ids}\r\n{Site}/it-it/download/graduatoria-finale{Ids}\r\n\";https://elsewhere.example/\r\n",
        });
        using var client = new HttpClient(site);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });

        var listing = await new ComWebAdapter().ReadSectionAsync(web, new Uri(Site + calls), site.Pages[calls], CancellationToken.None);

        var item = Assert.Single(listing.Items);
        Assert.Equal(("Bando di concorso, per esami, per l'assunzione", new DateOnly(2025, 3, 7)), (item.Title, item.PublishedOn));
        Assert.Equal(["bando di concorso", "graduatoria finale"], item.Documents.Select(d => d.Name));
        var repository = RepoPaths.FindRoot(AppContext.BaseDirectory)!;
        var target = TransparencySections.Load(repository, RepositoryLoader.LoadCatalog(repository, new Diagnostics())!, new Diagnostics())!.Targets.Single(t => t.Dataset == "A32");
        Assert.Equal([$"{Site}/it-it/download/bando-di-concorso{Ids}"], item.Documents.Where(d => target.AcceptsFile(item.Title, d, 2)).Select(d => d.Url)); // never the ranking list

        site.Pages["/it-it/csv/concorsi/2025"] = "<html>errore</html>"; // unread is not empty
        Assert.False((await new ComWebAdapter().ReadSectionAsync(web, new Uri(Site + calls), site.Pages[calls], CancellationToken.None)).Recognised);
    }

    private sealed class FakeSite(Dictionary<string, string> pages) : HttpMessageHandler
    {
        public Dictionary<string, string> Pages { get; } = pages;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(Pages.TryGetValue(request.RequestUri!.AbsolutePath, out var html)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(html, Encoding.UTF8, "text/html"), RequestMessage = request }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request });
    }
}
