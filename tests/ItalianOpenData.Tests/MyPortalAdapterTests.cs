using System.Net;
using System.Text;
using System.Text.Json;
using ItalianOpenData.Discovery.Adapters;
using ItalianOpenData.Web;

namespace ItalianOpenData.Tests;

public class MyPortalAdapterTests
{
    private const string Site = "https://www.comune.esempio.vi.it";
    private const string Folder = "12_Bilanci/01_Bilancio_preventivo_e_consuntivo";
    private const string Page = Site + "/amministrazionetrasparente/_12_bilanci/_01_bilancio_preventivo_e_consuntivo";
    private const string Script = """
        x={metaCanonical:"/amministrazionetrasparente/_12_bilanci/_01_bilancio_preventivo_e_consuntivo"},y={metaCanonical:"/amministrazionetrasparente/_04_personale"},
        ipa="myintranet",M.forRoot({application:"myportal",ipa:"C_X999",ipaDescription:"Comune di Esempio"})
        """;

    // Shapes of the API's answers (December 2026), cut to what the adapter reads.
    private static string Content(string id, string type, string name, string below = "", string attributes = "{}", string mime = "application/pdf") => $$"""
        {"id":"{{id}}","type":"{{type}}","name":"{{name}}","parent":"/AmministrazioneTrasparente/{{Folder}}{{below}}","firstPublishedAt":"2025-06-01T09:00:00.000Z",
         "modifiedAt":"2026-06-02T09:00:00.000Z","file":{"mimeType":"{{mime}}"},"attributes":{{attributes}}}
        """;

    private static string Id(int n) => n.ToString("x24", System.Globalization.CultureInfo.InvariantCulture);

    private static string Answer(int total, params string[] contents) => $$"""{"status":"ok","page":{"index":1,"entities":[{{string.Join(',', contents)}}],"entitiesCount":{{total}}} }""";

    private static List<Discovery.Publication> Read(params string[] contents) =>
        MyPortalAdapter.Read(MyPortalAdapter.Contents(Answer(contents.Length, contents))!.Value.Contents, Folder, "C_X999", new Uri(Page));

    [Fact]
    public void A_record_takes_its_files_and_the_others_stand_alone_with_the_name_of_their_folder()
    {
        var items = Read(
            Content(Id(1), "AT_myp_bilancio_consuntivo", "Rendiconto", "/02_Bilancio_consuntivo", $$"""{"dyn_int_anno":2025,"ass_allegati":["{{Id(2)}}"],"mul_association_allegati":[{"dyn_str_autobind_allegati_name":"Allegato A.pdf","dyn_str_association_allegati_uuid":"{{Id(3)}}"}]}"""),
            Content(Id(2), "rve_allegato", "entrate e spese.ods", "/02_Bilancio_consuntivo"),
            Content(Id(4), "rve_allegato", "spesa.xls", "/04_Pubblicazione_bilanci/2024"),
            Content(Id(5), "rve_allegato", "logo", mime: "image/png"),
            Content(Id(6), "CONTENT_BASE", "Altre informazioni", attributes: $$"""{"sys_description":"<p><a href='/myintranet/C_X999/content/download?id={{Id(7)}}'>Bilancio 2023</a> <a href='https://example.org/'>Norma</a></p>"}"""));

        Assert.Equal(["Rendiconto · Bilancio consuntivo · 2025", "Bilancio 2023", "spesa.xls · 2024 · Pubblicazione bilanci"], items.Select(i => i.Title));
        Assert.Equal([("entrate e spese.ods", "ODS"), ("Allegato A.pdf", "PDF")], items[0].Documents.Select(d => (d.Name, d.Format!)));
        Assert.Equal($"{Site}/myportal/C_X999/api/content/download?id={Id(7)}", items[1].Documents[0].Url);
        Assert.Equal(new DateOnly(2025, 6, 1), items[2].PublishedOn);
    }

    [Fact]
    public async Task The_index_is_made_of_the_pages_in_the_script_and_a_section_is_read_from_the_public_list()
    {
        using var server = new Server();
        using var client = new HttpClient(server);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var adapter = new MyPortalAdapter();

        var index = await adapter.IndexAsync(web, new WebPage(true, new Uri(Site + "/amministrazionetrasparente"), 200, "<html></html>", null), CancellationToken.None);
        var listing = await adapter.ReadSectionAsync(web, new Uri(Page), "<html></html>", CancellationToken.None);
        var other = await adapter.ReadSectionAsync(web, new Uri(Site + "/amministrazionetrasparente/_04_personale"), "<html></html>", CancellationToken.None);

        Assert.Equal("""<ul><li><a href="/amministrazionetrasparente/_12_bilanci/_01_bilancio_preventivo_e_consuntivo">Bilancio preventivo e consuntivo</a></li></ul>""", index.Html);
        Assert.Equal(["a.pdf", "b.pdf"], listing.Items.Select(i => i.Title));
        Assert.Null(listing.Note);
        Assert.False(other.Recognised);
    }

    [Fact]
    public async Task A_grant_keeps_its_year_and_never_a_name()
    {
        using var server = new Server();
        using var client = new HttpClient(server);
        var web = new PoliteFetcher(client, new FetcherOptions { UserAgent = "test", DelayPerHost = TimeSpan.Zero });
        var adapter = new MyPortalAdapter();
        await adapter.IndexAsync(web, new WebPage(true, new Uri(Site + "/amministrazionetrasparente"), 200, "<html></html>", null), CancellationToken.None);

        var listing = await adapter.ReadSectionAsync(web, new Uri(Site + MyPortalAdapter.PagePath("11_Sovvenzioni_contributi_sussidi_vantaggi_economici/02_Atti_di_concessione")), "<html></html>", CancellationToken.None);

        Assert.Equal("Atti di concessione 2024", Assert.Single(listing.Items).Title);
        Assert.DoesNotContain("Rossi", JsonSerializer.Serialize(listing.Items), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<html>")]
    [InlineData("""{"statusCode":400}""")]
    public void Another_answer_is_not_a_list_of_contents(string answer) => Assert.Null(MyPortalAdapter.Contents(answer));

    private sealed class Server : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = Uri.UnescapeDataString(request.RequestUri!.PathAndQuery);
            var body = url == "/build.js" ? Script
                : url.Contains("Atti_di_concessione", StringComparison.Ordinal) ? Answer(1, Content(Id(9), "AT_myp_atti_concessione", "Contributo a Rossi", attributes: """{"dyn_int_anno":2024,"dyn_str_nominativo":"Rossi"}"""))
                : url.Contains("pageIndex=1", StringComparison.Ordinal) ? Answer(2, Content(Id(1), "rve_allegato", "a.pdf"))
                : url.Contains("pageIndex=2", StringComparison.Ordinal) ? Answer(2, Content(Id(2), "rve_allegato", "b.pdf"))
                : null;
            return Task.FromResult(new HttpResponseMessage(body is null ? HttpStatusCode.NotFound : HttpStatusCode.OK) { RequestMessage = request, Content = new StringContent(body ?? "", Encoding.UTF8, "application/json") });
        }
    }
}
