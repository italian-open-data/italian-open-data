using ItalianOpenData.Database;

namespace ItalianOpenData.Tests;

public class RetentionTests
{
    private static readonly DateTimeOffset Now = new(2027, 2, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Keeps_every_version_of_the_last_two_days() =>
        Assert.Empty(Retention.Expired(["data-20270215-1100", "data-20270215-0900", "data-20270214-0100", "data-20270213-1200"], Now));

    [Fact]
    public void Keeps_the_last_version_of_each_day_for_thirty_days() =>
        Assert.Equal(
            ["data-20270210-0100", "data-20270210-0900"],
            Retention.Expired(["data-20270215-1100", "data-20270210-0900", "data-20270210-2300", "data-20270210-0100"], Now));

    [Fact]
    public void Keeps_the_last_version_of_each_month_for_ever() =>
        Assert.Equal(
            ["data-20251230-2300", "data-20270110-2300"],
            Retention.Expired(["data-20251230-2300", "data-20251231-0800", "data-20270110-2300", "data-20270131-2300", "data-20270215-1100"], Now));

    [Fact]
    public void Keeps_the_only_version_however_old() =>
        Assert.Empty(Retention.Expired(["data-20260101-0000"], Now));

    [Fact]
    public void Never_names_a_tag_that_is_not_a_version_of_the_database() =>
        Assert.Empty(Retention.Expired(["v1.0.0", "data-2026", "data-20261399-0000", "data-20260101-0000-old", "xdata-20260101-0000", "", "data-20270215-1100"], Now));
}
