using System.Globalization;

namespace ItalianOpenData.Model;

public enum PeriodKind
{
    Year,
    Semester,
    Quarter,
    Month,
    Current,
}

/// <summary>
/// The time a dataset edition refers to: "2024", "2024-S1", "2024-Q3", "2024-11" or "current".
/// </summary>
public readonly record struct Period(PeriodKind Kind, int Year, int Index) : IComparable<Period>
{
    public static readonly Period Current = new(PeriodKind.Current, 0, 0);

    public int LengthInMonths => Kind switch
    {
        PeriodKind.Year => 12,
        PeriodKind.Semester => 6,
        PeriodKind.Quarter => 3,
        PeriodKind.Month => 1,
        _ => 0,
    };

    /// <summary>A sequence number: consecutive periods of the same kind differ by one.</summary>
    public int Ordinal => Kind == PeriodKind.Current ? int.MaxValue : StartMonthIndex / LengthInMonths;

    public DateOnly Start => Kind == PeriodKind.Current
        ? DateOnly.MinValue
        : new DateOnly(StartMonthIndex / 12, (StartMonthIndex % 12) + 1, 1);

    private int StartMonthIndex => Kind switch
    {
        PeriodKind.Year => Year * 12,
        PeriodKind.Semester => (Year * 12) + ((Index - 1) * 6),
        PeriodKind.Quarter => (Year * 12) + ((Index - 1) * 3),
        PeriodKind.Month => (Year * 12) + (Index - 1),
        _ => 0,
    };

    public static Period FromOrdinal(PeriodKind kind, int ordinal)
    {
        if (kind == PeriodKind.Current)
        {
            return Current;
        }

        var length = new Period(kind, 2000, 1).LengthInMonths;
        var startMonthIndex = ordinal * length;
        var year = startMonthIndex / 12;
        var index = ((startMonthIndex % 12) / length) + 1;
        return new Period(kind, year, kind == PeriodKind.Year ? 0 : index);
    }

    public Period AddPeriods(int count) => Kind == PeriodKind.Current ? this : FromOrdinal(Kind, Ordinal + count);

    public static bool TryParse(string? text, out Period period)
    {
        period = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        if (text == "current")
        {
            period = Current;
            return true;
        }

        if (text.Length < 4 || !TryYear(text.AsSpan(0, 4), out var year))
        {
            return false;
        }

        if (text.Length == 4)
        {
            period = new Period(PeriodKind.Year, year, 0);
            return true;
        }

        if (text[4] != '-')
        {
            return false;
        }

        var rest = text.AsSpan(5);
        if (rest.Length == 2 && rest[0] == 'S' && rest[1] is '1' or '2')
        {
            period = new Period(PeriodKind.Semester, year, rest[1] - '0');
            return true;
        }

        if (rest.Length == 2 && rest[0] == 'Q' && rest[1] is >= '1' and <= '4')
        {
            period = new Period(PeriodKind.Quarter, year, rest[1] - '0');
            return true;
        }

        if (rest.Length == 2 &&
            int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out var month) &&
            month is >= 1 and <= 12)
        {
            period = new Period(PeriodKind.Month, year, month);
            return true;
        }

        return false;
    }

    /// <summary>
    /// The most recent period whose edition should already be published on <paramref name="today"/>,
    /// given that an edition is due <paramref name="dueAfterMonths"/> months after the period starts.
    /// </summary>
    public static Period ExpectedLatest(PeriodKind kind, int dueAfterMonths, DateOnly today)
    {
        if (kind == PeriodKind.Current)
        {
            return Current;
        }

        var length = new Period(kind, 2000, 1).LengthInMonths;
        var todayMonthIndex = (today.Year * 12) + (today.Month - 1);
        var ordinal = (int)Math.Floor((todayMonthIndex - dueAfterMonths) / (double)length);
        return FromOrdinal(kind, ordinal);
    }

    /// <summary>The first day of the month in which this period's edition becomes due.</summary>
    public DateOnly DueDate(int dueAfterMonths) => Start.AddMonths(dueAfterMonths);

    public int CompareTo(Period other)
    {
        if (Kind == PeriodKind.Current || other.Kind == PeriodKind.Current)
        {
            return (Kind == PeriodKind.Current).CompareTo(other.Kind == PeriodKind.Current);
        }

        var byStart = Start.CompareTo(other.Start);
        return byStart != 0 ? byStart : LengthInMonths.CompareTo(other.LengthInMonths);
    }

    public override string ToString() => Kind switch
    {
        PeriodKind.Year => Year.ToString("D4", CultureInfo.InvariantCulture),
        PeriodKind.Semester => $"{Year:D4}-S{Index}",
        PeriodKind.Quarter => $"{Year:D4}-Q{Index}",
        PeriodKind.Month => $"{Year:D4}-{Index:D2}",
        _ => "current",
    };

    private static bool TryYear(ReadOnlySpan<char> text, out int year) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out year) && year is >= 1900 and <= 2999;
}
