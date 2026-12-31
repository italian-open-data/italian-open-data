using ItalianOpenData.Discovery;
using ItalianOpenData.Web;

namespace ItalianOpenData.Tests;

public class BackgroundReadingTests
{
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(30);

    private static MunicipalityDiscovery Read(string istat) => new() { IstatCode = istat, Name = istat, Platform = "halley" };

    [Fact]
    public async Task What_was_read_is_taken_once_while_the_rest_goes_on()
    {
        var (first, second) = (new TaskCompletionSource(), new TaskCompletionSource());
        var reading = new BackgroundReading<MunicipalityDiscovery>(async (read, _, _) =>
        {
            read(Read("071020"));
            first.SetResult();
            await second.Task;
            read(Read("071021"));
        });
        await first.Task;
        Assert.Equal(["071020"], reading.Take().Select(m => m.IstatCode));
        Assert.Empty(reading.Take());
        Assert.False(reading.IsOver);

        second.SetResult();
        Assert.Null(await reading.EndAsync(Long, Long)); // it ends by itself: nobody waits for the time
        Assert.True(reading.IsOver);
        Assert.Equal(["071021"], reading.Take().Select(m => m.IstatCode));
    }

    [Fact]
    public async Task At_the_end_nothing_new_starts_and_those_at_work_may_end()
    {
        var reading = new BackgroundReading<MunicipalityDiscovery>(async (read, stop, cancel) =>
        {
            while (!stop())
            {
                await Task.Delay(5, cancel);
            }

            await Task.Delay(50, cancel); // the one at work
            read(Read("071020"));
        });
        Assert.Null(await reading.EndAsync(TimeSpan.Zero, Long));
        Assert.Single(reading.Take());
    }

    [Fact]
    public async Task One_that_takes_too_long_is_dropped()
    {
        var reading = new BackgroundReading<MunicipalityDiscovery>(async (read, _, cancel) =>
        {
            read(Read("071020"));
            await Task.Delay(Timeout.Infinite, cancel);
            read(Read("071021"));
        });
        Assert.Null(await reading.EndAsync(TimeSpan.Zero, TimeSpan.Zero));
        Assert.True(reading.IsOver);
        Assert.True(reading.Take().Count <= 1);
    }

    [Fact]
    public async Task A_failure_is_told_and_keeps_what_was_read()
    {
        var reading = new BackgroundReading<MunicipalityDiscovery>((read, _, _) =>
        {
            read(Read("071020"));
            throw new InvalidDataException("broken");
        });
        Assert.Equal("broken", (await reading.EndAsync(Long, Long))?.Message);
        Assert.Single(reading.Take());
    }
}
