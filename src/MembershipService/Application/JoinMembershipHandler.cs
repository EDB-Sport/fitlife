using FitLife.Messaging.Events;
using MembershipService.Domain;

namespace MembershipService.Application;

/// <summary>
/// Joins an account to FitLife: one member per account, and a membership that becomes active once the first fee is paid.
/// A fee that isn't paid leaves the membership with Betaling mangler and saves <see cref="PaymentFailed"/> with it (#251, #1032).
/// A member whose membership is Afsluttet joins again with a new membership, as the same member (#1041), once it owes no fee
/// (#1309).
/// </summary>
/// <param name="members">The members.</param>
/// <param name="memberships">The memberships.</param>
/// <param name="fee">The monthly fee and the payment provider that charges it.</param>
/// <param name="clock">Today's date, and when a charge failed.</param>
public sealed class JoinMembershipHandler(
    IMemberRepository members,
    IMembershipRepository memberships,
    MembershipFee fee,
    TimeProvider clock)
{
    /// <summary>Joins the account, unless it is already a member whose membership hasn't ended.</summary>
    /// <param name="command">The account that joins.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The new member and membership, or that the account was already a member.</returns>
    public async Task<JoinResult> HandleAsync(JoinMembershipCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        DateTimeOffset now = clock.GetUtcNow();
        DateOnly today = MembershipLookup.Today(clock);
        Member? existing = await members.FindByAccountIdAsync(command.AccountId, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            return await JoinAgainAsync(existing, command.IsStaff, today, cancellationToken).ConfigureAwait(false);
        }

        var member = Member.Join(command.AccountId, command.Name);
        Membership membership;
        if (command.IsStaff)
        {
            membership = Membership.StartForStaff(member.Id, today, now);
        }
        else
        {
            membership = Membership.Start(member.Id, today);
        }

        // The membership first: a lookup goes through the member, so a membership without one is never seen
        await memberships.AddAsync(membership, cancellationToken).ConfigureAwait(false);
        if (!await members.TryAddAsync(member, cancellationToken).ConfigureAwait(false))
        {
            // Another join for the same account got there first
            await memberships.RemoveAsync(membership.Id, cancellationToken).ConfigureAwait(false);
            return JoinResult.AlreadyAMember();
        }

        if (command.IsStaff)
        {
            // Staff pay no membership fee (#1140)
            return JoinResult.Success(member, membership);
        }

        return await ChargeFirstFeeAsync(member, membership, today, cancellationToken).ConfigureAwait(false);
    }

    // The account is a member already. Its membership is Afsluttet: a new one starts, for the same member, so Booking and
    // Notification keep one history (#1041); the newest membership is the current one. Any other status is already a member
    private async Task<JoinResult> JoinAgainAsync(Member member, bool isStaff, DateOnly today, CancellationToken cancellationToken)
    {
        Membership? current = await memberships.FindByMemberIdAsync(member.Id, cancellationToken).ConfigureAwait(false);
        if (isStaff || current is null || !current.HasEndedOn(today))
        {
            return await AlreadyAMemberAsync(current, isStaff, cancellationToken).ConfigureAwait(false);
        }

        if (current.OwesFee)
        {
            // Lucas's decision on #1309 (option 1): the fee is paid on the ended membership first, as the new one would hide it
            return JoinResult.OwesFeeOnEndedMembership();
        }

        var membership = Membership.Start(member.Id, today);
        await memberships.AddAsync(membership, cancellationToken).ConfigureAwait(false);
        try
        {
            // The ended membership is saved at the version it was read at, so of two rejoins that both read it as Afsluttet
            // (a double submit) only one gets past here, as the unique account index guards a first join (review on #1239)
            await memberships.SaveAsync(current, cancellationToken).ConfigureAwait(false);
        }
        catch (ConcurrencyConflictException)
        {
            await memberships.RemoveAsync(membership.Id, CancellationToken.None).ConfigureAwait(false);
            return JoinResult.AlreadyAMember();
        }

        return await ChargeFirstFeeAsync(member, membership, today, cancellationToken).ConfigureAwait(false);
    }

    private async Task<JoinResult> ChargeFirstFeeAsync(Member member, Membership membership, DateOnly today, CancellationToken cancellationToken)
    {
        // Charged once the membership is stored, so a paid fee always has a membership. It is stored with Betaling mangler and
        // made active only after the charge is approved: a join stopped before or during the charge leaves no free access.
        // Once the charge starts, a cancelled request stops neither it nor the save of its result (#544): the provider's own
        // time-out still applies
        cancellationToken.ThrowIfCancellationRequested();
        bool paid = await fee.ChargeFirstFeeAsync(member.Id, today, CancellationToken.None).ConfigureAwait(false);
        if (paid)
        {
            membership.MarkPaid();
            await memberships.SaveAsync(membership, CancellationToken.None).ConfigureAwait(false);
        }
        else
        {
            // The membership is stored with Betaling mangler already (above). PaymentFailed is saved with it for
            // Jobs/PendingEventsJob (#1032), on a fresh copy if the member has saved it during the charge (#945)
            PendingEvent failed = MembershipEvents.PaymentFailed(member.Id, clock.GetUtcNow());
            await ChargeResultSave.SaveAsync(memberships, member.Id, static _ => { }, [failed]).ConfigureAwait(false);
        }

        return JoinResult.Success(member, membership);
    }

    // The account is a member already. One who was given Træner or Admin after joining stops paying (review on #1142):
    // their Standard membership becomes the Personalemedlemskab, also when it owed a fee or had ended
    private async Task<JoinResult> AlreadyAMemberAsync(Membership? membership, bool isStaff, CancellationToken cancellationToken)
    {
        // Also a Personalemedlemskab that ended when the role was taken, and the role was given back (#1162)
        if (isStaff && membership is not null && (membership.Type != MembershipType.Staff || membership.LastTrainingDay is not null))
        {
            membership.BecomeStaff(clock.GetUtcNow());
            await memberships.SaveAsync(membership, cancellationToken).ConfigureAwait(false);
        }

        return JoinResult.AlreadyAMember();
    }
}
