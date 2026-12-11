using MembershipService.Domain;

namespace MembershipService.Application;

/// <summary>
/// Ends the Personalemedlemskab of an account whose token no longer holds Træner or Admin (#1162). Membership learns it from
/// the account's own token, as it learns a staff role (#1140): a role taken by an Admin is in the token from the next log-in,
/// at most an hour later (ADR 009). For the same reason a token written before the Personalemedlemskab started ends nothing
/// (#1335). Saves only when the root ends it, with <c>MembershipCancelled</c>, so Booking frees the seats after the last
/// training day and Notification tells the member (#1032).
/// </summary>
/// <param name="members">The members.</param>
/// <param name="memberships">The memberships.</param>
/// <param name="clock">Today's date, in Denmark.</param>
public sealed class EndStaffMembershipHandler(
    IMemberRepository members,
    IMembershipRepository memberships,
    TimeProvider clock)
{
    /// <summary>Ends the account's Personalemedlemskab, if it has one that hasn't ended.</summary>
    /// <param name="accountId">The account in the token, which holds neither Træner nor Admin.</param>
    /// <param name="tokenIssuedAt">When the token was written (its <c>iat</c>); null when it has none.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the membership is saved, or nothing had to change.</returns>
    public async Task HandleAsync(string accountId, DateTimeOffset? tokenIssuedAt, CancellationToken cancellationToken)
    {
        Membership? membership = await MembershipLookup.FindByAccountIdAsync(members, memberships, accountId, cancellationToken).ConfigureAwait(false);
        if (membership is null || !membership.EndStaffMembership(MembershipLookup.Today(clock), tokenIssuedAt))
        {
            return;
        }

        DateOnly lastTrainingDay = membership.LastTrainingDay
            ?? throw new InvalidOperationException("An ended membership has a last training day.");
        PendingEvent ended = MembershipEvents.MembershipCancelled(membership.MemberId, lastTrainingDay, clock.GetUtcNow());
        await memberships.SaveAsync(membership, [ended], cancellationToken).ConfigureAwait(false);
    }
}
