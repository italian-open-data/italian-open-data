using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ItalianOpenData.Web;

namespace ItalianOpenData.Discovery.Adapters;

/// <summary>
/// The older Sipal portal, now Maggioli's (<c>&lt;comune&gt;.maggiolicloud.it/atti/</c>, <c>&lt;comune&gt;.sipalinformatica.it/atti/</c>).
/// <list type="bullet">
/// <item>The index is written by the browser from a list in the page itself (<c>var array = [{"Descrizione":"Bilancio
/// preventivo","Elementi":17,"Tipo":"8059",…}]</c>), read here as it is; a section is <c>AmministrazioneTrasparente.aspx?tipo=8059</c>.</item>
/// <item>A section is one table with every row, whose files are in a page of its own
/// (<c>AmministrazioneTrasparenteDett.aspx?ID_INCA=…</c>, files at <c>GetFile.aspx?ID_ALLE=…</c>).</item>
/// <item>Tables with a column for a person ("Nominativo") give only the year of their rows, one publication a year.</item>
/// </list>
/// </summary>
public sealed partial class SipalAdapter : ITransparencyAdapter
{
    public string PlatformId => "maggioli-sipal";

    /// <summary>The menu answers at the same address with the whole index, whatever page the municipality links.</summary>
    public Uri Root(Uri transparencyUrl) =>
        PortalRegex().Match(transparencyUrl.AbsolutePath) is { Success: true } portal ? new Uri(transparencyUrl, portal.Value + "Menu.aspx") : transparencyUrl;

    public IReadOnlyList<(string Text, Uri Url)>? SectionLinks(string html, Uri url)
    {
        if (MenuRegex().Match(html) is not { Success: true } menu)
        {
            return null;
        }

        // A heading ("Bilancio preventivo e consuntivo") has no page: its name leads to each of the sections below it.
        var links = new List<(string, Uri)>();
        var headings = new Stack<(string Name, int Level)>();
        foreach (Match entry in EntryRegex().Matches(menu.Value))
        {
            var name = Json(entry.Groups["name"].Value);
            var level = int.Parse(entry.Groups["level"].Value, CultureInfo.InvariantCulture);
            while (headings.Count > 0 && headings.Peek().Level >= level)
            {
                headings.Pop();
            }

            if (!entry.Groups["count"].Success)
            {
                headings.Push((name, level));
                continue;
            }

            // Without LoadFromMenu the page answers with the menu instead of the section.
            var section = new Uri(url, $"AmministrazioneTrasparente.aspx?tipo={Uri.EscapeDataString(entry.Groups["type"].Value)}&LoadFromMenu=S");
            links.Add((name, section));
            links.AddRange(headings.Select(h => (h.Name, section)));

            // The two halves of the budgets' section are entries of their own, without the section's name above them.
            if (name is "Bilancio preventivo" or "Bilancio consuntivo")
            {
                links.Add(("Bilancio preventivo e consuntivo", section));
            }
        }

        return links;
    }

    public Task<SectionListing> ReadSectionAsync(PoliteFetcher web, Uri sectionUrl, string html, CancellationToken cancellationToken) =>
        Task.FromResult(Read(sectionUrl, html));

    public async Task LoadDocumentsAsync(PoliteFetcher web, SectionListing listing, IReadOnlyList<Publication> items, CancellationToken cancellationToken)
    {
        foreach (var item in items)
        {
            if (item.DocumentsKey is not null && Uri.TryCreate(item.DocumentsKey, UriKind.Absolute, out var url) && await web.GetAsync(url, cancellationToken) is { Ok: true } page)
            {
                item.Documents.AddRange(Files(page.Html!, url));
            }
        }
    }

    internal static SectionListing Read(Uri section, string html)
    {
        if (!html.Contains("Sipal/css/Sipal.css", StringComparison.OrdinalIgnoreCase) && !html.Contains("Sipal/js/", StringComparison.OrdinalIgnoreCase))
        {
            return new SectionListing { Url = section, Recognised = false };
        }

        var items = new List<Publication>();
        foreach (var (header, rows) in Markup.Tables(Markup.Clean(html)).Select(Markup.Table))
        {
            if (header.Any(h => PersonRegex().IsMatch(h)))
            {
                var dates = header.FindIndex(h => h.StartsWith("data", StringComparison.Ordinal));
                var years = rows.Where(r => dates >= 0 && dates < r.Count).Select(r => Markup.Date(Markup.Text(r[dates]))?.Year).OfType<int>().Distinct().OrderDescending().ToList();
                foreach (var title in years.Count > 0 ? years.Select(y => string.Create(CultureInfo.InvariantCulture, $"Anno {y}")) : rows.Take(1).Select(_ => "Elenco senza date"))
                {
                    var item = new Publication { Title = title };
                    item.Documents.Add(new DiscoveredDocument(section.AbsoluteUri, title, "HTML"));
                    items.Add(item);
                }

                continue;
            }

            // "Oggetto (oa)", or the period itself where the section has one row a quarter; a first column of any other
            // kind may be a person's name.
            var name = header.FindIndex(h => h.StartsWith("oggetto", StringComparison.Ordinal));
            name = name >= 0 ? name : header.FindIndex(h => TitleColumnRegex().IsMatch(h));
            if (name < 0 || header[^1] is not ("allegati" or "dettagli"))
            {
                continue;
            }

            var published = header.IndexOf("data pubblicazione");
            foreach (var row in rows.Where(r => r.Count == header.Count))
            {
                if (Markup.Text(row[name]) is { Length: > 0 } title)
                {
                    items.Add(new Publication
                    {
                        Title = title,
                        PublishedOn = published >= 0 ? Markup.Date(Markup.Text(row[published])) : null,
                        DocumentsKey = DetailRegex().Match(string.Concat(row)) is { Success: true } detail ? new Uri(section, detail.Value).AbsoluteUri : null,
                    });
                }
            }
        }

        return new SectionListing { Url = section, Recognised = true, Items = items };
    }

    /// <summary>The files of a row: name in the link ("bilancioprevisione2019-2021.pdf"), title in the next cell.</summary>
    internal static List<DiscoveredDocument> Files(string html, Uri page)
    {
        var files = new List<DiscoveredDocument>();
        foreach (var cells in Markup.Tables(Markup.Clean(html)).SelectMany(t => Markup.Table(t).Rows))
        {
            if (Markup.Links(string.Concat(cells), page).FirstOrDefault(l => l.Url.AbsolutePath.EndsWith("/GetFile.aspx", StringComparison.OrdinalIgnoreCase)) is { } file)
            {
                var note = cells.Count > 1 ? Markup.Text(cells[1]) : string.Empty;
                files.Add(new DiscoveredDocument(file.Url.AbsoluteUri, note.Length > 0 ? $"{note} ({file.Text})" : file.Text, TitleParser.Format(file.Text)));
            }
        }

        return files.DistinctBy(f => f.Url).ToList();
    }

    private static string Json(string text)
    {
        try
        {
            using var document = JsonDocument.Parse($"\"{text}\"");
            return document.RootElement.GetString() ?? text;
        }
        catch (JsonException)
        {
            return text;
        }
    }

    [GeneratedRegex(@"^.*/atti/", RegexOptions.IgnoreCase)]
    private static partial Regex PortalRegex();

    [GeneratedRegex(@"\bvar\s+array\s*=\s*\[\{""Descrizione"".*?(?:\];|</script>)", RegexOptions.Singleline)]
    private static partial Regex MenuRegex();

    [GeneratedRegex(@"""Descrizione"":""(?<name>(?:[^""\\]|\\.)*)""\s*,\s*(?:""Elementi"":\s*(?<count>\d+)\s*,\s*)?""Tipo"":""(?<type>[^""]+)""\s*,\s*""Livello"":""(?<level>\d)""")]
    private static partial Regex EntryRegex();

    [GeneratedRegex(@"AmministrazioneTrasparenteDett\.aspx\?ID_INCA=\d+", RegexOptions.IgnoreCase)]
    private static partial Regex DetailRegex();

    [GeneratedRegex(@"^(?:periodo|trimestre|anno|titolo|descrizione)\b")]
    private static partial Regex TitleColumnRegex();

    [GeneratedRegex(@"nominativo|beneficiario|codice fiscale|cognome|incaricato")]
    private static partial Regex PersonRegex();
}
