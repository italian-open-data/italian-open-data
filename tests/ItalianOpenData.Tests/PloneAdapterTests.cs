using ItalianOpenData.Discovery.Adapters;

namespace ItalianOpenData.Tests;

public class PloneAdapterTests
{
    private const string Site = "https://www.comune.esempio.re.it/amministrazione-trasparente";
    private static readonly Uri Section = new(Site + "/bilanci");

    private static List<System.Text.Json.JsonElement> Items(string items) => PloneAdapter.Contents($$"""{"items":[{{items}}],"items_total":1075}""")!.Value.Items;

    [Fact]
    public void The_api_has_the_path_of_the_page() =>
        Assert.Equal("https://www.comune.esempio.re.it/++api++/amministrazione-trasparente/bilanci/@search?b_size=1", PloneAdapter.Data(new Uri(Section + "/"), "/@search?b_size=1").AbsoluteUri);

    [Fact]
    public void The_index_links_pages_and_where_links_lead_and_no_file()
    {
        var index = PloneAdapter.Index(Items($$"""
            {"@type":"Document","@id":"{{Section}}","title":"Bilanci & conti"},{"@type":"Link","@id":"{{Site}}/x","getRemoteUrl":"https://portale.example.org/","title":"Performance"},
            {"@type":"File","@id":"{{Site}}/y.pdf","title":"Personale"}
            """));

        Assert.Equal($"<ul><li><a href=\"{Section}\">Bilanci &amp; conti</a></li><li><a href=\"https://portale.example.org/\">Performance</a></li></ul>", index);
    }

    [Fact]
    public void A_file_has_title_dates_and_format_and_the_year_of_its_page_when_it_has_none()
    {
        var files = PloneAdapter.Files(
            Items($$"""
                {"@type":"Document","@id":"{{Section}}","title":"Bilanci 1999"},
                {"@type":"CartellaModulistica","@id":"{{Section}}/a","title":"Rendiconto 2025"},
                {"@type":"Modulo","@id":"{{Section}}/a/entrate","title":"Entrate","mime_type":"text/csv","effective":"2026-04-30T09:30:00+00:00","modified":"2026-05-02T09:30:00+00:00"},
                {"@type":"File","@id":"{{Section}}/a/dup-2027.pdf","title":"DUP 2027","mime_type":"application/pdf","effective":null,"created":"2026-07-31T09:30:00+00:00"}
                """),
            Section);

        Assert.Equal([("Entrate", "Rendiconto 2025", new DateOnly(2026, 4, 30)), ("DUP 2027", null, new DateOnly(2026, 7, 31))], files.Select(f => (f.Title, f.Content, f.PublishedOn!.Value)));
        Assert.Equal(
            [(Section + "/a/entrate/@@download/file_principale", "CSV"), (Section + "/a/dup-2027.pdf/@@download/file", "PDF")],
            files.Select(f => (f.Documents[0].Url, f.Documents[0].Format!)));
    }

    [Fact]
    public void Files_linked_in_a_text_are_read_once_and_pages_are_not()
    {
        static string Link(string url, string text) => $$"""{"type":"link","data":{"url":"{{url}}"},"children":[{"text":"{{text}}"}]}""";
        var pages = Items($$"""
            {"@id":"{{Section}}/r","title":"Rendiconto 2024","modified":"2025-06-01T08:00:00+00:00","blocks":{"b1":{"@type":"slate","value":[{"type":"p","children":[
              {{Link("https://files.example.org/spese.xlsx", "Spese")}},{{Link("https://files.example.org/spese.xlsx", "Spese")}},{{Link("/amministrazione-trasparente/bilanci/known.pdf/@@download/file", "Noto")}},{{Link("https://www.example.org/", "Altro")}}]} ]} } }
            """);

        var item = Assert.Single(PloneAdapter.Linked(pages, Section, [Section + "/known.pdf/@@download/file"]));

        Assert.Equal(("Spese", "Rendiconto 2024", "XLSX"), (item.Title, item.Content, item.Documents[0].Format));
    }

    [Fact]
    public void A_grant_keeps_its_year_and_never_a_name()
    {
        var section = new Uri(Site + "/sovvenzioni/atti-di-concessione");
        var items = PloneAdapter.Grants(Items($$"""{"@type":"File","@id":"{{section}}/rossi.pdf","title":"Contributo a Rossi","mime_type":"application/pdf","created":"2025-05-27T08:41:21+00:00"},{"@type":"Document","@id":"{{section}}","title":"x"}"""), section);

        var item = Assert.Single(items);
        Assert.Equal(("Atti di concessione 2025", section.AbsoluteUri, "Atti di concessione 2025", "PDF"), (item.Title, item.Documents[0].Url, item.Documents[0].Name, item.Documents[0].Format));
    }

    [Theory]
    [InlineData("<html>")]
    [InlineData("""{"message":"Not found"}""")]
    public void Another_answer_is_not_a_list(string answer) => Assert.Null(PloneAdapter.Contents(answer));
}
