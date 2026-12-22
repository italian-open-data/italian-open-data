using System.Net;
using System.Text;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Web;

namespace ItalianOpenData.Tests;

public class OpenCityAdapterTests
{
    private const string Site = "https://www.comune.esempio.tn.it";

    private static readonly Uri Budget = new($"{Site}/Amministrazione-Trasparente/Bilanci/Bilancio-preventivo-e-consuntivo");

    // Shapes of the API's answers (December 2026), cut to what the adapter reads.
    private static string Hit(string kind, int id, int node, string path, string name, string data, string alias = "x") => $$$"""
        {"metadata":{"id":{{{id}}},"classIdentifier":"{{{kind}}}","mainNodeId":{{{node}}},"published":"2025-01-10T09:00:00+01:00","modified":"2026-02-03T09:00:00+01:00",
          "name":{"ger-DE":"Deutsch","ita-IT":"{{{name}}}"},"assignedNodes":[{"id":{{{node}}},"depth":3,"path_string":"{{{path}}}"}]},
         "data":{"ger-DE":{},"ita-IT":{{{data}}} },"extradata":{"ita-IT":{"urlAlias":"/Amministrazione-Trasparente/{{{alias}}}"} } }
        """;

    private static string Answer(int total, params string[] hits) => $$"""{"query":"q","nextPageQuery":null,"totalCount":{{total}},"searchHits":[{{string.Join(',', hits)}}],"facets":[]}""";

    private static OpenCityAdapter.SectionContents Read(params string[] hits) =>
        OpenCityAdapter.Read(OpenCityAdapter.Hits(Answer(hits.Length, hits))!.Value.Hits, 41, Budget);

    [Fact]
    public void A_content_takes_every_file_whatever_the_field_on_the_municipalitys_site()
    {
        var item = Assert.Single(Read(
            Hit("pagina_trasparenza", 1, 41, "/1/2/38/41/", "Bilancio preventivo e consuntivo", "{}"),
            Hit("pagina_trasparenza", 2, 42, "/1/2/38/41/42/", "Bilancio preventivo", "{}"),
            Hit("document", 3, 50, "/1/2/38/41/42/50/", "Bilancio 2026-2028", """
                {"publication_start_time":"2026-01-15T00:00:00+01:00","image":[{"filename":"foto","url":"https://x.it/foto.jpg"}],
                 "file":{"filename":"Bilancio","url":"http://esempio.pnrr.comunweb.it/content/download/9/99/1/Bilancio+2026.pdf"},
                 "attachments":[{"filename":"Nota","url":"https://esempio.opencityitalia.it/ocmultibinary/download/9/98/1/ab.pdf/file/nota.xlsx","displayName":"Nota"}]}
                """)).Items);

        Assert.Equal("Bilancio 2026-2028 · Bilancio preventivo", item.Title);
        Assert.Equal(new DateOnly(2026, 1, 15), item.PublishedOn);
        Assert.Equal(new DateOnly(2026, 2, 3), item.ModifiedOn);
        Assert.Equal([$"{Site}/content/download/9/99/1/Bilancio+2026.pdf", $"{Site}/ocmultibinary/download/9/98/1/ab.pdf/file/nota.xlsx"], item.Documents.Select(d => d.Url));
        Assert.Equal(["PDF", "XLSX"], item.Documents.Select(d => d.Format));
    }

    [Fact]
    public void Folders_and_classes_say_what_a_short_name_does_not()
    {
        var titles = Read(
            Hit("folder", 1, 60, "/1/2/38/41/60/", "Anno 2025", "{}"),
            Hit("file", 2, 61, "/1/2/38/41/60/61/", "1^ trimestre", """{"file":{"filename":"a","url":"/content/download/1/2/1/a.pdf"}}"""),
            Hit("bilancio_di_previsione", 3, 62, "/1/2/38/41/62/", "Bilancio del 2020 - 2022", """{"dup":{"filename":"DUP","url":"/content/download/3/4/1/dup.pdf"}}"""),
            Hit("rendiconto", 4, 63, "/1/2/38/41/63/", "Anno 2019", "{}")).Items.Select(i => i.Title);

        Assert.Equal(["1^ trimestre · Anno 2025", "Bilancio del 2020 - 2022 · Bilancio di previsione", "Anno 2019 · Rendiconto"], titles);
    }

    [Fact]
    public void Files_linked_in_the_text_of_a_page_or_a_note_are_publications()
    {
        var items = Read(
            Hit("pagina_trasparenza", 1, 41, "/1/2/38/41/", "Dati sui pagamenti", """{"contenuto_obbligo":"<p><a href=\"http://www.normattiva.it/uri-res/N2Ls?urn\">norma</a><a href=\"/content/download/5/6/file/Pagamenti3trimestre2025.pdf\">3° trimestre 2025</a></p>"}"""),
            Hit("nota_trasparenza", 2, 70, "/1/2/38/41/70/", "", """{"testo_nota":"<a href='x'>no</a><a href=\"/content/download/5/7/file/x.ods\">2° trimestre 2025</a><a href=\"https://docs.google.com/spreadsheets/d/1/edit\">Anno 2026</a><a href=\"https://www.comune.esempio.tn.it/Media/Files/Scheda-norma-C.37\">pagina</a>"}""")).Items;

        Assert.Equal(["3° trimestre 2025", "2° trimestre 2025", "Anno 2026"], items.Select(i => i.Title));
        Assert.Equal(["PDF", "ODS", null], items.Select(i => i.Documents[0].Format));
    }

    [Fact]
    public void A_grant_gives_its_year_and_never_its_beneficiary()
    {
        var read = Read(
            Hit("sovvenzione_contributo", 1, 80, "/1/2/38/41/80/", "Contributo a MARIO ROSSI", """
                {"titolo":"Contributo a MARIO ROSSI","nome_e_cognome_del_beneficiario":"MARIO ROSSI","estremi_del_provvedimento":"Delibera n. 12 del 28.11.2023","importo":"100"}
                """),
            Hit("public_person", 2, 81, "/1/2/38/41/81/", "Maria Bianchi", """{"dichiarazione":[{"filename":"cv","url":"/content/download/1/1/1/cv.pdf"}]}"""));

        var grant = Assert.Single(read.Items);
        Assert.Equal("Atti di concessione 2023", grant.Title);
        Assert.Equal(["JSON", "HTML"], grant.Documents.Select(d => d.Format));
        Assert.DoesNotContain("ROSSI", string.Join(' ', grant.Documents.Select(d => d.Name + d.Url)), StringComparison.Ordinal);
    }

    [Fact]
    public void Links_lead_to_a_content_of_the_site_to_a_file_or_elsewhere()
    {
        var read = Read(
            Hit("link", 1, 90, "/1/2/38/41/90/", "PIAO 2025/2027", """{"internal_location":[{"id":3313,"classIdentifier":"document"}]}"""),
            Hit("link", 2, 91, "/1/2/38/41/91/", "Conto annuale 2024", """{"location":"https://www.example.org/conto2024.pdf"}"""),
            Hit("link", 3, 92, "/1/2/38/41/92/", "Atti di concessione", """{"location":"https://servizi.example.org/atti/"}"""),
            Hit("link", 4, 93, "/1/2/38/41/93/", "Fattori inquinanti", """{"location":null,"internal_location":[]}"""),
            Hit("link", 5, 94, "/1/2/38/41/94/", "Si rimanda ad altra sezione", """{"location":"https://www.esempio.opencityitalia.it/Amministrazione-Trasparente/Altri-contenuti"}"""));

        Assert.Equal((3313, "PIAO 2025/2027"), (read.Internal[0].Id, read.Internal[0].Title));
        Assert.Equal("https://www.example.org/conto2024.pdf", Assert.Single(read.Items).Documents[0].Url);
        Assert.Equal(["servizi.example.org"], read.Hosts);
        Assert.Equal([("/Amministrazione-Trasparente/Altri-contenuti", "Si rimanda ad altra sezione")], read.Paths);
    }

    [Fact]
    public void A_dataset_of_the_site_is_its_page_in_the_formats_it_declares()
    {
        var item = Assert.Single(Read(Hit("dataset", 1, 95, "/1/2/38/41/95/", "Tassi di Assenza Anno 2026", """{"format":["CSV"],"csv_resource":{"apiEnabled":false}}""", "Personale/Tassi-2026")).Items);

        Assert.Equal(($"{Site}/Amministrazione-Trasparente/Personale/Tassi-2026", "CSV"), (item.Documents[0].Url, item.Documents[0].Format));
    }

    [Fact]
    public async Task A_type_with_a_slash_and_another_section_of_the_site_are_read_too()
    {
        var api = new Api();
        using var client = new HttpClient(api);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });

        var listing = await new OpenCityAdapter().ReadSectionAsync(web, new Uri($"{Site}/Amministrazione-Trasparente/Pianificazione"), "<html></html>", CancellationToken.None);

        Assert.Equal(["Variante 16", "PIAO 2026-2028 · Vedi altri contenuti"], listing.Items.Select(i => i.Title));
        Assert.Null(listing.Note);
        Assert.Contains(api.Asked, q => q.Contains("/opendata/api/content/search?q=document_type = '\"Piano/Progetto\"' classes [document]", StringComparison.Ordinal));
    }

    [Fact]
    public void A_page_may_list_documents_of_the_site_by_type_and_never_people()
    {
        var hits = OpenCityAdapter.Hits(Answer(3,
            Hit("pagina_trasparenza", 1, 41, "/1/2/38/41/", "Bilancio preventivo e consuntivo", """{"fields":"document|name,publication_start_time"}"""),
            Hit("pagina_trasparenza", 2, 42, "/1/2/38/41/42/", "Bilancio preventivo", """{"fields":"parent:2|filters:document_type = '\"Bilancio preventivo\"'|order_by:-publication_start_time|document|name,abstract"}"""),
            Hit("pagina_trasparenza", 3, 43, "/1/2/38/41/43/", "Dirigenti", """{"fields":"parent:1|filters:incarico_dirigenziale = 'true'|time_indexed_role|person&parent:1|public_person|family_name"}""")))!.Value.Hits;

        Assert.Equal([("document_type = '\"Bilancio preventivo\"' classes [document] subtree [2]", "Bilancio preventivo")], OpenCityAdapter.Listings(hits, 41));

        var listed = OpenCityAdapter.Hits(Answer(1, Hit("document", 9, 900, "/1/2/9/900/", "Bilancio 2027-2029", "{}")))!.Value.Hits;
        Assert.Equal("Bilancio 2027-2029 · Bilancio preventivo", Assert.Single(OpenCityAdapter.Read(listed, 41, Budget, "Bilancio preventivo").Items).Title);
    }

    [Fact]
    public async Task Reads_a_section_through_the_allowed_api_page_by_page()
    {
        var api = new Api();
        using var client = new HttpClient(api);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var adapter = new OpenCityAdapter();

        var listing = await adapter.ReadSectionAsync(web, Budget, "<html></html>", CancellationToken.None);
        var unknown = await adapter.ReadSectionAsync(web, new Uri($"{Site}/Novita"), "<html></html>", CancellationToken.None);

        Assert.True(listing.Recognised);
        Assert.Null(listing.Note);
        Assert.Equal(45, listing.Items.Count); // 44 documents over two pages, and the one a link leads to
        Assert.Equal("Rendiconto 2024", listing.Items[^1].Title);
        Assert.Equal($"{Site}/content/download/8/8/1/rendiconto.pdf", listing.Items[^1].Documents[0].Url);
        Assert.False(unknown.Recognised);
        Assert.Equal(1, api.Asked.Count(q => q.Contains("classes [pagina_trasparenza]", StringComparison.Ordinal))); // the tree is asked for once
    }

    [Fact]
    public void Another_answer_is_not_a_list_of_contents()
    {
        Assert.Null(OpenCityAdapter.Hits("<html>"));
        Assert.Null(OpenCityAdapter.Hits("""{"error_message":"x"}"""));
    }

    /// <summary>A site whose robots.txt forbids /api/ and allows /api/opendata/v2/, as OpenCity's does.</summary>
    private sealed class Api : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = Uri.UnescapeDataString(request.RequestUri!.AbsoluteUri);
            Asked.Add(url);
            var plans = Hit("pagina_trasparenza", 5, 45, "/1/2/38/45/", "Pianificazione", """{"fields":"parent:2|filters:document_type = '\"Piano/Progetto\"'|document|name"}""", "Pianificazione");
            var others = Hit("pagina_trasparenza", 6, 46, "/1/2/38/46/", "Altri contenuti", "{}", "Altri-contenuti");
            var body = url.EndsWith("/robots.txt", StringComparison.Ordinal) ? "User-agent: *\nDisallow: /api/\nDisallow: /opendata/\nAllow: /api/opendata/v2/\nAllow: /opendata/api/\n"
                : url.Contains("classes [pagina_trasparenza]", StringComparison.Ordinal) ? Answer(3, Hit("pagina_trasparenza", 1, 41, "/1/2/38/41/", "Bilancio preventivo e consuntivo", "{}", "Bilanci/Bilancio-preventivo-e-consuntivo"), plans, others)
                : url.Contains("subtree [45]", StringComparison.Ordinal) ? Answer(2, plans, Hit("link", 7, 47, "/1/2/38/45/47/", "Vedi altri contenuti", """{"location":"/Amministrazione-Trasparente/Altri-contenuti"}"""))
                : url.Contains("subtree [46]", StringComparison.Ordinal) ? Answer(2, others, Hit("document", 48, 48, "/1/2/38/46/48/", "PIAO 2026-2028", "{}"))
                : url.Contains("/opendata/api/content/search?q=document_type = '\"Piano/Progetto\"'", StringComparison.Ordinal) ? Answer(1, Hit("document", 49, 490, "/1/2/9/490/", "Variante 16", "{}"))
                : url.Contains("subtree [41]", StringComparison.Ordinal) && url.EndsWith("offset 0", StringComparison.Ordinal) ? Answer(45, Documents(1, 40))
                : url.Contains("subtree [41]", StringComparison.Ordinal) && url.EndsWith("offset 40", StringComparison.Ordinal)
                    ? Answer(45, [.. Documents(41, 4), Hit("link", 99, 199, "/1/2/38/41/199/", "Rendiconto 2024", """{"internal_location":[{"id":8}]}""")])
                : url.Contains("id in [8]", StringComparison.Ordinal) ? Answer(1, Hit("document", 8, 300, "/1/2/9/300/", "Documento", """{"file":{"filename":"r","url":"/content/download/8/8/1/rendiconto.pdf"}}"""))
                : null;
            var response = new HttpResponseMessage(body is null ? HttpStatusCode.NotFound : HttpStatusCode.OK) { Content = new StringContent(body ?? "not found", Encoding.UTF8, "application/json"), RequestMessage = request };
            return Task.FromResult(response);
        }

        private static string[] Documents(int first, int count) =>
            Enumerable.Range(first, count).Select(i => Hit("document", 1000 + i, 100 + i, $"/1/2/38/41/{100 + i}/", $"Bilancio {i}", "{}")).ToArray();
    }
}
