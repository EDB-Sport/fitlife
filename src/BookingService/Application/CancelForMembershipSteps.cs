using BookingService.Domain;
using FitLife.Health;

namespace BookingService.Application;

/// <summary>
/// The steps <see cref="MembershipPausedSubscriber"/> (#243), <see cref="MembershipCancelledSubscriber"/> (#244) and
/// <see cref="PaymentDeadlinePassedSubscriber"/> (#864) share: load
/// the member's upcoming class sessions, call <see cref="ClassSession.CancelForMembership"/> on those the event covers, and save
/// each one on its own before publishing what it raised: <c>ReservationCancelled</c> (never late) and <c>ReservationMade</c> for
/// a member who got the seat. A redelivery finds nothing left to cancel; a failed save throws, so the message is tried again.
/// </summary>
/// <param name="classSessions">Where class sessions are stored.</param>
/// <param name="clock">Tells the time now.</param>
public sealed class CancelForMembershipSteps(IClassSessionRepository classSessions, TimeProvider clock)
{
    /// <summary>Frees the member's reservations and waitlist entries on the upcoming class sessions whose day the event covers.</summary>
    /// <param name="memberId">The member.</param>
    /// <param name="covers">Whether a class session's day, the Danish date of its start (#1296), is one the event frees.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>A task that completes when every class session is saved and its events published.</returns>
    public async Task RunAsync(Guid memberId, Func<DateOnly, bool> covers, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(covers);
        IReadOnlyList<ClassSession> upcoming = await classSessions.GetUpcomingForMemberAsync(memberId, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        foreach (ClassSession classSession in upcoming.Where(classSession => covers(DanishDate.Of(classSession.StartTime))))
        {
            List<Reservation> reservationsBeforeTheCancel = [.. classSession.Reservations]; // ReservationCancelled needs the seat's id (#242)
            if (classSession.CancelForMembership(memberId, clock) == CancellationResult.Cancelled)
            {
                await classSessions.SaveAsync(
                        classSession,
                        [.. BookingEvents.ReservationsCancelled(classSession, reservationsBeforeTheCancel), .. BookingEvents.ReservationsMade(classSession)],
                        cancellationToken)
                    .ConfigureAwait(false);
            }
        }
    }
}
