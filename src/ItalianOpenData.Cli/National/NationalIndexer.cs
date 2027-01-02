using System.Collections.Concurrent;
using System.Globalization;
using ItalianOpenData.Util;
using ItalianOpenData.Web;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.National;

/// <summary>
/// Reads the national lists that are due: finds the latest edition, opens it once, counts what each municipality has, and
/// throws it away. An edition already read is not downloaded again. What cannot be read keeps what was known, with the reason.
/// </summary>
/// <param name="places">How to give an item to a municipality; asked for only when a list is opened. Null: not to be had now.</param>
/// <param name="taxCodes">The municipality of each tax code, for a search that knows the bodies by it. Null: not to be had now.</param>
public sealed class NationalIndexer(PoliteFetcher web, Func<Task<NationalPlaces?>> places, Func<DateTimeOffset> clock, TextWriter log, Func<Task<IReadOnlyDictionary<string, string>?>>? taxCodes = null)
{
    /// <summary>The largest file today, the state schools, is 13 MB.</summary>
    private const int MaxBytes = 200 * 1024 * 1024;

    private readonly ConcurrentDictionary<Uri, Task<WebPage>> _pages = new();

    /// <summary>The lists to read now: as everything else in the index, plus the ones whose entry in the catalog changed.</summary>
    public static List<NationalSource> Due(NationalCatalog catalog, NationalFile known, TimeSpan maxAge, DateTimeOffset now)
    {
        var states = known.Sources.ToDictionary(s => s.Id, StringComparer.Ordinal);
        return Rotation.Select(
            catalog.Sources,
            s => states.GetValueOrDefault(s.Id) is { } state && state.ReaderVersion == NationalReaders.Version && Edition(s, state.Address) is not null
                ? new Attempt(state.AttemptedAt, Reasons.Parse(state.Reason) is Reason.Unreadable ? Reason.NotFound : Reasons.Parse(state.Reason), state.Failures) // a server can send an error in place of the file: a day later, not a week
                : null,
            s => s.Id,
            maxAge,
            now);
    }

    /// <summary>For a file that cannot be read: whether it is a web page or a message, sent in its place.</summary>
    private static string Instead(byte[] content) => content.AsSpan(content.AsSpan().StartsWith("\uFEFF"u8) ? 3 : 0).TrimStart(" \t\r\n"u8) switch
    {
        [(byte)'<', ..] => $" (a page of {content.Length} bytes came instead)",
        [(byte)'{', ..] => $" (a message of {content.Length} bytes came instead)",
        [] => " (it is empty)",
        _ => string.Empty,
    };

    /// <summary>The new readings in place of the old ones; what left the catalog leaves the index too.</summary>
    public static NationalFile Merge(NationalCatalog catalog, NationalFile known, IEnumerable<NationalSourceState> read)
    {
        var states = known.Sources.ToDictionary(s => s.Id, StringComparer.Ordinal);
        foreach (var state in read)
        {
            states[state.Id] = state;
        }

        return new NationalFile
        {
            Sources = catalog.Sources.Where(s => states.ContainsKey(s.Id)).Select(s => Described(states[s.Id], s))
                .Concat(catalog.Pages.Where(p => states.ContainsKey(p.Id)).Select(p => Described(states[p.Id], p))).OrderBy(s => s.Id, StringComparer.Ordinal).ToList(),
        };
    }

    /// <summary>Reads these lists, one after the other: they are few, on two or three servers.</summary>
    public async Task<IReadOnlyList<NationalSourceState>> RunAsync(IReadOnlyList<NationalSource> sources, NationalFile known, Func<bool> stop, CancellationToken cancellationToken)
    {
        var results = new List<NationalSourceState>();
        foreach (var source in sources)
        {
            if (stop())
            {
                break;
            }

            var before = known.Sources.Find(s => s.Id == source.Id);
            if (await ReadAsync(source, before, cancellationToken) is not { } state)
            {
                log.WriteLine($"national: {source.Id}: not read, {(source.Reader == NationalReader.Tenders ? "the tax codes" : "the boundaries")} of the municipalities did not arrive");
                continue;
            }

            results.Add(state);
            log.WriteLine($"national: {source.Id}: " + (state.Problem is not null ? $"{state.Reason}: {state.Problem}"
                : state.ReadAt == before?.ReadAt && before is not null ? $"the edition of {state.DataDate:yyyy-MM-dd} is still the latest"
                : $"{state.ItemCount} items in {state.Municipalities.DistinctBy(m => m.IstatCode).Count()} municipalities, {(state.DataDate is null ? "with no date" : $"data of {state.DataDate:yyyy-MM-dd}")}{(state.ItemsElsewhere > 0 ? $"; {state.ItemsElsewhere} in no municipality of the index" : "")}"));
        }

        return results;
    }

    /// <summary>Null when it could not even be tried, for a reason that is not the publisher's.</summary>
    private async Task<NationalSourceState?> ReadAsync(NationalSource source, NationalSourceState? before, CancellationToken cancellationToken)
    {
        var failures = before?.Failures ?? 0;
        var landing = source.LandingPage;
        if (source.Reader == NationalReader.Tenders)
        {
            return await SearchAsync();
        }

        if (source is not { VersionPage: { } versions, VersionPattern: { } pattern })
        {
            return await ReadFilesAsync([(string.Empty, null)], null);
        }

        var page = await _pages.GetOrAdd(versions, url => web.GetAsync(url, cancellationToken)); // the same for the four lists of schools
        if (!page.Ok)
        {
            return Failed(Reasons.OfRequest(page.Status, page.Problem), page.Problem);
        }

        var editions = new List<(string Name, DateOnly Day)>();
        foreach (var name in pattern.Matches(page.Html ?? string.Empty).Select(m => m.Groups[1].Value).Distinct(StringComparer.Ordinal))
        {
            if (DayOf(name.Length == 4 ? name + source.YearDay : name) is not { } day)
            {
                return Failed(Reason.Unreadable, $"the name of the edition, '{name}', is not a year and does not end with a day");
            }

            editions.Add((name, day));
        }

        // The pages list the past editions too, in an order of their own.
        // A company can publish the calendars of the next year long before it begins.
        var thisYear = clock().Year;
        editions = source.Calendars is not null ? editions.Where(e => e.Day.Year == WasteCalendars.Best(editions.Select(o => o.Day.Year), thisYear)).Take(1).ToList()
            : source.Since is { } since
            ? editions.Where(e => e.Day >= since).OrderBy(e => e.Day).ToList()
            : editions.OrderBy(e => e.Day).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).TakeLast(1).ToList();
        if (editions.Count == 0)
        {
            return Failed(Reason.Unreadable, "the publisher's page names no edition");
        }

        // Some publishers have a page for each edition, and only that says where the file is.
        if (source is { EditionPage: { } editionPage, FilePattern: { } filePattern })
        {
            var (edition, day) = editions[0];
            var address = new Uri(editionPage.Replace(NationalSource.VersionMark, Uri.EscapeDataString(edition), StringComparison.Ordinal));
            var own = await _pages.GetOrAdd(address, url => web.GetAsync(url, cancellationToken));
            if (!own.Ok)
            {
                return Failed(Reasons.OfRequest(own.Status, own.Problem), own.Problem);
            }

            if (filePattern.Match(own.Html ?? string.Empty) is not { Success: true } file)
            {
                return Failed(Reason.Unreadable, $"the page of the edition '{edition}' names no file");
            }

            // The day of a page can be the one it was made on, and the page itself say of which quarter the data are.
            if (int.TryParse(file.Groups["quarter"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var quarter) && quarter is >= 1 and <= 4
                && int.TryParse(file.Groups["year"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var year) && year is > 0 and < 9999)
            {
                day = new DateOnly(year, quarter * 3, 1).AddMonths(1).AddDays(-1);
            }

            editions = [(Uri.UnescapeDataString(file.Groups[1].Value), day)];
            landing = address.AbsoluteUri;
        }

        var usable = before is { ReadAt: not null, DataDate: not null } && before.ReaderVersion == NationalReaders.Version && Edition(source, before.Address) is not null ? before : null;
        var due = editions.Where(e => usable is null || source.Calendars is not null || (source.Since is null ? usable.Address != Address(e.Name) || usable.DataDate != e.Day : e.Day > usable.DataDate)).Select(e => (e.Name, (DateOnly?)e.Day)).ToList();
        return due.Count == 0 ? Described(before! with { AttemptedAt = clock(), Reason = null, Problem = null, Failures = 0 }, source) : await ReadFilesAsync(due, usable);

        // Without a day, the last one the file names.
        async Task<NationalSourceState?> ReadFilesAsync(List<(string Name, DateOnly? Day)> files, NationalSourceState? usable)
        {
            if (await places() is not { } where)
            {
                return null;
            }

            foreach (var (name, named) in files)
            {
                var file = await web.DownloadAsync(new Uri(Address(name)), MaxBytes, cancellationToken);
                if (!file.Ok)
                {
                    var reason = Reasons.OfRequest(file.Status, file.Problem);
                    return Failed(reason == Reason.Unreachable && file.Status == 200 ? Reason.Unreadable : reason, file.Problem); // too large
                }

                // The municipalities of a company can be on more pages: one missing would take away those in it.
                var content = file.Content!;
                foreach (var page in source.Calendars?.MorePages ?? [])
                {
                    var more = await web.DownloadAsync(page, MaxBytes, cancellationToken);
                    if (!more.Ok)
                    {
                        return Failed(Reasons.OfRequest(more.Status, more.Problem), $"{page.AbsolutePath}: {more.Problem}");
                    }

                    content = [.. content, (byte)'\n', .. more.Content!];
                }

                try
                {
                    var today = DateOnly.FromDateTime(clock().UtcDateTime);
                    var day = named ?? NationalReaders.LastDay(source.Reader, file.Content!, today, file.LastModified);
                    var (counts, items, elsewhere) = source.Calendars is { } rules ? Calendars(rules, content, day, where) : Count(NationalReaders.Read(source.Reader, file.Content!, today), where);
                    if (items == 0 || (source.Since is null && items - elsewhere < (before?.ItemCount - before?.ItemsElsewhere) / 2))
                    {
                        return Failed(Reason.Unreadable, $"the file holds {items - elsewhere} items in our municipalities, less than half of the edition before: it may be cut short"); // kept until it is whole again
                    }

                    if (source.Reader is NationalReader.Votes or NationalReader.TrafficZones)
                    {
                        counts = counts.ConvertAll(c => c with { Count = 1, Edition = source.Reader == NationalReader.Votes ? day : null }); // two names of the same municipality are one
                    }

                    if (source.Since is not null)
                    {
                        var here = counts.Select(c => c.IstatCode).ToHashSet(StringComparer.Ordinal);
                        counts = [.. counts, .. (usable?.Municipalities ?? []).Where(c => !here.Contains(c.IstatCode))];
                        counts.Sort((a, b) => string.CompareOrdinal(a.IstatCode, b.IstatCode));
                        elsewhere += usable?.ItemsElsewhere ?? 0;
                        items = counts.Count + elsewhere;
                    }

                    // For a list with many editions, the ones already read stay even if the next fails: it goes on from there.
                    before = usable = Read(Address(name), day, content.Length, items, elsewhere, counts);
                }
                catch (InvalidDataException ex)
                {
                    return Failed(Reason.Unreadable, $"{(files.Count > 1 ? name + ": " : "")}{ex.Message}{Instead(file.Content!)}");
                }
            }

            return before;
        }

        (List<NationalCount>, int, int) Calendars(CalendarRules rules, byte[] page, DateOnly? edition, NationalPlaces where)
        {
            var (counts, elsewhere) = WasteCalendars.Read(rules, page, edition, DateOnly.FromDateTime(clock().UtcDateTime), where);
            if (elsewhere.Count > 0)
            {
                log.WriteLine($"national: {source.Id}: no municipality for {string.Join(", ", elsewhere.Take(20).Select(n => $"'{n}'"))}"); // for who keeps the catalog
            }

            return (counts, counts.DistinctBy(c => c.IstatCode).Count() + elsewhere.Count, elsewhere.Count);
        }

        // The notices of the last year, by a public search: there is no file.
        async Task<NationalSourceState?> SearchAsync()
        {
            if (taxCodes is null || await taxCodes() is not { Count: > 0 } codes)
            {
                return null;
            }

            var today = DateOnly.FromDateTime(clock().UtcDateTime);
            var answer = await new TenderNotices(web).CountAsync(new Uri(source.Address), codes, today.AddYears(-1), cancellationToken);
            var items = answer.Counts.Sum(c => c.Count);
            return answer.Problem is not null ? Failed(answer.Reason, answer.Problem)
                : items == 0 || items < before?.ItemCount / 2 ? Failed(Reason.Unreadable, $"the search has {items} notices, less than half of the last time")
                : Read(source.Address, today, answer.Bytes, items, 0, answer.Counts);
        }

        // An edition can also be in a folder of its own, as "2026-01/list_27_01_2026".
        string Address(string edition) => source.Address.Replace(NationalSource.VersionMark, string.Join('/', edition.Split('/').Select(Uri.EscapeDataString)), StringComparison.Ordinal);

        NationalSourceState Read(string address, DateOnly? day, long bytes, int items, int elsewhere, List<NationalCount> counts) => Described(
            new NationalSourceState
            {
                Id = source.Id,
                Dataset = source.Dataset,
                Title = source.Title,
                Address = address,
                Publisher = source.Publisher,
                LandingPage = landing,
                AttemptedAt = clock(),
                ReaderVersion = NationalReaders.Version,
                ReadAt = clock(),
                DataDate = day,
                Bytes = bytes,
                ItemCount = items,
                ItemsElsewhere = elsewhere,
                Municipalities = counts,
            },
            source);

        NationalSourceState Failed(Reason reason, string? problem) => Described(
            (before ?? new NationalSourceState { Id = source.Id, Dataset = source.Dataset, Title = source.Title, Address = source.Address, Publisher = source.Publisher, LandingPage = source.LandingPage, AttemptedAt = default }) with
            {
                AttemptedAt = clock(),
                ReaderVersion = NationalReaders.Version,
                Reason = Reasons.ToText(reason),
                Problem = problem ?? "unknown",
                Failures = failures + 1,
            },
            source);
    }

    private static readonly string[] Months = ["gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre"];

    /// <summary>The day the name of an edition ends with: 20260127, 27_01_2026, or 2026_27_01 as AGCOM writes it; for a month, "maggio-2025", its last day.</summary>
    internal static DateOnly? DayOf(string name) =>
        name.Length >= 10 && DateOnly.TryParseExact(name[^10..], ["dd_MM_yyyy", "yyyy_dd_MM"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day
        : name.Length >= 8 && DateOnly.TryParseExact(name[^8..], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day) ? day
        : name.Split('-') is [.., var word, { Length: 4 } digits] && Array.FindIndex(Months, m => m.Equals(word, StringComparison.OrdinalIgnoreCase)) is >= 0 and var month && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var year) && year > 0
            ? new DateOnly(year, month + 1, DateTime.DaysInMonth(year, month + 1))
        : null;

    /// <summary>How many items of each kind a municipality has; how many there are in all, and how many are in none.</summary>
    internal static (List<NationalCount> Counts, int Items, int Elsewhere) Count(IEnumerable<NationalItem> items, NationalPlaces places)
    {
        var seen = new HashSet<(string?, string, string)>();
        var counts = new Dictionary<(string Istat, string Kind), int>();
        var elsewhere = 0;
        foreach (var item in items)
        {
            var place = places.Find(item);
            var kind = place is not null && place != item.IstatCode && !places.IsNamed(place, item.Place) ? item.FormerKind ?? item.Kind : item.Kind;
            if (!seen.Add((place ?? item.IstatCode ?? item.CadastralCode, kind, item.Key)))
            {
                continue;
            }

            if (place is null)
            {
                elsewhere++;
            }
            else
            {
                counts[(place, kind)] = counts.GetValueOrDefault((place, kind)) + item.Amount;
            }
        }

        return (counts.Select(c => new NationalCount(c.Key.Istat, c.Key.Kind, c.Value)).OrderBy(c => c.IstatCode, StringComparer.Ordinal).ThenBy(c => c.Kind, StringComparer.Ordinal).ToList(), seen.Count, elsewhere);
    }

    /// <summary>With what the catalog says today, even when the file is not due.</summary>
    private static NationalSourceState Described(NationalSourceState state, NationalSource source) => state with
    {
        Dataset = source.Dataset,
        Title = source.Title,
        TitleIt = source.TitleIt,
        Publisher = source.Publisher,
        License = source.License,
        LandingPage = source.Calendars is not null ? state.ReadAt is null || state.Address.EndsWith(".xml", StringComparison.Ordinal) ? source.LandingPage : state.Address // the page of the year we read; the map of a site is not for a person
            : source.EditionPage?.Split(NationalSource.VersionMark)[0] is { } page && state.LandingPage.StartsWith(page, StringComparison.Ordinal) ? state.LandingPage : source.LandingPage, // the page of the edition we read
        MunicipalityPage = source.MunicipalityPage,
        Region = source.Region,
    };

    internal static NationalSourceState Described(NationalSourceState state, NationalPages pages) => state with
    {
        Dataset = pages.Dataset,
        Title = pages.Title,
        TitleIt = pages.TitleIt,
        Address = pages.Codes,
        Publisher = pages.Publisher,
        License = pages.License,
        LandingPage = pages.LandingPage,
        MunicipalityPage = pages.Page,
    };

    /// <summary>The part of an address that names its edition; null when it is not an address of this source.</summary>
    private static string? Edition(NationalSource source, string address)
    {
        var parts = source.Address.Split(NationalSource.VersionMark, 2);
        return parts.Length == 1 ? address == source.Address ? string.Empty : null
            : address.Length >= parts[0].Length + parts[1].Length && address.StartsWith(parts[0], StringComparison.Ordinal) && address.EndsWith(parts[1], StringComparison.Ordinal)
            ? address[parts[0].Length..^parts[1].Length] : null;
    }
}
