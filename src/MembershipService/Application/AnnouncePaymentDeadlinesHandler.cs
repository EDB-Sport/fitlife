using FitLife.Messaging.Events;
using MembershipService.Domain;

namespace MembershipService.Application;

/// <summary>
/// Betalingsfrist overskredet (#863, #754 option 1): every membership that has been Betaling mangler for
/// <see cref="Membership.PaymentDeadlineDays"/> days on today's UTC date is saved as announced, with
/// <see cref="PaymentDeadlinePassed"/> in the same save (#1032), once per missing payment. <see cref="Membership.CheckPaymentDeadline"/>
/// decides; the membership itself is kept.
/// </summary>
/// <param name="memberships">The memberships.</param>
/// <param name="clock">Today's date in UTC, and when the deadline was found passed.</param>
public sealed class AnnouncePaymentDeadlinesHandler(IMembershipRepository memberships, TimeProvider clock)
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

        // The event is saved with the announcement, so it is published once RabbitMQ takes it, and never twice (#1032)
        List<PendingEvent> pendingEvents = [];
        if (check == PaymentDeadlineCheck.Passed && membership.PaymentMissingSince is { } since)
        {
            pendingEvents.Add(MembershipEvents.Pending(new PaymentDeadlinePassed(memberId.ToString(), since, clock.GetUtcNow())));
        }

        await memberships.SaveAsync(membership, pendingEvents, CancellationToken.None).ConfigureAwait(false);
    }
}
