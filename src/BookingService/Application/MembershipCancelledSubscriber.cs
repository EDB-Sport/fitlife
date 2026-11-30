using FitLife.Messaging;
using FitLife.Messaging.Events;

namespace BookingService.Application;

/// <summary>
/// Medlemskab opsagt (#244): frees the member's reservations and waitlist entries on class sessions that start after the last
/// training day; those up to and on that day stay. A class session's day is the UTC date of its start. The steps are
/// <see cref="CancelForMembershipSteps"/>. Idempotent on the member: a redelivery finds nothing left to cancel.
/// </summary>
/// <param name="classSessions">Where class sessions are stored.</param>
/// <param name="events">Publishes what the class session raised, after the save.</param>
/// <param name="clock">Tells the time now.</param>
/// <param name="logger">Logs an event whose member id isn't one of Membership's.</param>
public sealed partial class MembershipCancelledSubscriber(
    IClassSessionRepository classSessions, BookingEventPublisher events, TimeProvider clock, ILogger<MembershipCancelledSubscriber> logger)
    : IEventSubscriber<MembershipCancelled>
{
    private readonly CancelForMembershipSteps _steps = new(classSessions, events, clock);

    /// <inheritdoc />
    public Task HandleAsync(MembershipCancelled integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        if (!Guid.TryParse(integrationEvent.MemberId, out Guid memberId))
        {
            // Booking's reservations hold Membership's member ids, which are Guids: no seat can be this member's
            LogUnknownMemberId(integrationEvent.MemberId);
            return Task.CompletedTask;
        }

        return _steps.RunAsync(memberId, day => day > integrationEvent.LastTrainingDay, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "MembershipCancelled for member id {MemberId}, which is not a Guid: nothing to free")]
    private partial void LogUnknownMemberId(string memberId);
}
