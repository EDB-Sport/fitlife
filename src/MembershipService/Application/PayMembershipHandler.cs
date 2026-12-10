using MembershipService.Domain;

namespace MembershipService.Application;

/// <summary>
/// Charges one missing monthly fee of a membership that owes one (<see cref="Membership.OwesFee"/>) and, when the charge is
/// accepted, registers the payment (UC18): Betaling mangler becomes Aktiv, a cancelled membership owes one fee less (#920).
/// A membership that owes nothing is never charged. One payment at a time (Betaling i gang, #946): the start is saved on the
/// membership before the charge, so a second request for the same fee isn't charged.
/// </summary>
/// <param name="members">The members.</param>
/// <param name="memberships">The memberships.</param>
/// <param name="fee">The monthly fee and the payment provider that charges it.</param>
/// <param name="clock">When a payment starts.</param>
/// <param name="logger">Logs a charge that found nothing left to pay.</param>
public sealed partial class PayMembershipHandler(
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

        // Checked and marked before the charge, so a member who owes nothing is never charged, and a second request that reads
        // the mark isn't either. Saved with the version check (#945): of two requests that read the membership at once, one
        // saves its mark and the other is refused, uncharged, as 409 ConcurrentChange
        switch (membership.StartPayment(clock.GetUtcNow()))
        {
            case PaymentStart.NothingIsOwed:
                return PayMembershipResult.NothingIsOwed;
            case PaymentStart.PaymentInProgress:
                return PayMembershipResult.PaymentInProgress;
            default:
                break;
        }

        await memberships.SaveAsync(membership, cancellationToken).ConfigureAwait(false);

        // Once the charge starts, a cancelled request stops neither it nor the save of its result (#544): the provider's own
        // time-out still applies. A request stopped here leaves the mark until it expires (Membership.PaymentStartedFor)
        cancellationToken.ThrowIfCancellationRequested();
        if (!await fee.ChargeAsync(member.Id, CancellationToken.None).ConfigureAwait(false))
        {
            // The member can try again at once
            await ChargeResultSave.SaveAsync(memberships, member.Id, EndAttempt, []).ConfigureAwait(false);
            return PayMembershipResult.ChargeDeclined;
        }

        // Read again: saving the copy from before the charge would undo what changed meanwhile, such as a cancellation. A save
        // refused because a job saved it meanwhile is made again on a fresh copy (#945)
        PaymentResult paid = PaymentResult.NothingIsOwed;
        membership = await ChargeResultSave.SaveAsync(memberships, member.Id, copy => paid = copy.RegisterPayment(), []).ConfigureAwait(false);
        if (membership is null)
        {
            LogChargedButNothingOwed(logger, member.Id);
            return PayMembershipResult.NotAMember;
        }

        if (paid == PaymentResult.NothingIsOwed)
        {
            // Paid meanwhile, e.g. after this request's mark expired: the provider charged twice, and has no refund (#946)
            LogChargedButNothingOwed(logger, member.Id);
            return PayMembershipResult.NothingIsOwed;
        }

        return PayMembershipResult.Paid;
    }

    private static void EndAttempt(Membership membership)
    {
        membership.EndPaymentAttempt();
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Member {MemberId} was charged, but no fee was owed any more: refund the charge with the payment provider by hand (#946)")]
    private static partial void LogChargedButNothingOwed(ILogger logger, Guid memberId);
}
