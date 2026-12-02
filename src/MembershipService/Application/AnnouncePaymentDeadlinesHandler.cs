using FitLife.Messaging.Events;
using MembershipService.Domain;

namespace MembershipService.Application;

/// <summary>
/// Betalingsfrist overskredet (#863, #754 option 1): every membership that has been Betaling mangler for
/// <see cref="Membership.PaymentDeadlineDays"/> days on today's UTC date is saved as announced, then
/// <see cref="PaymentDeadlinePassed"/> is published, once per missing payment. <see cref="Membership.CheckPaymentDeadline"/>
/// decides; the membership itself is kept.
/// </summary>
/// <param name="memberships">The memberships.</param>
/// <param name="clock">Today's date in UTC, and when the deadline was found passed.</param>
/// <param name="events">Publishes the integration event once the membership is stored.</param>
public sealed class AnnouncePaymentDeadlinesHandler(IMembershipRepository memberships, TimeProvider clock, MembershipEventPublisher events)
{
    /// <summary>Announces every passed payment deadline not announced yet.</summary>
    /// <param name="cancellationToken">Stops the run between two members.</param>
    /// <returns>A task.</returns>
    public async Task HandleAsync(CancellationToken cancellationToken)
    {
        DateOnly today = MembershipLookup.Today(clock);
        foreach (Guid memberId in await memberships.ListMemberIdsAsync(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await AnnounceAsync(memberId, today).ConfigureAwait(false);
            }
            catch (ConcurrencyConflictException)
            {
                // The member changed the membership since it was read, perhaps by paying, so nothing is announced (#945): the
                // next run reads it again. The other members are announced now
            }
        }
    }

    // No cancellation token once a member is read: its save and its event belong together, as in the monthly charge (#544)
    private async Task AnnounceAsync(Guid memberId, DateOnly today)
    {
        Membership? membership = await memberships.FindByMemberIdAsync(memberId, CancellationToken.None).ConfigureAwait(false);
        if (membership is null)
        {
            return;
        }

        PaymentDeadlineCheck check = membership.CheckPaymentDeadline(today);
        if (check == PaymentDeadlineCheck.Nothing)
        {
            return;
        }

        // Saved before the publish, so a run that stops here never announces twice
        await memberships.SaveAsync(membership, CancellationToken.None).ConfigureAwait(false);
        if (check == PaymentDeadlineCheck.Passed && membership.PaymentMissingSince is { } since)
        {
            await events.PublishAsync(new PaymentDeadlinePassed(memberId.ToString(), since, clock.GetUtcNow())).ConfigureAwait(false);
        }
    }
}
