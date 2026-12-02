using FitLife.Messaging.Events;

namespace FitLife.Messaging.IntegrationTests;

/// <summary>Throws while the outage lasts, counted from its first delivery, then records the event.</summary>
internal sealed class OutageSubscriber(TimeSpan outage) : IEventSubscriber<ReservationMade>
{
    private readonly TaskCompletionSource<ReservationMade> _handled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<DateTimeOffset> _calls = [];

    public Task<ReservationMade> Handled => _handled.Task;

    public IReadOnlyList<DateTimeOffset> Calls
    {
        get
        {
            lock (_calls)
            {
                return [.. _calls];
            }
        }
    }

    public int Failures { get; private set; }

    public Task HandleAsync(ReservationMade integrationEvent, CancellationToken cancellationToken)
    {
        DateTimeOffset now = TimeProvider.System.GetUtcNow();
        lock (_calls)
        {
            _calls.Add(now);
            if (now - _calls[0] < outage)
            {
                Failures++;
                throw new InvalidOperationException("The subscriber fails on purpose.");
            }
        }

        _handled.TrySetResult(integrationEvent);
        return Task.CompletedTask;
    }
}
