using System.Collections.Concurrent;

namespace ItalianOpenData.Discovery;

/// <summary>
/// The municipalities of the slow platforms, read while the other steps of an update do the rest: one can take 25 minutes, and on
/// 30 December 2026 an update waited over an hour for ten of them. It asks nothing more of anybody: the limits of each provider are
/// shared with the other steps (<see cref="Web.Providers"/>). What it reads waits here, until the update takes it between two steps.
/// </summary>
public sealed class BackgroundReading
{
    private readonly ConcurrentQueue<MunicipalityDiscovery> _read = new();
    private readonly CancellationTokenSource _cancel = new();
    private readonly Task _work;
    private volatile bool _stop;

    /// <param name="work">Reads: it hands over each municipality, asks before each whether to stop, and may be cancelled.</param>
    public BackgroundReading(Func<Action<MunicipalityDiscovery>, Func<bool>, CancellationToken, Task> work) =>
        _work = Task.Run(() => work(_read.Enqueue, () => _stop, _cancel.Token));

    /// <summary>Nothing more will be read.</summary>
    public bool IsOver => _work.IsCompleted;

    /// <summary>What was read since the last time.</summary>
    public List<MunicipalityDiscovery> Take()
    {
        var taken = new List<MunicipalityDiscovery>();
        while (_read.TryDequeue(out var one))
        {
            taken.Add(one);
        }

        return taken;
    }

    /// <summary>
    /// Ends it: goes on for <paramref name="more"/>, then no other municipality starts, and those at work have
    /// <paramref name="patience"/> to end. After that they are dropped, and are still due. Null, or what went wrong.
    /// </summary>
    public async Task<Exception?> EndAsync(TimeSpan more, TimeSpan patience)
    {
        await Task.WhenAny(_work, Task.Delay(more > TimeSpan.Zero ? more : TimeSpan.Zero));
        _stop = true;
        await Task.WhenAny(_work, Task.Delay(patience));
        await _cancel.CancelAsync();
        try
        {
            await _work;
            return null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            return ex; // what was read before is good
        }
    }
}
