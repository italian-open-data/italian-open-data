namespace ItalianOpenData.Model;

/// <summary>How often a dataset is expected to get a new edition.</summary>
public enum Frequency
{
    Annual,
    Semiannual,
    Quarterly,
    Monthly,

    /// <summary>Published when something happens (e.g. a new town plan). Timeliness cannot be judged.</summary>
    OnEvent,

    /// <summary>A live feed (e.g. GTFS-Realtime). Only availability can be judged.</summary>
    Continuous,

    /// <summary>A single, always up-to-date edition (e.g. the bus timetable in force).</summary>
    Current,
}

public enum Priority
{
    High,
    Medium,
    Low,
}

/// <summary>Who is expected to publish a dataset.</summary>
public enum Holder
{
    Municipality,
    Other,
}

public enum DatasetStatus
{
    Published,
    Missing,
    NotApplicable,
    ToVerify,
}

public enum SizeClass
{
    Small,
    Medium,
    Large,
}

public static class EnumExtensions
{
    public static int Weight(this Priority priority) => priority switch
    {
        Priority.High => 3,
        Priority.Medium => 2,
        _ => 1,
    };

    public static bool IsPeriodic(this Frequency frequency) =>
        frequency is Frequency.Annual or Frequency.Semiannual or Frequency.Quarterly or Frequency.Monthly;

    /// <summary>The period kind editions must use, or null when any kind is accepted.</summary>
    public static PeriodKind? ExpectedPeriodKind(this Frequency frequency) => frequency switch
    {
        Frequency.Annual => PeriodKind.Year,
        Frequency.Semiannual => PeriodKind.Semester,
        Frequency.Quarterly => PeriodKind.Quarter,
        Frequency.Monthly => PeriodKind.Month,
        Frequency.Current or Frequency.Continuous => PeriodKind.Current,
        _ => null,
    };
}
