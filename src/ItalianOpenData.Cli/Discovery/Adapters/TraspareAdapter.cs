using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// Traspare (<c>&lt;ente&gt;.traspare.com</c>).
/// <list type="bullet">
/// <item>The index, <c>/transparency</c>, links every section with its Allegato 1 name:
/// <c>/transparency?area=&lt;id&gt;&amp;reset=true</c>, which sets the area in the session and redirects to
/// <c>/transparency?area=&lt;id&gt;</c> (a client that keeps cookies, as a browser does, follows it).</item>
/// <item>A section shows its publications newest first, a few per page: subject, date, and the files, each with
/// its name and a direct download address, <c>/fs_public_action?do=download_document&amp;id=&lt;id&gt;</c>.
/// Older material may be linked in the section's description (<c>/transparency/download_upload/&lt;id&gt;</c>).</item>
/// </list>
/// Only the first page of each section is read: it holds the newest publications.
/// </summary>
public sealed partial class TraspareAdapter : ITransparencyAdapter
{
    public string PlatformId => "traspare";

    public Uri Root(Uri transparencyUrl) => new($"https://{transparencyUrl.Authority}/transparency");

    public Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken) =>
        Task.FromResult(Read(sectionUrl, html));

    public Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken) =>
        Task.CompletedTask; // the files come with the listing

    internal static SectionListing Read(Uri sectionUrl, string html)
    {
        if (!sectionUrl.Query.Contains("area=", StringComparison.Ordinal) || !html.Contains("panel-public", StringComparison.Ordinal))
        {
            return new SectionListing { Url = sectionUrl, Recognised = false };
        }

        var items = new List<Publication>();
        var panels = html.Split("<div class=\"panel panel-primary panel-public\">");
        foreach (var panel in panels.Skip(1))
        {
            if (panel.Contains("custom-panel-heading", StringComparison.Ordinal))
            {
                // The section's own description: older files linked by hand.
                foreach (Match a in UploadRegex().Matches(panel))
                {
                    var name = Text(a.Groups[2].Value);
                    var url = new Uri(sectionUrl, WebUtility.HtmlDecode(a.Groups[1].Value));
                    var item = new Publication { Title = name.Length > 0 ? name : "allegato" };
                    item.Documents.Add(new DiscoveredDocument(url.AbsoluteUri, item.Title, TitleParser.Format(name)));
                    items.Add(item);
                }

                continue;
            }

            var subject = SubjectRegex().Match(panel);
            if (!subject.Success)
            {
                continue;
            }

            var date = DateRegex().Match(panel);
            var publication = new Publication
            {
                Title = Text(subject.Groups[1].Value),
                PublishedOn = date.Success && DateOnly.TryParseExact(date.Groups[1].Value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null,
            };
            foreach (Match row in FileRowRegex().Matches(panel))
            {
                var name = Text(row.Groups[1].Value);
                var url = new Uri(sectionUrl, WebUtility.HtmlDecode(row.Groups[2].Value));
                publication.Documents.Add(new DiscoveredDocument(url.AbsoluteUri, name.Length > 0 ? name : "allegato", TitleParser.Format(name)));
            }

            if (publication.Title.Length > 0)
            {
                items.Add(publication);
            }
        }

        var pages = PageRegex().Matches(html).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).DefaultIfEmpty(1).Max();
        return new SectionListing
        {
            Url = sectionUrl,
            Recognised = true,
            Items = items,
            Note = pages > 1 ? $"first page of {pages} read (newest publications)" : null,
        };
    }

    private static string Text(string html) =>
        WhitespaceRegex().Replace(WebUtility.HtmlDecode(TagRegex().Replace(html, " ")), " ").Trim();

    [GeneratedRegex(@"<b>\s*Oggetto:\s*</b>\s*<span[^>]*>(.*?)</span>", RegexOptions.Singleline)]
    private static partial Regex SubjectRegex();

    [GeneratedRegex(@"<b>\s*(\d{2}/\d{2}/\d{4})\s*</b>")]
    private static partial Regex DateRegex();

    [GeneratedRegex(@"<div class=""text-muted"">(.*?)</div>.*?href=""([^""]*fs_public_action\?do=download_document[^""]*)""", RegexOptions.Singleline)]
    private static partial Regex FileRowRegex();

    [GeneratedRegex(@"<a href=""([^""]*/transparency/download_upload/\d+)""[^>]*>(.*?)</a>", RegexOptions.Singleline)]
    private static partial Regex UploadRegex();

    [GeneratedRegex(@"[?&;]page=(\d+)")]
    private static partial Regex PageRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
