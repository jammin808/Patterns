namespace Patterns.Devices.Tests;

/// <summary>
/// A clock a test moves by hand: time passes only in <see cref="Advance"/>, which fires on the caller's thread each timer whose
/// moment came, in the order of their moments and with the clock standing at each. So "before the time-out nothing, at it the time-out" is an order, never a race with the machine's own clock.
/// </summary>
public sealed class HandClock : TimeProvider
{
    private readonly object _gate = new();
    private readonly List<HandTimer> _timers = new();
    private long _ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp()
    {
        lock (_gate) return _ticks;
    }

    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(GetTimestamp());

    /// <summary>The timers set and not yet fired.</summary>
    public int Waiting
    {
        get { lock (_gate) return _timers.Count(t => t.Due != long.MaxValue); }
    }

    public void Advance(TimeSpan by)
    {
        long until;
        lock (_gate) until = _ticks + by.Ticks;
        while (true)
        {
            HandTimer? next;
            lock (_gate)
            {
                next = _timers.Where(t => t.Due <= until).MinBy(t => t.Due);
                _ticks = Math.Max(_ticks, next?.Due ?? until);
                if (next is null) return;
                next.Due = next.Period > 0 ? next.Due + next.Period : long.MaxValue;
            }
            next.Fire();
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new HandTimer(this, () => callback(state));
        timer.Change(dueTime, period);
        lock (_gate) _timers.Add(timer);
        return timer;
    }

    private sealed class HandTimer(HandClock clock, Action fire) : ITimer
    {
        public long Due { get; set; } = long.MaxValue;

        /// <summary>From one firing to the next; 0 for a timer that fires once.</summary>
        public long Period { get; private set; }

        public void Fire() => fire();

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (clock._gate)
            {
                Due = dueTime == Timeout.InfiniteTimeSpan ? long.MaxValue : clock._ticks + dueTime.Ticks;
                Period = Math.Max(0, period.Ticks);                                                  // an infinite period is negative
            }
            return true;
        }

        public void Dispose()
        {
            lock (clock._gate) clock._timers.Remove(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
