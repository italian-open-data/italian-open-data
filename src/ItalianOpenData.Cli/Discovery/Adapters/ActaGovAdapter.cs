using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// ActaGov / ActaCivic (ActaInfo; municipalities of the provinces of Teramo and Pescara above all), on
/// <c>&lt;comune&gt;.accessocivico.it</c>, <c>.entetrasparente.it</c> and <c>.accessopa.it</c>.
/// <list type="bullet">
/// <item>The index, <c>/amministrazione_trasparente.php</c>, links every section by name
/// (<c>?category=13&amp;subcategory=40</c>).</item>
/// <item>Every section offers its whole list as JSON, at the same query of <c>/api/amministrazione_trasparente.php</c>
/// (the page has the button): object, date and files of each publication. The adapter reads that.</item>
/// <item>In "Atti di concessione" the object may name the beneficiary: the adapter reads the date and nothing else.</item>
/// </list>
/// </summary>
public sealed partial class ActaGovAdapter : ITransparencyAdapter
{
    private const string IndexPath = "/amministrazione_trasparente.php";

    public string PlatformId => "actagov";

    public Uri Root(Uri transparencyUrl) => new(transparencyUrl, IndexPath);

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        if (!sectionUrl.AbsolutePath.Equals(IndexPath, StringComparison.OrdinalIgnoreCase) || CategoryRegex().Match(sectionUrl.Query) is not { Success: true } category)
        {
            return new SectionListing { Url = sectionUrl, Recognised = false, Note = "not a section of the portal" };
        }

        var section = SubcategoryRegex().Match(sectionUrl.Query) is { Success: true } s ? $"&subcategory={s.Groups[1].Value}" : string.Empty;
        var data = new Uri(sectionUrl, $"/api{IndexPath}?category={category.Groups[1].Value}{section}");
        var answer = await web.GetScriptAsync(data, cancellationToken);
        return !answer.Ok || Read(answer.Html!, data, sectionUrl) is not { } items
            ? new SectionListing { Url = sectionUrl, Recognised = false, Note = $"the section's JSON: {answer.Problem ?? "not the expected answer"}" }
            : new SectionListing { Url = sectionUrl, Recognised = true, Items = items };
    }

    public Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken) =>
        Task.CompletedTask; // the files come with the list

    /// <summary>The publications in a section's JSON, or null for any other answer.</summary>
    internal static List<Publication>? Read(string json, Uri data, Uri sectionUrl)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement is not { ValueKind: JsonValueKind.Object } root || !root.TryGetProperty("data", out var list) || list.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var items = new List<Publication>();
            foreach (var entry in list.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object))
            {
                var date = DateOnly.TryParseExact(Text(entry, "data"), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateOnly?)null;
                if (entry.TryGetProperty("specific_data", out var grant) && grant.ValueKind == JsonValueKind.Object && grant.TryGetProperty("importo", out _))
                {
                    var title = date is null ? "Atti di concessione" : $"Atti di concessione {date.Value.Year}";
                    var item = new Publication { Title = title, PublishedOn = date };
                    item.Documents.Add(new DiscoveredDocument(data.AbsoluteUri, $"{title} (JSON)", "JSON"));
                    item.Documents.Add(new DiscoveredDocument(sectionUrl.AbsoluteUri, $"{title} (HTML)", "HTML"));
                    items.Add(item);
                    continue;
                }

                var name = Text(entry, "oggetto");
                if (name.Length == 0)
                {
                    continue;
                }

                var publication = new Publication { Title = name, PublishedOn = date };
                foreach (var address in SeparatorRegex().Split(Text(entry, "allegati")))
                {
                    if (Uri.TryCreate(address.Trim(), UriKind.Absolute, out var file) && file.Scheme is "http" or "https")
                    {
                        var fileName = Uri.UnescapeDataString(file.Segments[^1]);
                        publication.Documents.Add(new DiscoveredDocument(file.AbsoluteUri, fileName, TitleParser.Format(fileName)));
                    }
                }

                items.Add(publication);
            }

            return items;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Text(JsonElement entry, string name) =>
        entry.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? SpaceRegex().Replace(WebUtility.HtmlDecode(value.GetString()!), " ").Trim() : string.Empty;

    [GeneratedRegex(@"[?&]category=(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex CategoryRegex();

    [GeneratedRegex(@"[?&]subcategory=(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex SubcategoryRegex();

    /// <summary>Files are separated by commas, and file names may have commas too.</summary>
    [GeneratedRegex(@",(?=https?://)", RegexOptions.CultureInvariant)]
    private static partial Regex SeparatorRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRegex();
}
