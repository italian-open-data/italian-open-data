using ItalianOpenData.Checks;
using ItalianOpenData.Discovery;
using ItalianOpenData.Loading;
using ItalianOpenData.Model;
using ItalianOpenData.Survey;
using ItalianOpenData.Util;
using ItalianOpenData.Yaml;

namespace ItalianOpenData.Database;

/// <summary>One update, as in the table <c>run</c>.</summary>
public sealed record RunRow(long Id, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt, string? SourceCommit);

/// <summary>
/// One step of an update that learned something, as in the table <c>run_step</c>: how long it took and what it did, to see where the
/// time goes. The counts are null for a step that counts nothing.
/// </summary>
/// <param name="Failed">Of those done, the ones without an answer, or with an error of the server.</param>
/// <param name="LeftAlone">Of those due, the ones not asked for because their provider refuses or does not answer.</param>
public sealed record StepRow(long RunId, string Step, DateTimeOffset StartedAt, DateTimeOffset FinishedAt, int? Due, int? Done, int? Failed, int? LeftAlone);

/// <summary>What a step had to read and what became of it (<see cref="StepRow"/>).</summary>
public sealed record StepCount(int Due, int Done, int Failed, int LeftAlone);

/// <summary>One row of the table <c>change</c>, with the address instead of its number.</summary>
public sealed record ChangeRow(
    long? RunId, DateTimeOffset At, string Entity, string? IstatCode, string? DatasetId, string? Url, string Field, string? OldValue, string? NewValue);

/// <summary>What the program knows at a moment: the part of the data whose changes are written down.</summary>
public sealed record Known(Repository Repository, SurveyFile Survey, DiscoveryFile Discoveries, StateFile Links);

/// <summary>
/// What appeared, changed or disappeared between two moments. Only codes, dates, outcomes and addresses: never a title or
/// the name of a file (docs/STORAGE.md, "Personal data").
/// </summary>
public static class ChangeLog
{
    public static List<ChangeRow> Between(Known before, Known after, long? run, DateTimeOffset now)
    {
        var changes = new List<ChangeRow>();
        Surveys(changes, before.Survey, after.Survey, run);
        Editions(changes, before.Discoveries, after.Discoveries, run);
        Records(changes, before.Repository, after.Repository, run, now);
        Links(changes, before.Links, after, run);
        return changes;
    }

    private static void Surveys(List<ChangeRow> changes, SurveyFile before, SurveyFile after, long? run)
    {
        var old = before.Municipalities.ToDictionary(e => e.IstatCode, StringComparer.Ordinal);
        foreach (var e in after.Municipalities)
        {
            if (!old.TryGetValue(e.IstatCode, out var was) || ReferenceEquals(was, e))
            {
                continue; // the first survey is no change
            }

            Add("result", was.Result, e.Result);
            Add("transparency_platform", was.TransparencyPlatform, e.TransparencyPlatform);

            void Add(string field, string? from, string? to)
            {
                if (from != to)
                {
                    changes.Add(new ChangeRow(run, e.SurveyedAt, "survey", e.IstatCode, null, null, field, from, to));
                }
            }
        }
    }

    /// <summary>
    /// The periods a section shows. Two readings that both worked are compared: a page that did not open has lost nothing,
    /// and the first reading of a municipality found everything at once.
    /// </summary>
    private static void Editions(List<ChangeRow> changes, DiscoveryFile before, DiscoveryFile after, long? run)
    {
        var old = before.Municipalities.ToDictionary(m => m.IstatCode, StringComparer.Ordinal);
        foreach (var m in after.Municipalities)
        {
            if (!old.TryGetValue(m.IstatCode, out var was) || ReferenceEquals(was, m) || was.Problem is not null || m.Problem is not null)
            {
                continue;
            }

            var periodsBefore = was.Datasets.ToDictionary(d => d.Dataset, Periods, StringComparer.Ordinal);
            foreach (var d in m.Datasets)
            {
                if (!periodsBefore.TryGetValue(d.Dataset, out var had))
                {
                    continue; // a dataset the program did not look for
                }

                var (has, at) = (Periods(d), d.ReadAt ?? m.DiscoveredAt);
                changes.AddRange(has.Except(had, StringComparer.Ordinal).Select(p => new ChangeRow(run, at, "edition", m.IstatCode, d.Dataset, null, "period", null, p)));
                changes.AddRange(had.Except(has, StringComparer.Ordinal).Select(p => new ChangeRow(run, at, "edition", m.IstatCode, d.Dataset, null, "period", p, null)));
            }
        }

        static List<string> Periods(DatasetDiscovery d) => d.Editions.Select(e => e.Period).ToList();
    }

    /// <summary>The status of a record, its latest period and who answers for it: a record that appears has only the status.</summary>
    private static void Records(List<ChangeRow> changes, Repository before, Repository after, long? run, DateTimeOffset now)
    {
        var old = before.Municipalities.ToDictionary(m => m.Info.IstatCode, StringComparer.Ordinal);
        foreach (var m in after.Municipalities)
        {
            var istat = m.Info.IstatCode;
            var had = old.GetValueOrDefault(istat)?.Datasets;
            foreach (var id in m.Datasets.Keys.Union(had?.Keys ?? [], StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                var (was, current) = (Written(had?.GetValueOrDefault(id)), Written(m.Datasets.GetValueOrDefault(id)));
                if (ReferenceEquals(was, current))
                {
                    continue;
                }

                Add("status", Status(was), Status(current));
                if (was is not null && current is not null)
                {
                    Add("period", Latest(was), Latest(current));
                    Add("origin", Origin(was), Origin(current));
                }

                void Add(string field, string? from, string? to)
                {
                    if (from != to)
                    {
                        changes.Add(new ChangeRow(run, now, "record", istat, id, null, field, from, to));
                    }
                }
            }
        }

        static DatasetRecord? Written(DatasetRecord? r) => r is null || DatabaseBuilder.IsTemplate(r) ? null : r;
        static string? Status(DatasetRecord? r) => r is null ? null : EnumText.ToSnake(r.Status);
        static string? Latest(DatasetRecord r) => DiscoveryApplier.LatestPeriod(r)?.ToString();
        static string Origin(DatasetRecord r) => DatabaseBuilder.Origin(r);
    }

    /// <summary>A different outcome, or a different content. "Not modified" is a link that works, with the content seen before.</summary>
    private static void Links(List<ChangeRow> changes, StateFile before, Known after, long? run)
    {
        Dictionary<string, CheckTarget>? targets = null;
        foreach (var (url, link) in after.Links.Urls)
        {
            if (!before.Urls.TryGetValue(url, out var was) || ReferenceEquals(was, link))
            {
                continue;
            }

            Add("outcome", Outcome(was), Outcome(link));
            if (was.Sha256 is not null && link.Sha256 is not null)
            {
                Add("sha256", was.Sha256, link.Sha256);
            }

            void Add(string field, string from, string to)
            {
                if (from == to)
                {
                    return;
                }

                // The first dataset that lists it stands for all.
                targets ??= Checker.CollectTargets(after.Repository, null).DistinctBy(t => t.Url, StringComparer.Ordinal).ToDictionary(t => t.Url, StringComparer.Ordinal);
                var target = targets.GetValueOrDefault(url);
                changes.Add(new ChangeRow(run, link.LastCheckedAt, "link", target?.IstatCode, target?.ExpectedId, url, field, from, to));
            }
        }

        static string Outcome(UrlState s) => WorkingOutcome(s.Outcome);
    }

    internal static string WorkingOutcome(string outcome) => outcome == EnumText.ToSnake(Checks.Outcome.NotModified) ? EnumText.ToSnake(Checks.Outcome.Ok) : outcome;
}
