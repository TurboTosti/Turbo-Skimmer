using TurboSkimmer.Overlay;

namespace TurboSkimmer.Windows.Tests.TestSupport;

/// <summary>
/// A clock that moves only when the test calls <see cref="Advance"/>. A <see cref="Delay"/> ends when the clock
/// reaches its due time. Without a synchronization context, the waiting code continues inline in
/// <see cref="Advance"/>, at its due time, so a test sees each cycle at its own time.
/// </summary>
internal sealed class FakeClock : ILiveClock
{
    private readonly List<Waiter> _waiters = [];

    /// <inheritdoc />
    public TimeSpan Now { get; private set; }

    /// <summary>Each delay that the code asked for, in order.</summary>
    public List<TimeSpan> Delays { get; } = [];

    /// <summary>The delays that did not end yet.</summary>
    public int PendingDelays => _waiters.Count(waiter => !waiter.Done.Task.IsCompleted);

    /// <inheritdoc />
    public Task Delay(TimeSpan delay, CancellationToken cancellationToken)
    {
        Delays.Add(delay);
        var done = new TaskCompletionSource();
        cancellationToken.Register(() => done.TrySetCanceled(cancellationToken));
        _waiters.Add(new Waiter(Now + delay, done));
        return done.Task;
    }

    /// <summary>Moves the clock forward. Each delay that becomes due ends at its due time, the earliest first.</summary>
    /// <remarks>The clock never goes back. A fake that "takes" time calls <see cref="Advance"/> inside a cycle (for
    /// example an OCR call of 550 ms). Then the cycle can end after the due time of the next delay, and that delay
    /// ends at the time the cycle ended.</remarks>
    public void Advance(TimeSpan by)
    {
        TimeSpan end = Now + by;
        while (_waiters.Where(waiter => !waiter.Done.Task.IsCompleted && waiter.Due <= end).OrderBy(waiter => waiter.Due).FirstOrDefault() is { } next)
        {
            Now = next.Due > Now ? next.Due : Now;
            _waiters.Remove(next);
            next.Done.TrySetResult();
        }

        Now = end > Now ? end : Now;
        _waiters.RemoveAll(waiter => waiter.Done.Task.IsCompleted);
    }

    /// <summary>Moves the clock forward by <paramref name="milliseconds"/>.</summary>
    public void AdvanceMs(double milliseconds) => Advance(TimeSpan.FromMilliseconds(milliseconds));

    private sealed record Waiter(TimeSpan Due, TaskCompletionSource Done);
}
