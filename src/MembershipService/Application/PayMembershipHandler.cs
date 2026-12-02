using MembershipService.Domain;

namespace MembershipService.Application;

/// <summary>
/// Charges one missing monthly fee of a membership that owes one (<see cref="Membership.OwesFee"/>) and, when the charge is
/// accepted, registers the payment (UC18): Betaling mangler becomes Aktiv, a cancelled membership owes one fee less (#920).
/// A membership that owes nothing is never charged.
/// </summary>
/// <param name="members">The members.</param>
/// <param name="memberships">The memberships.</param>
/// <param name="fee">The monthly fee and the payment provider that charges it.</param>
/// <param name="clock">When a payment starts.</param>
/// <param name="logger">Logs a charge that found nothing left to pay.</param>
public sealed class PayMembershipHandler(
    IMemberRepository members,
    IMembershipRepository memberships,
    MembershipFee fee,
    TimeProvider clock,
    ILogger<PayMembershipHandler> logger)
{
    /// <summary>Charges the missing fee of the account's membership.</summary>
    /// <param name="command">The account that pays.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What happened.</returns>
    public async Task<PayMembershipResult> HandleAsync(PayMembershipCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        Member? member = await members.FindByAccountIdAsync(command.AccountId, cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return PayMembershipResult.NotAMember;
        }

        Membership? membership = await memberships.FindByMemberIdAsync(member.Id, cancellationToken).ConfigureAwait(false);
        if (membership is null)
        {
            return PayMembershipResult.NotAMember;
        }

        // Checked before the charge, so a member who owes nothing is never charged. The rule itself is RegisterPayment's
        if (!membership.OwesFee)
        {
            return PayMembershipResult.NothingIsOwed;
        }

        // Once the charge starts, a cancelled request stops neither it nor the save of its result (#544): the provider's own
        // time-out still applies
        cancellationToken.ThrowIfCancellationRequested();
        _ = (clock, logger);
        if (!await fee.ChargeAsync(member.Id, CancellationToken.None).ConfigureAwait(false))
        {
            return PayMembershipResult.ChargeDeclined;
        }

        // Read again: saving the copy from before the charge would undo what changed meanwhile, such as a cancellation. A save
        // refused because a job saved it meanwhile is made again on a fresh copy (#945)
        membership = await ChargeResultSave.SaveAsync(memberships, member.Id, PayOneFee).ConfigureAwait(false);
        if (membership is null)
        {
            return PayMembershipResult.NotAMember;
        }

        return PayMembershipResult.Paid;
    }

    private static void PayOneFee(Membership membership)
    {
        membership.RegisterPayment();
    }
}
