using FitLife.Health;

namespace BookingService.Application;

/// <summary>
/// Afsluttet (#913): for each cancelled membership whose last training day has passed, frees the member's reservations and
/// waitlist entries on the class sessions after that day, with <see cref="CancelForMembershipSteps"/>, then forgets it. Those
/// up to and on that day stay. A class session's day and today are Danish dates (#1296). One that fails is kept and tried again on the
/// next run; the steps are idempotent, so a repeat finds nothing left to cancel.
/// </summary>
/// <param name="cancelledMemberships">The cancelled memberships Booking keeps.</param>
/// <param name="classSessions">Where class sessions are stored.</param>
/// <param name="clock">Tells the date today.</param>
public sealed class EndCancelledMembershipsHandler(
    ICancelledMembershipRepository cancelledMemberships, IClassSessionRepository classSessions, TimeProvider clock)
{
    private readonly CancelForMembershipSteps _steps = new(classSessions, clock);

    /// <summary>Frees the seats of every cancelled membership that has ended.</summary>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <returns>How many memberships ended in this run.</returns>
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        DateOnly today = DanishDate.Today(clock);
        IReadOnlyList<CancelledMembership> ended = await cancelledMemberships.ListEndedAsync(today, cancellationToken).ConfigureAwait(false);
        foreach (CancelledMembership membership in ended)
        {
            await _steps.RunAsync(membership.MemberId, day => day > membership.LastTrainingDay, cancellationToken).ConfigureAwait(false);
            await cancelledMemberships.RemoveAsync(membership.MemberId, cancellationToken).ConfigureAwait(false);
        }

        return ended.Count;
    }
}
