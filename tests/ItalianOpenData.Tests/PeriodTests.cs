using ItalianOpenData.Model;

namespace ItalianOpenData.Tests;

public class PeriodTests
{
    [Theory]
    [InlineData("2024", PeriodKind.Year)]
    [InlineData("2024-S2", PeriodKind.Semester)]
    [InlineData("2024-Q3", PeriodKind.Quarter)]
    [InlineData("2024-11", PeriodKind.Month)]
    [InlineData("current", PeriodKind.Current)]
    public void Parses_and_formats_round_trip(string text, PeriodKind kind)
    {
        Assert.True(Period.TryParse(text, out var period));
        Assert.Equal(kind, period.Kind);
        Assert.Equal(text, period.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("24")]
    [InlineData("2024-Q5")]
    [InlineData("2024-S3")]
    [InlineData("2024-13")]
    [InlineData("2024/11")]
    [InlineData("Current")]
    public void Rejects_invalid_periods(string text) => Assert.False(Period.TryParse(text, out _));

    [Fact]
    public void Consecutive_periods_differ_by_one_ordinal()
    {
        Period.TryParse("2024-Q4", out var q4);
        Period.TryParse("2025-Q1", out var q1);
        Assert.Equal(1, q1.Ordinal - q4.Ordinal);
        Assert.Equal(q1, q4.AddPeriods(1));
        Assert.Equal("2024-12", new Period(PeriodKind.Month, 2025, 1).AddPeriods(-1).ToString());
    }

    [Theory]
    // Annual financial statement: due 17 months after 1 January of its year (June of the next year).
    [InlineData(PeriodKind.Year, 17, "2026-12-16", "2025")]
    [InlineData(PeriodKind.Year, 17, "2026-05-31", "2024")]
    [InlineData(PeriodKind.Year, 17, "2026-06-01", "2025")]
    // Quarterly payments: due 4 months after the quarter starts.
    [InlineData(PeriodKind.Quarter, 4, "2026-12-16", "2026-Q3")]
    [InlineData(PeriodKind.Quarter, 4, "2026-10-31", "2026-Q2")]
    [InlineData(PeriodKind.Month, 3, "2026-03-01", "2025-12")]
    [InlineData(PeriodKind.Semester, 8, "2026-12-16", "2026-S1")]
    public void Expected_latest_period_respects_the_due_delay(PeriodKind kind, int due, string today, string expected) =>
        Assert.Equal(expected, Period.ExpectedLatest(kind, due, DateOnly.Parse(today)).ToString());

    [Fact]
    public void Current_sorts_after_any_dated_period()
    {
        Period.TryParse("2999", out var far);
        Assert.True(Period.Current.CompareTo(far) > 0);
        Assert.True(far.CompareTo(Period.Current) < 0);
    }

    [Fact]
    public void Due_date_is_months_after_period_start() =>
        Assert.Equal(new DateOnly(2026, 6, 1), new Period(PeriodKind.Year, 2025, 0).DueDate(17));
}
