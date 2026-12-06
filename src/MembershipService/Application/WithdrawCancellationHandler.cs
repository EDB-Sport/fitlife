using MembershipService.Domain;

namespace MembershipService.Application;

/// <summary>
/// Takes back the cancellation of the membership of the account in the token (Opsigelse trukket tilbage, #1289). Saves only
/// when the root takes it back, and then saves <c>MembershipCancellationWithdrawn</c> with it, so Booking and Notification
/// learn that the last training day no longer applies.
/// </summary>
/// <param name="members">The members.</param>
/// <param name="memberships">The memberships.</param>
/// <param name="clock">Today's date, in UTC.</param>
public sealed class WithdrawCancellationHandler(
    IMemberRepository members,
    IMembershipRepository memberships,
    TimeProvider clock)
{
    /// <summary>Takes back the cancellation, unless there is none or the last training day has passed.</summary>
    /// <param name="command">The account.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The root's answer, or that the account hasn't joined.</returns>
    public async Task<MembershipCommandResult<WithdrawCancellationResult>> HandleAsync(WithdrawCancellationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        Membership? membership = await MembershipLookup.FindByAccountIdAsync(members, memberships, command.AccountId, cancellationToken).ConfigureAwait(false);
        if (membership is null)
        {
            return MembershipCommandResult.NotAMember<WithdrawCancellationResult>();
        }

        DateOnly? lastTrainingDay = membership.LastTrainingDay;
        WithdrawCancellationResult result = membership.WithdrawCancellation(MembershipLookup.Today(clock));
        if (result == WithdrawCancellationResult.CancellationWithdrawn)
        {
            DateOnly withdrawnLastTrainingDay = lastTrainingDay
                ?? throw new InvalidOperationException("A cancelled membership has a last training day.");

            // The event is saved with the withdrawal, and Jobs/PendingEventsJob publishes it (#1032)
            PendingEvent withdrawn = MembershipEvents.MembershipCancellationWithdrawn(membership.MemberId, withdrawnLastTrainingDay, clock.GetUtcNow());
            await memberships.SaveAsync(membership, [withdrawn], cancellationToken).ConfigureAwait(false);
        }

        return MembershipCommandResult.Answered(membership, result);
    }
}
