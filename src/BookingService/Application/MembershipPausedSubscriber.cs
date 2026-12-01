using FitLife.Messaging;
using FitLife.Messaging.Events;

namespace BookingService.Application;

/// <summary>
/// Medlemskab pauset (#243): frees the member's reservations and waitlist entries on class sessions that start inside the pause
/// period, both days included; a class session's day is the UTC date of its start. The steps are <see cref="CancelForMembershipSteps"/>.
/// Idempotent on the member and the period.
/// </summary>
/// <param name="classSessions">Where class sessions are stored.</param>
/// <param name="events">Publishes what the class session raised, after the save.</param>
/// <param name="clock">Tells the time now.</param>
/// <param name="logger">Logs an event whose member id isn't one of Membership's.</param>
public sealed partial class MembershipPausedSubscriber(
    IClassSessionRepository classSessions, BookingEventPublisher events, TimeProvider clock, ILogger<MembershipPausedSubscriber> logger)
    : IEventSubscriber<MembershipPaused>
{
    private readonly CancelForMembershipSteps _steps = new(classSessions, events, clock);

    /// <inheritdoc />
    public Task HandleAsync(MembershipPaused integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        if (!Guid.TryParse(integrationEvent.MemberId, out Guid memberId))
        {
            // Booking's reservations hold Membership's member ids, which are Guids: no seat can be this member's
            LogUnknownMemberId(integrationEvent.MemberId);
            return Task.CompletedTask;
        }

        return _steps.RunAsync(memberId, day => day >= integrationEvent.From && day <= integrationEvent.To, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "MembershipPaused for member id {MemberId}, which is not a Guid: nothing to free")]
    private partial void LogUnknownMemberId(string memberId);
}
