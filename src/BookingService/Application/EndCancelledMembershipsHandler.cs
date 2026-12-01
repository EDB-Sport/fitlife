namespace BookingService.Application;

/// <summary>
/// Afsluttet (#913): for each cancelled membership whose last training day has passed, frees the member's reservations and
/// waitlist entries on the class sessions after that day, with <see cref="CancelForMembershipSteps"/>, then forgets it. Those
/// up to and on that day stay. A class session's day is the UTC date of its start. One that fails is kept and tried again on the
/// next run; the steps are idempotent, so a repeat finds nothing left to cancel.
/// </summary>
/// <param name="cancelledMemberships">The cancelled memberships Booking keeps.</param>
/// <param name="classSessions">Where class sessions are stored.</param>
/// <param name="events">Publishes what the class session raised, after the save.</param>
/// <param name="clock">Tells the date today.</param>
public sealed class EndCancelledMembershipsHandler(
    ICancelledMembershipRepository cancelledMemberships, IClassSessionRepository classSessions, BookingEventPublisher events, TimeProvider clock)
{
    private readonly CancelForMembershipSteps _steps = new(classSessions, events, clock);

    /// <summary>Frees the seats of every cancelled membership that has ended.</summary>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <returns>How many memberships ended in this run.</returns>
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        IReadOnlyList<CancelledMembership> ended = await cancelledMemberships.ListEndedAsync(today, cancellationToken).ConfigureAwait(false);
        foreach (CancelledMembership membership in ended)
        {
            await _steps.RunAsync(membership.MemberId, day => day > membership.LastTrainingDay, cancellationToken).ConfigureAwait(false);
            await cancelledMemberships.RemoveAsync(membership.MemberId, cancellationToken).ConfigureAwait(false);
        }

        return ended.Count;
    }
}
