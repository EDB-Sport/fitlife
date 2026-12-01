using BookingService.Domain;
using FitLife.Messaging;
using FitLife.Messaging.Events;

namespace BookingService.Application;

/// <summary>
/// Betalingsfrist overskredet (#864, #754 option 1): frees the member's reservations and waitlist entries on every class session
/// that hasn't started, never as late cancellations, as <see cref="MembershipPausedSubscriber"/> does for a pause period (#243).
/// Each class session is saved on its own, then what it raised is published: <c>ReservationCancelled</c> (never late) and
/// <c>ReservationMade</c> for a member who got the seat. Idempotent on the member and the day payment went missing: a
/// redelivery finds nothing left to cancel. A failed save throws, so the message is tried again.
/// </summary>
/// <param name="classSessions">Where class sessions are stored.</param>
/// <param name="events">Publishes what the class session raised, after the save.</param>
/// <param name="clock">Tells the time now.</param>
/// <param name="logger">Logs an event whose member id isn't one of Membership's.</param>
public sealed partial class PaymentDeadlinePassedSubscriber(
    IClassSessionRepository classSessions, BookingEventPublisher events, TimeProvider clock, ILogger<PaymentDeadlinePassedSubscriber> logger)
    : IEventSubscriber<PaymentDeadlinePassed>
{
    /// <inheritdoc />
    public async Task HandleAsync(PaymentDeadlinePassed integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        if (!Guid.TryParse(integrationEvent.MemberId, out Guid memberId))
        {
            // Booking's reservations hold Membership's member ids, which are Guids: no seat can be this member's
            LogUnknownMemberId(integrationEvent.MemberId);
            return;
        }

        // Only class sessions that start after now: one that has started keeps its seats
        IReadOnlyList<ClassSession> upcoming = await classSessions.GetUpcomingForMemberAsync(memberId, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        foreach (ClassSession classSession in upcoming)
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "PaymentDeadlinePassed for member id {MemberId}, which is not a Guid: nothing to free")]
    private partial void LogUnknownMemberId(string memberId);
}
