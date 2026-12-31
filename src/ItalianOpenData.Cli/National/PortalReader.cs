using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ItalianOpenData.Transit;
using ItalianOpenData.Util;
using ItalianOpenData.Web;

namespace ItalianOpenData.National;

/// <summary>
/// Reads the file a portal has for each municipality, one at a time and with the pause between two requests to the same site, while an
/// update does the rest: once a month each. Of a file it keeps how many things there are and of when; all the rest is forgotten at once.
/// </summary>
public sealed partial class PortalReader(PoliteFetcher web, IReadOnlyList<string> municipalities, Func<DateTimeOffset> clock, TextWriter log)
{
    /// <summary>Raised when more is read from the files: each gets it at its next monthly reading, and until then says nothing about it (`since` in the catalog).</summary>
    public const int Version = 2;

    /// <summary>Raised to <see cref="Version"/> when something is read differently: the files read by an earlier version are all read again.</summary>
    private const int OldestGood = 1;

    /// <summary>The file of a large city has every one of its streets, contracts and schools.</summary>
    private const int MaxBytes = 40 * 1024 * 1024;

    /// <summary>So many in a row that cannot be read, and the portal is left alone.</summary>
    private const int MaxFailures = 5;

    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    public static bool IsDue(PortalPage? known, DateTimeOffset now) => known is null || known.ReaderVersion < OldestGood || now - known.ReadAt >= MaxAge;

    /// <summary>Reads what is due until told to stop. Null when nothing was.</summary>
    public async Task<PortalState?> RunAsync(Portal portal, IReadOnlyList<PortalLink> links, PortalState? before, Func<bool> stop, CancellationToken cancellationToken)
    {
        var now = clock();
        if (portal.File is null || (before is { Reason: not null } && Rotation.DueAt(new Attempt(before.AttemptedAt, Reasons.Parse(before.Reason), before.Failures), portal.Id, MaxAge) > now))
        {
            return null; // it refused us, or did not answer: it is not time to try again
        }

        // The ones never read first; then in an order that changes every day, so that a few files that never open cannot keep the others waiting.
        var pages = (before?.Municipalities ?? []).ToDictionary(p => p.IstatCode, StringComparer.Ordinal);
        var due = municipalities.Where(m => IsDue(pages.GetValueOrDefault(m), now)).OrderBy(pages.ContainsKey).ThenBy(m => Rotation.Fraction($"{m}{now:yyyyMMdd}")).ToList();
        if (due.Count == 0)
        {
            return null;
        }

        var (read, inARow) = (0, 0);
        foreach (var istat in due)
        {
            if (stop())
            {
                break;
            }

            var file = await web.DownloadAsync(new Uri(PortalCatalog.Address(portal.File, istat, "")), MaxBytes, cancellationToken);
            var figures = file.Ok ? Read(portal, links, istat, file.Content!) : null;
            if (figures is not null)
            {
                pages[istat] = new PortalPage(istat, clock(), Version, figures);
                (read, inARow) = (read + 1, 0);
                continue;
            }

            // Told to slow down or to leave, it leaves at once.
            var reason = file.Ok ? Reason.Unreadable : Reasons.OfRequest(file.Status, file.Problem);
            if (++inARow == MaxFailures || file.RobotsBlocked || reason is Reason.RateLimited or Reason.Refused or Reason.AntiBot)
            {
                var problem = file.Problem ?? "the file of the municipality is not as expected";
                log.WriteLine($"portal: {portal.Id}: {read} files read, then it was left alone: {problem}");
                return State() with { Reason = Reasons.ToText(reason), Problem = problem, Failures = (before?.Failures ?? 0) + 1 };
            }
        }

        log.WriteLine($"portal: {portal.Id}: {read} files read of the {due.Count} due; {pages.Count} municipalities of {municipalities.Count} known");
        return State();

        PortalState State() => new() { Id = portal.Id, AttemptedAt = clock(), Municipalities = pages.Values.OrderBy(p => p.IstatCode, StringComparer.Ordinal).ToList() };
    }

    /// <summary>
    /// How much there is of each dataset. Null when it is not the file of this municipality, or has none of what we look for: every
    /// municipality has payments and incomes, so the file has changed shape.
    /// </summary>
    internal static List<PortalFigure>? Read(Portal portal, IReadOnlyList<PortalLink> links, string istatCode, byte[] json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (portal.Code is not null && Text(Find(document.RootElement, portal.Code)) != istatCode)
            {
                return null;
            }

            var figures = new List<PortalFigure>();
            foreach (var link in links.OrderBy(l => l.Dataset, StringComparer.Ordinal))
            {
                var count = link.Count is null ? null : Number(Find(document.RootElement, link.Count));
                var period = link.Date is null ? null : Period(Text(Find(document.RootElement, link.Date)));
                if (link.Count is not null ? count > 0 : link.Has is not null ? Find(document.RootElement, link.Has) is not null : period is not null)
                {
                    figures.Add(new PortalFigure(link.Dataset, count, period));
                }
            }

            return figures.Count > 0 ? figures : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>What is at a path as "siope.anno_default"; of a list, its last item. Null when there is nothing.</summary>
    private static JsonElement? Find(JsonElement element, string path)
    {
        foreach (var name in path.Split('.'))
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element))
            {
                return null;
            }
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            if (element.GetArrayLength() == 0)
            {
                return null;
            }

            element = element[element.GetArrayLength() - 1];
        }

        return element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? null : element;
    }

    private static int? Number(JsonElement? element) => element is { ValueKind: JsonValueKind.Number } n && n.TryGetInt32(out var value) ? value : null;

    private static string? Text(JsonElement? element) => element is { ValueKind: JsonValueKind.String or JsonValueKind.Number } e ? e.ToString() : null;

    /// <summary>"2026", "2026-12", "2026-12-26": from a day written the Italian way too, or with its time. Null for anything else.</summary>
    internal static string? Period(string? text)
    {
        if (text is null)
        {
            return null;
        }

        if (DateOnly.TryParseExact(text, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            return day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        return PeriodRegex().Match(text) is { Success: true } match ? match.Value.Replace('/', '-') : null;
    }

    [GeneratedRegex(@"^(?:19|20)\d\d(?:[-/](?:0[1-9]|1[0-2])(?:-(?:0[1-9]|[12]\d|3[01])(?=$|T))?)?(?=$|T)", RegexOptions.CultureInvariant)]
    private static partial Regex PeriodRegex();
}
