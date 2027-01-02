using ItalianOpenData.Util;
using ItalianOpenData.Web;

namespace ItalianOpenData.National;

/// <summary>
/// The waste companies with a page for each municipality: first who has one, as for the others, then what is in each page, once a
/// month. Always with the pause the site asks between two requests, so they are read while an update does the rest, and what is left
/// waits for the next one. Until its page is read, a municipality has only the link to it: nobody can say there is a calendar.
/// </summary>
/// <param name="list">Reads who has a page: the list of the company, and what is known of it.</param>
public sealed class CalendarPages(PoliteFetcher web, Func<NationalSource, NationalSourceState?, Task<NationalSourceState?>> list, Func<DateTimeOffset> clock, TextWriter log)
{
    /// <summary>So many in a row that cannot be read, and the site is left alone.</summary>
    private const int MaxFailures = 5;

    private static readonly TimeSpan ListAge = TimeSpan.FromDays(7);

    private static readonly TimeSpan PageAge = TimeSpan.FromDays(30);

    /// <summary>Reads what is due until told to stop. Null when nothing was.</summary>
    public async Task<NationalSourceState?> RunAsync(NationalSource source, NationalSourceState? before, Func<bool> stop, CancellationToken cancellationToken)
    {
        var (now, parts, state) = (clock(), source.Calendars!.Parts!, before);
        var listIsDue = before?.ReadAt is null || before.ReaderVersion != NationalReaders.Version || before.Address != source.Address
            || Rotation.DueAt(new Attempt(before.AttemptedAt, Reasons.Parse(before.Reason), before.Failures), source.Id, ListAge) <= now;
        if (listIsDue)
        {
            state = await list(source, before);
            if (state is null)
            {
                return null;
            }

            if (state.Reason is not null)
            {
                return state; // with what was known
            }

            state = state with { Municipalities = Keep(state.Municipalities, before?.Municipalities ?? []) };
        }
        else if (before!.Reason is not null)
        {
            return null; // the site refused us, or did not answer: it is not time to try again
        }

        var counts = state!.Municipalities.ToLookup(c => c.IstatCode, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        // Every day in another order: a few pages that never open cannot keep the others waiting.
        var due = state.Municipalities.Where(c => IsPage(c) && c.Code is not null && (c.ReadAt is not { } at || now - at >= PageAge)).OrderBy(c => Rotation.Fraction($"{c.IstatCode}{now:yyyyMMdd}")).ToList();
        if (due.Count == 0)
        {
            return listIsDue ? state : null;
        }

        var (read, inARow) = (0, 0);
        foreach (var known in due)
        {
            if (stop())
            {
                break;
            }

            var page = await web.GetAsync(new Uri(source.MunicipalityPage!.Split('#')[0].Replace(NationalPages.CodeMark, known.Code, StringComparison.Ordinal)), cancellationToken);
            if (page.Ok && WasteCalendars.ReadPage(parts, known, page.Html ?? "", DateOnly.FromDateTime(now.UtcDateTime), clock()) is { } found)
            {
                counts[known.IstatCode] = found;
                (read, inARow) = (read + 1, 0);
            }
            else if (++inARow == MaxFailures)
            {
                log.WriteLine($"national: {source.Id}: {read} pages read, then {MaxFailures} in a row that could not be: {page.Problem ?? "not understood"}");
                return Done() with
                {
                    AttemptedAt = clock(),
                    Reason = Reasons.ToText(page.Ok ? Reason.Unreadable : Reasons.OfRequest(page.Status, page.Problem)),
                    Problem = page.Problem ?? "the page is not made of the parts we know",
                    Failures = state.Failures + 1,
                };
            }
        }

        var pages = counts.Values.SelectMany(c => c).Where(IsPage).ToList();
        log.WriteLine($"national: {source.Id}: {read} pages read of the {due.Count} due; {pages.Count(c => c.Kind == WasteCalendars.Kind)} municipalities with a calendar, {pages.Count(c => c.Kind != WasteCalendars.Kind)} with a page only");
        return read == 0 && !listIsDue ? null : Done();

        NationalSourceState Done() => state with
        {
            Municipalities = [.. counts.Values.SelectMany(c => c).OrderBy(c => c.IstatCode, StringComparer.Ordinal).ThenBy(c => c.Kind, StringComparer.Ordinal)],
        };
    }

    /// <summary>What was read in a page stays while the company has the same page for the municipality; of the others only the page is known.</summary>
    internal static List<NationalCount> Keep(IEnumerable<NationalCount> listed, IReadOnlyList<NationalCount> known)
    {
        var before = known.ToLookup(c => c.IstatCode, StringComparer.Ordinal);
        return
        [
            .. listed.SelectMany(c => c.Code is not null && before[c.IstatCode].Any(b => IsPage(b) && b.Code == c.Code) ? before[c.IstatCode] : [c with { Kind = WasteCalendars.ServicePage, Edition = null }])
                .OrderBy(c => c.IstatCode, StringComparer.Ordinal).ThenBy(c => c.Kind, StringComparer.Ordinal),
        ];
    }

    private static bool IsPage(NationalCount count) => count.Kind is WasteCalendars.Kind or WasteCalendars.ServicePage;
}
