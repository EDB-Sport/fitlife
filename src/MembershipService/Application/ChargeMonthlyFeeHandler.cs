using FitLife.Messaging.Events;
using MembershipService.Domain;

namespace MembershipService.Application;

/// <summary>
/// Charges the monthly fee of every membership that is due today (UC18, #753): <see cref="Membership.TryStartMonthlyCharge"/>
/// decides. A charge that doesn't go through is registered on the membership (<see cref="Membership.RegisterDeclinedCharge"/>)
/// and publishes <see cref="PaymentFailed"/>.
/// </summary>
/// <param name="memberships">The memberships.</param>
/// <param name="fee">The monthly fee and the payment provider that charges it.</param>
/// <param name="clock">Today's date in UTC, and when a charge failed.</param>
/// <param name="events">Publishes the integration event once the membership is stored.</param>
public sealed class ChargeMonthlyFeeHandler(
    IMembershipRepository memberships,
    MembershipFee fee,
    TimeProvider clock,
    MembershipEventPublisher events)
{
    /// <summary>Charges what is due today; on any other day than a charge day nothing is read or charged.</summary>
    /// <param name="cancellationToken">Stops the run between two members.</param>
    /// <returns>A task.</returns>
    public async Task HandleAsync(CancellationToken cancellationToken)
    {
        DateOnly today = MembershipLookup.Today(clock);
        if (!Membership.IsChargeDay(today))
        {
            return;
        }

        foreach (Guid memberId in await memberships.ListMemberIdsAsync(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await ChargeAsync(memberId, today).ConfigureAwait(false);
        }
    }

    // No cancellation token: once a member's charge starts, a stopping service stops neither it nor the save of its result,
    // as for a request (#544). The provider's own time-out still applies
    private async Task ChargeAsync(Guid memberId, DateOnly today)
    {
        // Read now, not with the list: the charges before this one take time, and the member may have changed meanwhile
        Membership? membership = await memberships.FindByMemberIdAsync(memberId, CancellationToken.None).ConfigureAwait(false);
        if (membership is null || !membership.TryStartMonthlyCharge(today))
        {
            return;
        }

        // The month is stored before the charge, so a run that stops here never charges it twice
        await memberships.SaveAsync(membership, CancellationToken.None).ConfigureAwait(false);
        if (await fee.ChargeAsync(memberId, CancellationToken.None).ConfigureAwait(false))
        {
            return;
        }

        // Read again: the charge takes up to 10 seconds, and saving the old copy would undo a pause made meanwhile
        membership = await memberships.FindByMemberIdAsync(memberId, CancellationToken.None).ConfigureAwait(false);
        if (membership is null)
        {
            return;
        }

        membership.RegisterDeclinedCharge(today);
        await memberships.SaveAsync(membership, CancellationToken.None).ConfigureAwait(false);
        await events.PublishAsync(new PaymentFailed(memberId.ToString(), clock.GetUtcNow())).ConfigureAwait(false);
    }
}
