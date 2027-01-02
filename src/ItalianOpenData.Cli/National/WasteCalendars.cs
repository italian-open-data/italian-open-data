using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ItalianOpenData.Discovery.Adapters;

namespace ItalianOpenData.National;

/// <summary>How the page of a company that collects the waste says which calendar is of which municipality.</summary>
/// <param name="Link">Tried on every link of the page, written as "address text", and on every choice of a list. Its groups: name, of the municipality; code, what leads to it; year.</param>
/// <param name="Provinces">The first three digits of the codes of the municipalities it serves: names are looked for only there.</param>
/// <param name="Names">What it calls some of them, when it is not their name nor the beginning of it; and, with a dot in it, what a short form stands for in any name ("C.se", Canavese).</param>
public sealed record CalendarRules(Regex Link, IReadOnlyList<string> Provinces, IReadOnlyDictionary<string, string> Names)
{
    /// <summary>Other pages that go with the address, read one after the other as if they were one.</summary>
    public IReadOnlyList<Uri> MorePages { get; init; } = [];

    /// <summary>What else the company's page of a municipality speaks of, each in a part of its own.</summary>
    public IReadOnlyList<CalendarSection> Sections { get; init; } = [];

    /// <summary>Who has a page there with no calendar in it, as the link names them: the containers can be open every day.</summary>
    public IReadOnlyList<string> Without { get; init; } = [];
}

/// <summary>A part of the company's page of a municipality: where the recycling centre is and when it opens, the notices.</summary>
/// <param name="Kind">One of <see cref="WasteCalendars.SectionKinds"/>.</param>
/// <param name="Anchor">What leads to it in the page: "#sez-centri-di-raccolta".</param>
/// <param name="Link">Tried on every link, as the one of the calendars: the municipalities it finds, by the group "name", have it.</param>
public sealed record CalendarSection(string Kind, string Anchor, Regex Link)
{
    /// <summary>Who has it too, though no link says so: a notice for many municipalities is filed under one of them.</summary>
    public IReadOnlyList<string> Also { get; init; } = [];
}

/// <summary>
/// The calendars of the waste collection, from the pages where a company lists them all: one page for tens of municipalities.
/// Only where each calendar is and its year are kept, never what it says.
/// </summary>
public static partial class WasteCalendars
{
    /// <summary>The dataset: the municipalities' own sites have it too, so not being with a company we know says nothing.</summary>
    public const string Dataset = "B03";

    public const string Kind = "calendar";

    /// <summary>The page of the company about a municipality, when it has no calendar: it says how the service works, but it is not the data.</summary>
    public const string ServicePage = "waste_page";

    public const string RecyclingCentre = "recycling_centre";

    public const string Notices = "waste_notices";

    public static readonly IReadOnlyList<string> SectionKinds = [RecyclingCentre, Notices];

    /// <summary>In January many still have the calendar of the year before on their page.</summary>
    private const int DaysOfGrace = 31;

    /// <param name="edition">The last day of the year the page is about; null when it does not say.</param>
    /// <returns>One count for each municipality: how many calendars it has (a town can have one for each zone), of which year, and what leads to it when it is one. And the names that are no municipality.</returns>
    public static (List<NationalCount> Counts, IReadOnlyCollection<string> Elsewhere) Read(CalendarRules rules, byte[] page, DateOnly? edition, DateOnly today, NationalPlaces places)
    {
        var found = new Dictionary<string, HashSet<(int? Year, string Code)>>(StringComparer.Ordinal);
        var elsewhere = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lines = Lines(Markup.Clean(Encoding.UTF8.GetString(page))).ToList();
        foreach (var line in lines)
        {
            if (rules.Link.Match(line) is not { Success: true } match)
            {
                continue;
            }

            var name = Name(match);
            if (Municipality(name) is not { } istat)
            {
                elsewhere.Add(name);
                continue;
            }

            var year = int.TryParse(match.Groups["year"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var y) && y is > 2000 and < 2100 ? y : edition?.Year;
            if (!found.TryGetValue(istat, out var calendars))
            {
                found[istat] = calendars = [];
            }

            calendars.Add((year, match.Groups["code"].Value.Replace(" ", "%20", StringComparison.Ordinal)));
        }

        var counts = found.Select(f =>
        {
            var year = Best(f.Value.Select(c => c.Year).OfType<int>(), today.Year);
            var codes = f.Value.Where(c => c.Year == year).Select(c => c.Code).ToList();
            return new NationalCount(f.Key, Kind, codes.Count, year is { } of ? new DateOnly(of, 12, 31) : null, codes is [{ Length: > 0 } one] ? one : null);
        }).ToList();

        var without = rules.Without.Select(Municipality).OfType<string>().ToHashSet(StringComparer.Ordinal);
        counts = counts.ConvertAll(c => without.Contains(c.IstatCode) ? c with { Kind = ServicePage, Edition = null } : c);

        // A section is a part of the page of the municipality: where there are more pages, or none, there is nowhere to lead.
        var own = counts.Where(c => c.Code is not null).Select(c => c.IstatCode).ToHashSet(StringComparer.Ordinal);
        var sections = rules.Sections.SelectMany(s => lines.Select(l => s.Link.Match(l)).Where(m => m.Success).Select(Name).Concat(s.Also).Select(Municipality).OfType<string>().Distinct(StringComparer.Ordinal)
            .Where(own.Contains).Select(istat => new NationalCount(istat, s.Kind, 1, Code: s.Anchor)));
        return ([.. counts.Concat(sections).OrderBy(c => c.IstatCode, StringComparer.Ordinal).ThenBy(c => c.Kind, StringComparer.Ordinal)], elsewhere);

        static string Name(Match match) => Uri.UnescapeDataString(match.Groups["name"].Value).Replace('_', ' ').Trim();

        string? Municipality(string name) => places.InProvinces(
            rules.Names.GetValueOrDefault(name) ?? rules.Names.Where(n => n.Key.Contains('.', StringComparison.Ordinal)).Aggregate(name, (whole, n) => whole.Replace(n.Key, n.Value, StringComparison.Ordinal)), rules.Provinces);
    }

    /// <summary>The year that is good today; otherwise the next one, that companies publish in December; otherwise the last there is.</summary>
    internal static int? Best(IEnumerable<int> years, int today) =>
        years.Distinct().OrderBy(y => y == today ? 0 : 1).ThenBy(y => y > today ? 0 : 1).ThenBy(y => Math.Abs(y - today)).Select(y => (int?)y).FirstOrDefault();

    /// <summary>Whether the year of the calendar is over; a calendar without a year is taken as good.</summary>
    public static bool IsOver(NationalCount calendar, DateOnly today) => IsOver(calendar.Edition?.Year, today);

    public static bool IsOver(int? year, DateOnly today) => year is { } of && new DateOnly(of, 12, 31).AddDays(DaysOfGrace) < today;

    /// <summary>Every link as "address text"; so are the choices of a list, "value text", and the addresses in the map of a site, with no text.</summary>
    private static IEnumerable<string> Lines(string html) =>
        LinkRegex().Matches(html).Select(m => $"{WebUtility.HtmlDecode(m.Groups["to"].Value).Trim()} {Markup.Text(m.Groups["text"].Value)}")
            .Concat(MapRegex().Matches(html).Select(m => $"{WebUtility.HtmlDecode(m.Groups["to"].Value)} "));

    [GeneratedRegex(@"<loc>\s*(?<to>[^<\s]+)\s*</loc>", RegexOptions.IgnoreCase)]
    private static partial Regex MapRegex();

    [GeneratedRegex("""<(?:a\b[^>]*?\shref|option\b[^>]*?\svalue)\s*=\s*(?<q>["'])(?<to>.*?)\k<q>[^>]*>(?<text>.*?)(?=</a\b|</option\b|<option\b|</select\b)""", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex LinkRegex();
}
