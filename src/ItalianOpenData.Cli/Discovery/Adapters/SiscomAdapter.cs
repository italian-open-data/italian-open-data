using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// Siscom, the website software of some small municipalities (www.comune.&lt;nome&gt;.fg.it), whose
/// "Amministrazione trasparente" is part of the site, or hosted by Siscom on
/// <c>www.servizipubblicaamministrazione.it/cms/trasparenza/</c> (one portal per municipality, same pages).
/// <list type="bullet">
/// <item>The index, <c>Menu?IDVoceMenu=&lt;id&gt;</c>, links every section with its Allegato 1 name:
/// <c>Menu?IDDettaglio=&lt;id&gt;</c>.</item>
/// <item>A section lists its files, each labelled "Name (size - Pubblicato il dd/mm/yyyy)", and may link the
/// municipality's own subsections (<c>Menu?IDDettaglio=</c>), one level down.</item>
/// <item>The files live in <c>/portals/&lt;n&gt;/SiscomArchivio/</c>, which robots.txt asks automated clients not to
/// fetch: the adapter reads names, dates and extensions from the section pages and never opens a file.</item>
/// <item>Some municipalities publish a table as a picture in the section's description
/// (<c>/portals/&lt;n&gt;/SiscomImmaginiMenu/</c>): that picture is the publication, in an image format.</item>
/// </list>
/// </summary>
public sealed partial class SiscomAdapter : ITransparencyAdapter
{
    public string PlatformId => "siscom";

    /// <summary>
    /// 2: the portal Siscom hosts on servizipubblicaamministrazione.it. 3: SaturnWeb, for grants (A05). 4: subsections
    /// linked as "Menu.aspx?" or in the section's text. 5: the budget portal ("Bilancio on line") and SaturnWeb when a
    /// section links them.
    /// </summary>
    /// <remarks>5: the budget portal and SaturnWeb that sections link. 6: the page of the offices.</remarks>
    public int ReaderVersion => 6;

    /// <summary>Subsections read at most per section.</summary>
    public const int MaxSubsections = 12;

    public Uri Root(Uri transparencyUrl) => transparencyUrl;

    public async Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken)
    {
        // "Atti di concessione" often leads to SaturnWeb, a separate application.
        if (SaturnWeb.Is(sectionUrl))
        {
            return await SaturnWeb.ReadAsync(web, sectionUrl, html, cancellationToken);
        }

        // "Bilancio preventivo e consuntivo" can lead straight to the budget portal.
        if (SiscomBilanci.IsPortal(html))
        {
            return await SiscomBilanci.ReadAsync(web, sectionUrl, html, cancellationToken);
        }

        // "Articolazione degli uffici" is a page of its own, which lists the bodies and the offices: the page is what is published.
        if (OfficesTitleRegex().Match(html) is { Success: true } offices && html.Contains("Uffici?IDUfficio=", StringComparison.OrdinalIgnoreCase))
        {
            var page = new Publication { Title = Text(offices.Groups[1].Value) };
            page.Documents.Add(new DiscoveredDocument(sectionUrl.AbsoluteUri, page.Title, "HTML"));
            return new SectionListing { Url = sectionUrl, Recognised = true, Items = [page] };
        }

        var listing = Read(sectionUrl, html);
        if (!listing.Recognised)
        {
            return listing;
        }

        // Municipalities list subsections oldest first as often as newest first: read the most recent ones.
        var listed = Subsections(html, sectionUrl).ToList();
        if (listed.Count == 0 && listing.Items.Count == 0)
        {
            listed = LinkedSubsections(html, sectionUrl).ToList();
        }

        var alone = listed.Count == 0 && listing.Items.Count == 0;
        var portal = await LinkedPortalAsync(web, html, sectionUrl, alone, cancellationToken);
        if (alone && portal is not null)
        {
            return portal;
        }

        var notes = new List<string>();
        if (portal is not null)
        {
            listing.Items.AddRange(portal.Items);
            if (portal.Note is not null)
            {
                notes.Add(portal.Note);
            }
        }

        var subsections = listed.OrderByDescending(s => LatestYear(s.Name)).ToList();
        foreach (var (url, name) in subsections.Take(MaxSubsections))
        {
            var page = await web.GetAsync(url, cancellationToken);
            if (page.Ok)
            {
                listing.Items.AddRange(Read(url, page.Html!, name).Items);
            }
        }

        if (subsections.Count > MaxSubsections)
        {
            notes.Add($"only the {MaxSubsections} most recent of {subsections.Count} subsections read");
        }

        return notes.Count == 0 ? listing : new SectionListing { Url = listing.Url, Recognised = true, Items = listing.Items, Note = string.Join("; ", notes) };
    }

    /// <summary>
    /// The application a section links in its text, if it is one the adapter reads: the budget portal from a budget
    /// section (whose own files are often only the older years), SaturnWeb from a grants section with nothing of its own
    /// (where it would repeat the section's acts). The section's title must say so, as its text may link other sections'
    /// applications too.
    /// </summary>
    private static async Task<SectionListing?> LinkedPortalAsync(PoliteFetcher web, string html, Uri sectionUrl, bool alone, CancellationToken cancellationToken)
    {
        var content = Content(html);
        var title = SectionTitleRegex().Match(html) is { Success: true } t ? Normalize(Text(t.Groups[1].Value)) : null;
        if (content is null || title is null)
        {
            return null;
        }

        if (title.Contains("bilanc", StringComparison.Ordinal) && SiscomBilanci.Link(content, sectionUrl) is { } budget)
        {
            return await SiscomBilanci.ReadAsync(web, budget, null, cancellationToken);
        }

        if (alone && GrantsTitleRegex().IsMatch(title) && SaturnWebLinkRegex().Match(content) is { Success: true } link
            && Uri.TryCreate(sectionUrl, WebUtility.HtmlDecode(link.Groups[1].Value), out var grants))
        {
            var page = await web.GetAsync(grants, cancellationToken);
            return page.Ok
                ? await SaturnWeb.ReadAsync(web, page.FinalUrl ?? grants, page.Html!, cancellationToken)
                : new SectionListing { Url = grants, Recognised = false, Note = $"the SaturnWeb page the section links did not answer: {page.Problem}" };
        }

        return null;
    }

    public Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken) =>
        Task.CompletedTask; // names, dates and extensions come with the listing; the files are never fetched

    /// <summary>The files of a section page, one publication each.</summary>
    internal static SectionListing Read(Uri sectionUrl, string html, string? context = null)
    {
        var content = Content(html);
        if (content is null)
        {
            return new SectionListing { Url = sectionUrl, Recognised = false };
        }

        var items = new List<Publication>();
        foreach (var (href, label) in FileLinks(content))
        {
            var meta = LabelRegex().Match(label);
            var title = meta.Success ? meta.Groups[1].Value.Trim() : label;
            if (title.Length == 0)
            {
                continue;
            }

            var url = new Uri(sectionUrl, WebUtility.HtmlDecode(href));
            var item = new Publication
            {
                Title = context is null || Normalize(title).Contains(Normalize(context), StringComparison.Ordinal) ? title : $"{title} · {context}",
                PublishedOn = meta.Success && DateOnly.TryParseExact(meta.Groups[2].Value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null,
            };
            item.Documents.Add(new DiscoveredDocument(url.AbsoluteUri, title, TitleParser.Format(url.AbsolutePath)));
            items.Add(item);
        }

        foreach (Match img in PictureRegex().Matches(Description(content)))
        {
            var url = new Uri(sectionUrl, WebUtility.HtmlDecode(img.Groups[1].Value));
            var alt = Text(img.Groups[2].Value);
            var title = context ?? alt;
            if (title.Length == 0 || url.Host != sectionUrl.Host)
            {
                continue;
            }

            var item = new Publication { Title = title };
            item.Documents.Add(new DiscoveredDocument(url.AbsoluteUri, alt.Length > 0 ? alt : title, TitleParser.Format(url.AbsolutePath)));
            items.Add(item);
        }

        return new SectionListing { Url = sectionUrl, Recognised = true, Items = items };
    }

    /// <summary>
    /// The files a section links, each with its label. One file may be linked by consecutive anchors (the hosted
    /// variant gives the icon, the name and "(size - Pubblicato il …)" one anchor each): their texts are joined.
    /// </summary>
    private static IEnumerable<(string Href, string Label)> FileLinks(string content)
    {
        string? href = null;
        var label = string.Empty;
        foreach (Match a in FileRegex().Matches(content))
        {
            var text = Text(a.Groups[2].Value);
            if (a.Groups[1].Value == href)
            {
                label = $"{label} {text}".Trim();
                continue;
            }

            if (href is not null)
            {
                yield return (href, label);
            }

            (href, label) = (a.Groups[1].Value, text);
        }

        if (href is not null)
        {
            yield return (href, label);
        }
    }

    /// <summary>The section's description, where a municipality may have put a table as a picture.</summary>
    private static string Description(string content)
    {
        var start = content.IndexOf("SiscomDescrizione2", StringComparison.Ordinal);
        if (start < 0)
        {
            return string.Empty;
        }

        var end = content.IndexOf("</span>", start, StringComparison.Ordinal);
        return end < 0 ? content[start..] : content[start..end];
    }

    /// <summary>The latest year a subsection's name mentions, 0 if none: "4° Trimestre 2024 - ANNO 2024" → 2024.</summary>
    internal static int LatestYear(string name) =>
        YearRegex().Matches(name).Select(m => int.Parse(m.Value, CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Max();

    /// <summary>The municipality's own subsections listed in a section page.</summary>
    internal static IEnumerable<(Uri Url, string Name)> Subsections(string html, Uri sectionUrl)
    {
        var start = html.IndexOf("SiscomVociMenu1_pnlVoci3", StringComparison.Ordinal);
        if (start < 0)
        {
            return [];
        }

        var end = html.IndexOf("SiscomVociMenu1_pnlFinale", start, StringComparison.Ordinal);
        return SubsectionLinks(end < 0 ? html[start..] : html[start..end], sectionUrl);
    }

    /// <summary>
    /// Subsections a section links in its own text ("Menu.aspx?IDDettaglio=…"), for a section with no files and no list
    /// of subsections. Only the ones named like the section: its text may also link other sections (a "PIAO" under
    /// "Pianificazione e governo del territorio"), whose files are not this dataset.
    /// </summary>
    internal static IEnumerable<(Uri Url, string Name)> LinkedSubsections(string html, Uri sectionUrl)
    {
        var content = Content(html);
        var title = SectionTitleRegex().Match(html) is { Success: true } t ? Text(t.Groups[1].Value) : null;
        if (content is null || title is null)
        {
            return [];
        }

        var words = Words(title);
        return SubsectionLinks(content, sectionUrl).Where(s => Words(s.Name).Overlaps(words));
    }

    private static IEnumerable<(Uri Url, string Name)> SubsectionLinks(string html, Uri sectionUrl)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal) { sectionUrl.AbsoluteUri };
        foreach (Match a in SubsectionRegex().Matches(html))
        {
            if (Uri.TryCreate(sectionUrl, WebUtility.HtmlDecode(a.Groups[1].Value), out var url)
                && string.Equals(url.Host, sectionUrl.Host, StringComparison.OrdinalIgnoreCase)
                && seen.Add(url.AbsoluteUri))
            {
                yield return (url, Text(a.Groups[2].Value));
            }
        }
    }

    /// <summary>The words of a name that say what it is about: five letters or more, without the usual joining words.</summary>
    private static HashSet<string> Words(string name) =>
        WordRegex().Matches(name.ToLowerInvariant()).Select(m => m.Value)
            .Where(w => w.Length >= 5 && w is not ("della" or "delle" or "dello" or "degli" or "sulla" or "sulle" or "sezione" or "relativa"))
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>The content of a section page, between its own panel and the "page updated" footer; null if absent.</summary>
    private static string? Content(string html)
    {
        var start = ContentStartRegex().Match(html);
        if (!start.Success)
        {
            return null;
        }

        var end = ContentEndRegex().Match(html, start.Index);
        return end.Success ? html[start.Index..end.Index] : html[start.Index..];
    }

    private static string Normalize(string text) => text.ToLowerInvariant();

    [GeneratedRegex(@"_SiscomArticolazioneDegliUffici1_lblTitolo""[^>]*>(.*?)</span>", RegexOptions.Singleline)]
    private static partial Regex OfficesTitleRegex();

    private static string Text(string html) =>
        WhitespaceRegex().Replace(WebUtility.HtmlDecode(TagRegex().Replace(html, " ")), " ").Trim();

    [GeneratedRegex(@"<a\b[^>]*href=""([^""]*SiscomArchivio/[^""]*)""[^>]*>(.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex FileRegex();

    [GeneratedRegex(@"^(.*)\(\s*[\d.,]+\s*[KMG]?B\s*-\s*Pubblicato il (\d{2}/\d{2}/\d{4})\s*\)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex LabelRegex();

    // Relative or absolute, on the site ("Menu?", "Menu.aspx?") or on the hosted portal ("Default.aspx?…&IDDettaglio=");
    // not "IDDettaglioPagina", and not share links, where the address is encoded.
    [GeneratedRegex(@"<a\b[^>]*href=""([^""]*?\b(?:Menu|Menu\.aspx|Default\.aspx)\?(?:[^""]*?&(?:amp;)?)?IDDettaglio=\d+[^""]*)""[^>]*>(.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex SubsectionRegex();

    [GeneratedRegex(@"TitoloVociMenu[^>]*>(.*?)</span>", RegexOptions.Singleline)]
    private static partial Regex SectionTitleRegex();

    [GeneratedRegex(@"concession|sovvenzion|contribut|vantagg")]
    private static partial Regex GrantsTitleRegex();

    [GeneratedRegex(@"href=""([^""]*/saturnwebaffid/[^""]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex SaturnWebLinkRegex();

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex WordRegex();

    [GeneratedRegex(@"<img\b[^>]*?src=""([^""]*SiscomImmaginiMenu/[^""]*)""[^>]*?(?:alt=""([^""]*)"")?[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex PictureRegex();

    // The site's own module is "SiscomVociMenu1"; the hosted variant (servizipubblicaamministrazione.it/cms) "SiscomVociMenu".
    [GeneratedRegex(@"SiscomVociMenu\d*_Panel3\b")]
    private static partial Regex ContentStartRegex();

    [GeneratedRegex(@"SiscomVociMenu\d*_(?:pnlFinale|PanelCondivisione)\b")]
    private static partial Regex ContentEndRegex();

    [GeneratedRegex(@"\b(?:19|20)\d{2}\b")]
    private static partial Regex YearRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
