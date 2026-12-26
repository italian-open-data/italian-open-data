using System.Net;
using System.Text;
using ItalianOpenData.Model;
using ItalianOpenData.Scoring;

namespace ItalianOpenData.Site;

/// <summary>A theme with the datasets it holds, as places in the list of the datasets of a municipality.</summary>
/// <param name="Optional">None of its datasets is mandatory: published by choice, so nobody is behind for not having them.</param>
/// <param name="Own">In a theme with something mandatory, the places of what the municipality itself publishes: only those count, and what a national list adds is shown beside them. Null: all.</param>
public sealed record Theme(string Id, string Name, string? About, bool Optional, IReadOnlyList<int> Places, IReadOnlyList<int>? Own = null)
{
    public IReadOnlyList<int> Counted => Own ?? Places;
}

/// <summary>How much of a theme a municipality has.</summary>
/// <param name="Open">Datasets with a file that opens.</param>
/// <param name="Total">Datasets it could have (without the ones that do not apply to it).</param>
/// <param name="Unknown">Datasets we looked for, of which we cannot say whether they are there.</param>
/// <param name="Elsewhere">Of the datasets it could have, those we have no open file of, but a national portal has a page for: never in <paramref name="Open"/>.</param>
/// <param name="Waiting">Mandatory datasets new in the catalog, to look for at the next reading: they are in the total, so that a theme is not all there before we have looked.</param>
public sealed record ThemeCount(int Open, int Total, int Unknown, int Waiting, bool AnyFound, bool AnyMissing, int Elsewhere = 0)
{
    /// <summary>We cannot say anything: a site that blocks us, or datasets nobody has looked for.</summary>
    public bool NothingKnown => !AnyFound && !AnyMissing;

    /// <summary>The look of the tile: all open, some open, there but closed, only on a national portal, none.</summary>
    public string Css => Total > 0 && Open == Total ? "full" : Open > 0 ? "part" : AnyFound ? "closed" : Elsewhere > 0 ? "else" : "none";
}

/// <summary>
/// The datasets grouped by what they are about. The catalog says the theme of each (catalog/expected.yaml), so a new
/// dataset adds a line under its theme and never changes the layout of a page.
/// The drawings are from Lucide (https://lucide.dev), version 1.96.0: ISC License, in docs/licenses/lucide.txt.
/// </summary>
public static class Themes
{
    private const string Fallback = """<ellipse cx="12" cy="5" rx="9" ry="3"/><path d="M3 5v14a9 3 0 0 0 18 0V5"/><path d="M3 12a9 3 0 0 0 18 0"/>""";

    private static readonly (string Id, string Svg)[] Drawings =
    [
        ("budget", """<path d="M15.828 14.829a4 4 0 0 1-5.656 0 4 4 0 0 1 0-5.657 4 4 0 0 1 5.656 0"/><path d="M4 3a1 1 0 0 1 1-1 1.3 1.3 0 0 1 .7.2l.933.6a1.3 1.3 0 0 0 1.4 0l.934-.6a1.3 1.3 0 0 1 1.4 0l.933.6a1.3 1.3 0 0 0 1.4 0l.933-.6a1.3 1.3 0 0 1 1.4 0l.934.6a1.3 1.3 0 0 0 1.4 0l.933-.6A1.3 1.3 0 0 1 19 2a1 1 0 0 1 1 1v18a1 1 0 0 1-1 1 1.3 1.3 0 0 1-.7-.2l-.933-.6a1.3 1.3 0 0 0-1.4 0l-.934.6a1.3 1.3 0 0 1-1.4 0l-.933-.6a1.3 1.3 0 0 0-1.4 0l-.933.6a1.3 1.3 0 0 1-1.4 0l-.934-.6a1.3 1.3 0 0 0-1.4 0l-.933.6a1.3 1.3 0 0 1-.7.2 1 1 0 0 1-1-1z"/><path d="M8 12h5"/>"""),
        ("grants", """<path d="M11 15h2a2 2 0 1 0 0-4h-3c-.6 0-1.1.2-1.4.6L3 17"/><path d="m7 21 1.6-1.4c.3-.4.8-.6 1.4-.6h4c1.1 0 2.1-.4 2.8-1.2l4.6-4.4a2 2 0 0 0-2.75-2.91l-4.2 3.9"/><path d="m2 16 6 6"/><circle cx="16" cy="9" r="2.9"/><circle cx="6" cy="5" r="3"/>"""),
        ("staff", """<path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2"/><path d="M16 3.128a4 4 0 0 1 0 7.744"/><path d="M22 21v-2a4 4 0 0 0-3-3.87"/><circle cx="9" cy="7" r="4"/>"""),
        ("organisation", """<rect width="8" height="4" x="8" y="2" rx="1" ry="1"/><path d="M16 4h2a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2"/><path d="M12 11h4"/><path d="M12 16h4"/><path d="M8 11h.01"/><path d="M8 16h.01"/>"""),
        ("assets", """<path d="M10 12h4"/><path d="M10 8h4"/><path d="M14 21v-3a2 2 0 0 0-4 0v3"/><path d="M6 10H4a2 2 0 0 0-2 2v7a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2V9a2 2 0 0 0-2-2h-2"/><path d="M6 21V5a2 2 0 0 1 2-2h8a2 2 0 0 1 2 2v16"/>"""),
        ("territory", """<path d="M14.106 5.553a2 2 0 0 0 1.788 0l3.659-1.83A1 1 0 0 1 21 4.619v12.764a1 1 0 0 1-.553.894l-4.553 2.277a2 2 0 0 1-1.788 0l-4.212-2.106a2 2 0 0 0-1.788 0l-3.659 1.83A1 1 0 0 1 3 19.381V6.618a1 1 0 0 1 .553-.894l4.553-2.277a2 2 0 0 1 1.788 0z"/><path d="M15 5.764v15"/><path d="M9 3.236v15"/>"""),
        ("controls", """<path d="M20 13c0 5-3.5 7.5-7.66 8.95a1 1 0 0 1-.67-.01C7.5 20.5 4 18 4 13V6a1 1 0 0 1 1-1c2 0 4.5-1.2 6.24-2.72a1.17 1.17 0 0 1 1.52 0C14.51 3.81 17 5 19 5a1 1 0 0 1 1 1z"/><path d="m9 12 2 2 4-4"/>"""),
        ("residents", """<path d="m9 12 2 2 4-4"/><path d="M5 7c0-1.1.9-2 2-2h10a2 2 0 0 1 2 2v12H5z"/><path d="M22 19H2"/>"""),
        ("services", """<path d="M8 6v6"/><path d="M15 6v6"/><path d="M2 12h19.6"/><path d="M18 18h3s.5-1.7.8-2.8c.1-.4.2-.8.2-1.2s-.1-.8-.2-1.2l-1.4-5C20.1 6.8 19.1 6 18 6H4a2 2 0 0 0-2 2v10h3"/><circle cx="7" cy="18" r="2"/><path d="M9 18h5"/><circle cx="16" cy="18" r="2"/>"""),
    ];

    /// <summary>The themes that have at least a dataset; a dataset the catalog gives no theme ends in one without a name of its own.</summary>
    public static IReadOnlyList<Theme> Of(Catalog? catalog, IReadOnlyList<DatasetScore> datasets)
    {
        var places = datasets.Select((d, i) => (Dataset: d, Place: i, Theme: catalog?.Dataset(d.Id)?.Theme ?? "")).Where(x => DatasetNames.HasPlace(x.Dataset)).ToLookup(x => x.Theme, StringComparer.Ordinal);
        var known = catalog?.Themes ?? [];
        return known.Select(t => (t.Id, Name: L.It ? t.NameIt ?? t.Name : t.Name, About: L.It ? t.AboutIt ?? t.About : t.About))
            .Append(("", L.T("Datasets", "Dati"), null))
            .Where(t => places.Contains(t.Id))
            .Select(t => new Theme(t.Id, t.Name, t.About, !places[t.Id].Any(x => DatasetNames.IsMandatory(x.Dataset)), places[t.Id].Select(x => x.Place).ToList(),
                places[t.Id].Any(x => DatasetNames.IsMandatory(x.Dataset)) ? places[t.Id].Where(x => x.Dataset.Holder == "municipality").Select(x => x.Place).ToList() : null))
            .ToList();
    }

    /// <summary>What does not apply, is none according to a national list, or may have nothing to publish is left out: it would look like something the municipality does not publish.</summary>
    /// <param name="portals">The places a national portal has for every municipality (<see cref="Portals.Places"/>).</param>
    public static ThemeCount Count(Theme theme, IReadOnlyList<DatasetState> states, IReadOnlySet<int>? portals = null)
    {
        var own = theme.Counted.Select(p => states[p]).Where(s => s is not (DatasetState.NotApplicable or DatasetState.NotSearched or DatasetState.NoneListed or DatasetState.MayBeNone or DatasetState.NothingRecent or DatasetState.NotInTimetables)).ToList();
        var found = own.Count(IsFound);
        var missing = own.Count(s => s == DatasetState.Missing);
        var waiting = theme.Optional ? 0 : theme.Counted.Count(p => states[p] == DatasetState.NotSearched);
        return new ThemeCount(own.Count(s => s == DatasetState.Available), own.Count + waiting, own.Count - found - missing, waiting, found > 0, missing > 0,
            theme.Counted.Count(p => portals?.Contains(p) == true && Portals.Helps(states[p])));
    }

    /// <summary>The dataset is there, whether or not its files open.</summary>
    public static bool IsFound(DatasetState s) => s is DatasetState.Available or DatasetState.Unchecked or DatasetState.Closed or DatasetState.NoPeriod or DatasetState.Expired;

    /// <summary>The top of a theme's box: its drawing, its name, how much there is.</summary>
    public static void Heading(StringBuilder b, Theme theme, string css, string? count, string? elsewhere = null)
    {
        b.Append($"<div class=\"box\"><header><span class=\"th {css}{(theme.Optional ? " opt" : "")}\">{Drawing(theme.Id)}</span><h3>{E(theme.Name)}{(theme.Optional ? $" <small class=\"sub\">{L.T("optional", "facoltativi")}</small>" : "")}</h3>{(count is null ? "" : $"<b>{E(count)}{(elsewhere is null ? "" : $"<small class=\"e\">{E(elsewhere)}</small>")}</b>")}</header>");
        b.Append(theme.About is null ? "" : $"<p class=\"note\">{E(theme.About)}</p>").Append("<ul class=\"rows\">");
    }

    public static string Drawing(string theme) => $"<i class=\"i i-{(theme.Length == 0 ? "none" : theme)}\" aria-hidden=\"true\"></i>";

    /// <summary>
    /// The drawings, in the style sheet all the pages share: each is a mask over the colour of the text, so it needs no
    /// file of its own and works from a local copy too. A theme without a drawing gets the fallback.
    /// </summary>
    public static string Css()
    {
        var b = new StringBuilder("i.i{display:block;background:currentColor;print-color-adjust:exact;-webkit-print-color-adjust:exact;");
        Mask(b, Fallback).Append("}\n@media (forced-colors:active){i.i{forced-color-adjust:none;background:CanvasText}}\n");
        foreach (var (id, svg) in Drawings)
        {
            Mask(b.Append("i.i-").Append(id).Append('{'), svg).Append("}\n");
        }

        return b.ToString();
    }

    private static StringBuilder Mask(StringBuilder b, string svg)
    {
        var drawing = $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"#000\" stroke-width=\"2\" stroke-linecap=\"round\" stroke-linejoin=\"round\">{svg}</svg>"
            .Replace('"', '\'').Replace("#", "%23", StringComparison.Ordinal).Replace("<", "%3C", StringComparison.Ordinal).Replace(">", "%3E", StringComparison.Ordinal);
        var mask = $"url(\"data:image/svg+xml,{drawing}\") center/contain no-repeat";
        return b.Append($"-webkit-mask:{mask};mask:{mask}");
    }

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
