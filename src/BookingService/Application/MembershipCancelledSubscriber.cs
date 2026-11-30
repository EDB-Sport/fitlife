using FitLife.Messaging;
using FitLife.Messaging.Events;

namespace BookingService.Application;

/// <summary>Stub (#244).</summary>
/// <param name="classSessions">Where class sessions are stored.</param>
/// <param name="events">Publishes what the class session raised, after the save.</param>
/// <param name="clock">Tells the time now.</param>
/// <param name="logger">Logs an event it can't use.</param>
public sealed class MembershipCancelledSubscriber(
    IClassSessionRepository classSessions, BookingEventPublisher events, TimeProvider clock, ILogger<MembershipCancelledSubscriber> logger)
    : IEventSubscriber<MembershipCancelled>
{
    /// <inheritdoc />
    public Task HandleAsync(MembershipCancelled integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        _ = (classSessions, events, clock, logger);
        return Task.CompletedTask;
    }
}
