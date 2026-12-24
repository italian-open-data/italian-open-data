using System.Globalization;
using System.Net;
using System.Text;
using ItalianOpenData.National;

namespace ItalianOpenData.Site;

/// <summary>
/// What the national lists say of a municipality (docs/STORAGE.md, "National lists"): how many pharmacies and schools it
/// has, who says so, of which day, and where the list is. They speak of the municipalities closed to programs, too.
/// </summary>
public static class NationalLists
{
    /// <summary>One list, and what it has in one municipality.</summary>
    public sealed record Source(NationalSourceState List, IReadOnlyList<NationalCount> Counts);

    /// <summary>The lists of every municipality, and the datasets for which finding nothing is an answer.</summary>
    public sealed class Answers
    {
        private readonly ILookup<string, Source> _sources;
        private readonly HashSet<string> _complete;

        public Answers(NationalFile? national)
        {
            var lists = national?.Sources ?? [];
            _sources = lists
                .SelectMany(s => s.Municipalities.GroupBy(c => c.IstatCode, StringComparer.Ordinal).Select(g => (Istat: g.Key, Source: new Source(s, g.OrderBy(c => Array.IndexOf(Kinds, c.Kind)).ToList()))))
                .OrderBy(s => s.Source.List.Dataset, StringComparer.Ordinal).ThenByDescending(s => s.Source.Counts.Sum(c => c.Count)).ThenBy(s => s.Source.List.Id, StringComparer.Ordinal)
                .ToLookup(s => s.Istat, s => s.Source, StringComparer.Ordinal);
            _complete = lists.GroupBy(s => s.Dataset, StringComparer.Ordinal).Where(g => g.All(s => s.ReadAt is not null)).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        }

        /// <summary>Whether a municipality that is in no list about this dataset has none of it: when they were all read.</summary>
        public bool SaysNone(string istatCode, string dataset) => _complete.Contains(dataset) && !BornFromAnother.Contains(istatCode);

        public IReadOnlyList<Source> Of(string istatCode) => _sources[istatCode].ToList();
    }

    private static readonly string[] Kinds = ["pharmacy", "dispensary", "nursery", "primary", "lower_secondary", "upper_secondary"];

    /// <summary>The provinces of Trento and Bolzano: their nursery schools are in no list of the ministry.</summary>
    private static readonly string[] WithoutNurseries = ["021", "022"];

    /// <summary>
    /// Born from a part of another municipality (Mappano, Misiliscemi): a list can still count what they have
    /// with the municipality they left, so finding nothing is not an answer.
    /// </summary>
    private static readonly string[] BornFromAnother = ["001316", "081025"];

    public static bool AreIndexed(SitePages.Inputs input) => input.National is { Sources.Count: > 0 };

    /// <summary>The page of the list about this dataset that has most here.</summary>
    public static DirectLink? Link(Reading reading, string dataset) =>
        reading.National.FirstOrDefault(s => s.List.Dataset == dataset && DirectLink.IsWeb(s.List.LandingPage)) is { } source ? new DirectLink(source.List.LandingPage, null, null) : null;

    /// <summary>How many there are, for a row; nothing when the dataset is not in a national list.</summary>
    public static string? Count(Reading reading, string dataset) =>
        reading.National.Where(s => s.List.Dataset == dataset).Sum(s => s.Counts.Sum(c => c.Count)) is > 0 and var count ? Num(count) : null;

    /// <summary>The card of a municipality's page.</summary>
    public static void Card(StringBuilder b, SitePages.Inputs input, Reading reading)
    {
        if (!AreIndexed(input))
        {
            return;
        }

        b.Append($"<section class=\"card\" id=\"national\"><h2>{L.T("From the national lists", "Dagli elenchi nazionali")}</h2>");
        b.Append($"<p class=\"note\">{L.T("What the ministries publish about this municipality. We count it, and lead to the official list.", "Che cosa pubblicano i ministeri su questo comune. Noi lo contiamo, e portiamo all'elenco ufficiale.")}</p>");
        foreach (var (place, d) in reading.Score.Datasets.Index())
        {
            var own = reading.National.Where(s => s.List.Dataset == d.Id).ToList();
            if (own.Count == 0 && !input.National!.Sources.Exists(s => s.Dataset == d.Id && s.ReadAt is not null))
            {
                continue;
            }

            b.Append($"<h3>{E(DatasetNames.Short(d))}</h3>");
            if (own.Count == 0)
            {
                b.Append($"<p class=\"empty\">{(reading.States[place] == DatasetState.NoneListed ? L.T("The national list has none in this municipality.", "L'elenco nazionale non ne ha in questo comune.")
                    : BornFromAnother.Contains(reading.Score.IstatCode) ? L.T("The national list has none under this name: it may still count them in the municipality this one was born from.", "L'elenco nazionale non ne ha sotto questo nome: può contarle ancora nel comune da cui questo è nato.")
                    : L.T("We could not read all the lists yet.", "Non abbiamo ancora potuto leggere tutti gli elenchi."))}</p>");
            }
            else
            {
                b.Append("<ul class=\"buses\">");
                foreach (var source in own)
                {
                    Row(b, source);
                }

                b.Append("</ul>");
            }

            if (own.Exists(s => s.Counts.Any(c => c.Kind is not ("pharmacy" or "dispensary"))))
            {
                b.Append($"<p class=\"note\">{L.T("Places counted level by level: a building with two levels counts twice. Schools inside hospitals and prisons are left out.", "Sedi contate grado per grado: un edificio con due gradi vale due. Sono escluse le scuole negli ospedali e nelle carceri.")}");
                b.Append(WithoutNurseries.Any(p => reading.Score.IstatCode.StartsWith(p, StringComparison.Ordinal))
                    ? $" {L.T("The ministry does not list the nursery schools run by this province.", "Il ministero non elenca le scuole dell'infanzia di questa provincia autonoma.")}" : "").Append("</p>");
            }
        }

        b.Append("</section>");
    }

    private static void Row(StringBuilder b, Source source)
    {
        var list = source.List;
        b.Append("<li><p>");
        b.Append(source.Counts[0].Kind is "pharmacy" or "dispensary" ? "" : $"{E(L.It ? list.TitleIt ?? list.Title : list.Title)}: ");
        b.Append(string.Join(" · ", source.Counts.Select(c => $"<b>{Num(c.Count)}</b> {E(Kind(c.Kind, c.Count))}")));
        b.Append(CultureInfo.InvariantCulture, $"</p><p>{E(list.Publisher)}, {L.T("data of", "dati del")} {list.DataDate:yyyy-MM-dd} · <a href=\"{E(list.LandingPage)}\" target=\"_blank\" rel=\"noopener noreferrer\">{L.T("The official list", "L'elenco ufficiale")}</a>");
        if (DirectLink.IsWeb(list.Address))
        {
            b.Append($" · <a href=\"{E(list.Address)}\" rel=\"noopener noreferrer\">{L.T("The file for all of Italy (CSV)", "Il file di tutta Italia (CSV)")}</a>");
        }

        b.Append($" · <small class=\"sub\">{L.T("license", "licenza")}: {E(list.License ?? L.T("not stated", "non indicata"))}</small></p>");
        if (list.Problem is not null)
        {
            var reason = list.Reason is null ? "" : $" ({ReasonsPage.ReasonLabel(Util.Reasons.Parse(list.Reason))})";
            b.Append($"<p class=\"note bad\">{E(L.T($"The last attempt to read it failed{reason}: these are the figures of the last good reading.", $"L'ultimo tentativo di leggerlo non è riuscito{reason}: questi sono i numeri dell'ultima lettura buona."))}</p>");
        }

        b.Append("</li>");
    }

    private static string Kind(string kind, int count) => (kind, count == 1) switch
    {
        ("pharmacy", true) => L.T("pharmacy", "farmacia"),
        ("pharmacy", _) => L.T("pharmacies", "farmacie"),
        ("dispensary", true) => L.T("dispensary", "dispensario"),
        ("dispensary", _) => L.T("dispensaries", "dispensari"),
        ("nursery", _) => L.T("nursery", "dell'infanzia"),
        ("primary", true) => L.T("primary", "primaria"),
        ("primary", _) => L.T("primary", "primarie"),
        ("lower_secondary", true) => L.T("lower secondary", "media"),
        ("lower_secondary", _) => L.T("lower secondary", "medie"),
        ("upper_secondary", true) => L.T("upper secondary", "superiore"),
        ("upper_secondary", _) => L.T("upper secondary", "superiori"),
        _ => kind.Replace('_', ' '),
    };

    private static string Num(int value) => L.N(value, "#,0");

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
