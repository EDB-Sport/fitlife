using BookingService.Domain;
using FitLife.Messaging;
using FitLife.Messaging.Events;

namespace BookingService.Application;

/// <summary>
/// Medlemskab pauset (#243): frees the member's reservations and waitlist entries on class sessions that start inside the pause
/// period, both days included; a class session's day is the UTC date of its start. Each class session is saved on its own, then
/// what it raised is published: <c>ReservationCancelled</c> (never late) and <c>ReservationMade</c> for a member who got the
/// seat. Idempotent on the member and the period: a redelivery finds nothing left to cancel. A failed save throws, so the
/// message is tried again.
/// </summary>
/// <param name="classSessions">Where class sessions are stored.</param>
/// <param name="events">Publishes what the class session raised, after the save.</param>
/// <param name="clock">Tells the time now.</param>
/// <param name="logger">Logs an event whose member id isn't one of Membership's.</param>
public sealed partial class MembershipPausedSubscriber(
    IClassSessionRepository classSessions, BookingEventPublisher events, TimeProvider clock, ILogger<MembershipPausedSubscriber> logger)
    : IEventSubscriber<MembershipPaused>
{
    /// <inheritdoc />
    public async Task HandleAsync(MembershipPaused integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        if (!Guid.TryParse(integrationEvent.MemberId, out Guid memberId))
        {
            // Booking's reservations hold Membership's member ids, which are Guids: no seat can be this member's
            LogUnknownMemberId(integrationEvent.MemberId);
            return;
        }

        IReadOnlyList<ClassSession> upcoming = await classSessions.GetUpcomingForMemberAsync(memberId, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        foreach (ClassSession classSession in upcoming.Where(classSession => StartsInside(classSession, integrationEvent.From, integrationEvent.To)))
        {
            List<Reservation> reservationsBeforeTheCancel = [.. classSession.Reservations]; // ReservationCancelled needs the seat's id (#242)
            if (classSession.CancelForMembership(memberId, clock) == CancellationResult.Cancelled)
            {
                await classSessions.SaveAsync(classSession, cancellationToken).ConfigureAwait(false);
                await events.PublishReservationsCancelledAsync(classSession, reservationsBeforeTheCancel).ConfigureAwait(false);
                await events.PublishReservationsMadeAsync(classSession).ConfigureAwait(false);
            }
        }
    }

    private static bool StartsInside(ClassSession classSession, DateOnly from, DateOnly to)
    {
        var day = DateOnly.FromDateTime(classSession.StartTime.UtcDateTime);
        return day >= from && day <= to;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "MembershipPaused for member id {MemberId}, which is not a Guid: nothing to free")]
    private partial void LogUnknownMemberId(string memberId);
}
