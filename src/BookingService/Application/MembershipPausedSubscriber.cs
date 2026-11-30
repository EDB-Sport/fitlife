using FitLife.Messaging;
using FitLife.Messaging.Events;

namespace BookingService.Application;

/// <summary>Stub (#243).</summary>
/// <param name="classSessions">Where class sessions are stored.</param>
/// <param name="events">Publishes what the class session raised, after the save.</param>
/// <param name="clock">Tells the time now.</param>
/// <param name="logger">Logs an event it can't use.</param>
public sealed partial class MembershipPausedSubscriber(
    IClassSessionRepository classSessions, BookingEventPublisher events, TimeProvider clock, ILogger<MembershipPausedSubscriber> logger)
    : IEventSubscriber<MembershipPaused>
{
    /// <inheritdoc />
    public Task HandleAsync(MembershipPaused integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        _ = (classSessions, events, clock, logger);
        return Task.CompletedTask;
    }
}
