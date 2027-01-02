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

    /// <summary>For a company with a page for each municipality, how the page is made: each is then read, by <see cref="CalendarPages"/>.</summary>
    public CalendarParts? Parts { get; init; }
}

/// <summary>The parts a company's page of a municipality is made of.</summary>
/// <param name="Prefix">How the id of every part begins: "sez-". A part ends where the next begins.</param>
/// <param name="Calendar">The id of the one with the calendars.</param>
/// <param name="Sections">What else it speaks of: where the recycling centre is and when it opens, the notices.</param>
public sealed record CalendarParts(string Prefix, string Calendar, IReadOnlyList<CalendarSection> Sections);

/// <param name="Kind">One of <see cref="WasteCalendars.SectionKinds"/>.</param>
/// <param name="Ids">The ids it can have; the first that is in the page.</param>
public sealed record CalendarSection(string Kind, IReadOnlyList<string> Ids);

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
        foreach (var line in Lines(Markup.Clean(Encoding.UTF8.GetString(page))))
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

        return ([.. counts.OrderBy(c => c.IstatCode, StringComparer.Ordinal)], elsewhere);

        static string Name(Match match) => Uri.UnescapeDataString(match.Groups["name"].Value).Replace('_', ' ').Trim();

        string? Municipality(string name) => places.InProvinces(
            rules.Names.GetValueOrDefault(name) ?? rules.Names.Where(n => n.Key.Contains('.', StringComparison.Ordinal)).Aggregate(name, (whole, n) => whole.Replace(n.Key, n.Value, StringComparison.Ordinal)), rules.Provinces);
    }

    /// <summary>
    /// What the company's page of a municipality has: a calendar, with its year when a file or the words beside it say one, and the
    /// other parts, each with what leads to it. Null when it is not a page made of these parts.
    /// </summary>
    public static List<NationalCount>? ReadPage(CalendarParts parts, NationalCount known, string html, DateOnly today, DateTimeOffset now)
    {
        html = Markup.Clean(html);
        var ids = IdRegex().Matches(html).Where(m => m.Groups["id"].Value.StartsWith(parts.Prefix, StringComparison.Ordinal)).ToList();
        if (ids.Count == 0)
        {
            return null;
        }

        var (files, years) = (0, new List<int>());
        foreach (var (at, _) in ids.Index().Where(x => x.Item.Groups["id"].Value == parts.Calendar))
        {
            var part = html[ids[at].Index..(at + 1 < ids.Count ? ids[at + 1].Index : html.Length)];
            var names = FileRegex().Matches(part).Select(m => m.Groups["name"].Value).ToList(); // the folder has the year it was put there
            files += names.Count;
            years.AddRange(names.Append(Markup.Text(part[(part.IndexOf('>', StringComparison.Ordinal) + 1)..])).SelectMany(s => YearRegex().Matches(s)).Select(m => int.Parse(m.ValueSpan, CultureInfo.InvariantCulture)).Where(y => y <= today.Year + 1));
        }

        var counts = new List<NationalCount>
        {
            files == 0 ? known with { Kind = ServicePage, Edition = null, ReadAt = now }
                : known with { Kind = Kind, Edition = Best(years, today.Year) is { } year ? new DateOnly(year, 12, 31) : null, ReadAt = now },
        };
        var has = ids.Select(m => m.Groups["id"].Value).ToHashSet(StringComparer.Ordinal);
        counts.AddRange(parts.Sections.Select(s => (s.Kind, Id: s.Ids.FirstOrDefault(has.Contains))).Where(s => s.Id is not null).Select(s => new NationalCount(known.IstatCode, s.Kind, 1, Code: "#" + s.Id)));
        return counts;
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

    [GeneratedRegex("""\sid\s*=\s*["'](?<id>[^"']+)["']""", RegexOptions.IgnoreCase)]
    private static partial Regex IdRegex();

    [GeneratedRegex("""\shref\s*=\s*["'](?:[^"']*/)?(?<name>[^"'/]+\.(?:pdf|jpe?g|png))["']""", RegexOptions.IgnoreCase)]
    private static partial Regex FileRegex();

    [GeneratedRegex(@"(?<!\d)20[2-9]\d(?!\d)")]
    private static partial Regex YearRegex();

    [GeneratedRegex(@"<loc>\s*(?<to>[^<\s]+)\s*</loc>", RegexOptions.IgnoreCase)]
    private static partial Regex MapRegex();

    [GeneratedRegex("""<(?:a\b[^>]*?\shref|option\b[^>]*?\svalue)\s*=\s*(?<q>["'])(?<to>.*?)\k<q>[^>]*>(?<text>.*?)(?=</a\b|</option\b|<option\b|</select\b)""", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex LinkRegex();
}
