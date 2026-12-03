namespace FitLife.Messaging.IntegrationTests;

/// <summary>The system clock with every timer 100 times as fast, so the half minute of redelivery waits takes 0.3 s.</summary>
internal sealed class FastTimeProvider : TimeProvider
{
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        return base.CreateTimer(callback, state, Faster(dueTime), Faster(period));
    }

    private static TimeSpan Faster(TimeSpan span)
    {
        if (span == global::System.Threading.Timeout.InfiniteTimeSpan)
        {
            return span;
        }

        return span / 100;
    }
}
