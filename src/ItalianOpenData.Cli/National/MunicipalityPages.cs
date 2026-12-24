using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ItalianOpenData.Transit;
using ItalianOpenData.Util;
using ItalianOpenData.Web;

namespace ItalianOpenData.National;

/// <summary>
/// Data a national body publishes with a page for each municipality and no file for all of them, as the reports on the traffic
/// fines: one file has the code of every municipality, and each page says for which years there is something.
/// </summary>
/// <param name="Codes">The JSON file with the codes the publisher gives to the municipalities.</param>
/// <param name="Page">The page of one, with <see cref="CodeMark"/> in place of its code.</param>
/// <param name="YearPattern">Its first group is a year with something published.</param>
/// <param name="NonePattern">What the page says when there is nothing: a page with neither is not understood.</param>
/// <param name="Due">The month and the day by which the year before should be there.</param>
public sealed record NationalPages(
    string Id, string Dataset, string Title, string? TitleIt, string Codes, string Page, Regex YearPattern, Regex NonePattern, (int Month, int Day) Due,
    string Publisher, string? License, string LandingPage)
{
    public const string CodeMark = "{code}";

    /// <summary>The last year that should be there on this day.</summary>
    public int ExpectedYear(DateOnly today) => today.Year - (today >= new DateOnly(today.Year, Due.Month, Due.Day) ? 1 : 2);
}

/// <summary>
/// Reads those pages one at a time, always with the pause between two requests to the same site: thousands of pages take hours,
/// so they are read while an update does the rest, and what is left waits for the next one. A page that has the last year
/// expected is not asked for again until the year after.
/// </summary>
public sealed class MunicipalityPages(PoliteFetcher web, FormerCodes former, IReadOnlyList<(string IstatCode, string Name, string Region)> municipalities, Func<DateTimeOffset> clock, TextWriter log)
{
    /// <summary>What a count of these pages is called: how many years have a report.</summary>
    public const string Kind = "report";

    /// <summary>So many in a row that cannot be read, and the site is left alone.</summary>
    private const int MaxFailures = 5;

    /// <summary>How long before asking again a page that did not have the year expected.</summary>
    private static readonly TimeSpan Late = TimeSpan.FromDays(45);

    private static readonly TimeSpan CodesAge = TimeSpan.FromDays(90);

    /// <summary>Whether the page of this municipality is to be read now.</summary>
    public static bool IsDue(NationalPages pages, NationalCount known, DateTimeOffset now) =>
        known.ReadAt is not { } at || ((known.Edition?.Year ?? 0) < pages.ExpectedYear(DateOnly.FromDateTime(now.UtcDateTime)) && now - at >= Late);

    /// <summary>Reads what is due until told to stop. Null when nothing was.</summary>
    public async Task<NationalSourceState?> RunAsync(NationalPages pages, NationalSourceState? before, Func<bool> stop, CancellationToken cancellationToken)
    {
        var now = clock();
        if (before is { Reason: not null } && Rotation.DueAt(new Attempt(before.AttemptedAt, Reasons.Parse(before.Reason), before.Failures), pages.Id, TimeSpan.FromDays(30)) > now)
        {
            return null; // the site refused us, or did not answer: it is not time to try again
        }

        var state = NationalIndexer.Described(before ?? new NationalSourceState { Id = pages.Id, Dataset = pages.Dataset, Title = pages.Title, Address = pages.Codes, Publisher = pages.Publisher, LandingPage = pages.LandingPage, AttemptedAt = default }, pages);
        var counts = state.Municipalities.ToDictionary(c => c.IstatCode, StringComparer.Ordinal);
        if (state.ReadAt is not { } codesAt || now - codesAt >= CodesAge || state.ReaderVersion != NationalReaders.Version)
        {
            var file = await web.DownloadAsync(new Uri(pages.Codes), 20 * 1024 * 1024, cancellationToken);
            if (!file.Ok)
            {
                return Failed(Reasons.OfRequest(file.Status, file.Problem), file.Problem);
            }

            Dictionary<string, string> codes;
            try
            {
                codes = ReadCodes(file.Content!, former, municipalities);
            }
            catch (InvalidDataException ex)
            {
                return Failed(Reason.Unreadable, ex.Message);
            }

            foreach (var (istat, code) in codes)
            {
                // Another code is another page: what was read under the old one no longer counts.
                counts[istat] = counts.GetValueOrDefault(istat) is { } count && count.Code == code ? count : new NationalCount(istat, Kind, 0, null, code);
            }

            state = state with { ReadAt = now, ReaderVersion = NationalReaders.Version, Bytes = file.Content!.Length };
        }

        // Every day in another order: a few pages that never open cannot keep the others waiting.
        var due = counts.Values.Where(c => IsDue(pages, c, now)).OrderBy(c => Rotation.Fraction($"{c.IstatCode}{now:yyyyMMdd}")).ToList();
        if (due.Count == 0 && state.ReadAt == before?.ReadAt)
        {
            return null;
        }

        var (read, inARow) = (0, 0);
        foreach (var count in due)
        {
            if (stop())
            {
                break;
            }

            var page = await web.GetAsync(new Uri(PageOf(pages, count.Code!)), cancellationToken);
            if (page.Ok && ReadYears(pages, count.Code!, page.Html ?? "") is { } years)
            {
                counts[count.IstatCode] = count with { Count = years.Count, Edition = years.Count > 0 ? new DateOnly(years.Max, 12, 31) : null, ReadAt = clock() };
                (read, inARow) = (read + 1, 0);
            }
            else if (++inARow == MaxFailures)
            {
                log.WriteLine($"national: {pages.Id}: {read} pages read, then {MaxFailures} in a row that could not be: {page.Problem ?? "not understood"}");
                return Failed(page.Ok ? Reason.Unreadable : Reasons.OfRequest(page.Status, page.Problem), page.Problem ?? "the page says neither that there are reports nor that there are none");
            }
        }

        log.WriteLine($"national: {pages.Id}: {read} pages read of the {due.Count} due; {counts.Values.Count(c => c.Count > 0)} municipalities with a report, {counts.Values.Count(c => c.ReadAt is not null && c.Count == 0)} with none");
        return Done(state) with { AttemptedAt = clock(), Reason = null, Problem = null, Failures = 0 };

        NationalSourceState Done(NationalSourceState s) => s with
        {
            Municipalities = counts.Values.OrderBy(c => c.IstatCode, StringComparer.Ordinal).ToList(),
            ItemCount = counts.Values.Sum(c => c.Count),
            DataDate = counts.Values.Max(c => c.Edition),
        };

        NationalSourceState Failed(Reason reason, string? problem) =>
            Done(state) with { AttemptedAt = clock(), Reason = Reasons.ToText(reason), Problem = problem ?? "unknown", Failures = (before?.Failures ?? 0) + 1 };
    }

    public static string PageOf(NationalPages pages, string code) => pages.Page.Replace(NationalPages.CodeMark, code, StringComparison.Ordinal);

    /// <summary>The years a page has something for; none when it says so; null when it is not the page of this code, or says neither.</summary>
    internal static SortedSet<int>? ReadYears(NationalPages pages, string code, string html)
    {
        if (!html.Contains(code, StringComparison.Ordinal))
        {
            return null;
        }

        var years = new SortedSet<int>(pages.YearPattern.Matches(html).Select(m => int.Parse(m.Groups[1].ValueSpan, CultureInfo.InvariantCulture)));
        return years.Count > 0 || pages.NonePattern.IsMatch(html) ? years : null;
    }

    /// <summary>
    /// The code of each municipality, from {"CO": [{"id": "2050540010", "nome": "ABANO TERME (PD)"}, …]}: the second and third
    /// digits are the region, or the one it was in, and no two municipalities of a region have the same name. The ones that ended say it after the name.
    /// </summary>
    internal static Dictionary<string, string> ReadCodes(byte[] json, FormerCodes former, IReadOnlyList<(string IstatCode, string Name, string Region)> municipalities)
    {
        var places = new NationalPlaces(municipalities, former, MunicipalityMap.Parse("""{"features":[]}"""u8.ToArray()));
        var codes = new Dictionary<string, string>(StringComparer.Ordinal);
        var moved = new List<(string Code, string Name)>();
        try
        {
            using var document = JsonDocument.Parse(json);
            foreach (var item in document.RootElement.GetProperty("CO").EnumerateArray())
            {
                var (code, name) = (item.GetProperty("id").GetString()!, item.GetProperty("nome").GetString()!);
                if (code.Length != 10 || !code.All(char.IsAsciiDigit) || name.Contains("cessat", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var region = int.Parse(code.AsSpan(1, 2), CultureInfo.InvariantCulture);
                if (region is < 1 or > 20)
                {
                    throw new InvalidDataException($"{code} is not the code of a municipality");
                }

                name = name.IndexOf('(', StringComparison.Ordinal) is > 0 and var end ? name[..end] : name;
                if (Find(code, name, NationalPlaces.Regions[region - 1]) is { } istat)
                {
                    codes.TryAdd(istat, code);
                }
                else
                {
                    moved.Add((code, name));
                }
            }

            // Some passed to another region and kept the code of the old one (Sappada, Novafeltria): the name, if only one has it.
            foreach (var (code, name) in moved)
            {
                if (Find(code, name, null) is { } istat)
                {
                    codes.TryAdd(istat, code);
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException($"the codes of the municipalities cannot be read: {ex.Message}", ex);
        }

        string? Find(string code, string name, string? region) => places.Find(new NationalItem(Kind, code, null, null, name.Trim(), null, Region: region));

        return codes.Count * 2 >= municipalities.Count ? codes : throw new InvalidDataException($"the file has the codes of {codes.Count} of our municipalities only: it may be cut short");
    }
}
