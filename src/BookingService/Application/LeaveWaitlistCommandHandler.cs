using BookingService.Domain;

namespace BookingService.Application;

/// <summary>
/// Handles <see cref="LeaveWaitlistCommand"/> (#264): asks Membership who the member is, then lets
/// <see cref="ClassSession.LeaveWaitlist"/> decide, and saves once, only when the member left (a refused save throws
/// <see cref="ConcurrencyConflictException"/>, #245). Whether the membership is active doesn't matter: a paused member may
/// still leave. No waitlist rule lives here.
/// </summary>
public sealed class LeaveWaitlistCommandHandler
{
    private readonly IMembershipClient _membership;
    private readonly IClassSessionRepository _classSessions;

    /// <summary>Creates the handler.</summary>
    /// <param name="membership">Who the member behind an account is.</param>
    /// <param name="classSessions">Where class sessions are stored.</param>
    public LeaveWaitlistCommandHandler(IMembershipClient membership, IClassSessionRepository classSessions)
    {
        _membership = membership;
        _classSessions = classSessions;
    }

    /// <summary>Removes the waitlist entry of the member behind the account.</summary>
    /// <param name="command">The class session, the account and the member's token.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>How it went.</returns>
    public async Task<LeaveWaitlistOutcome> Handle(LeaveWaitlistCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        MemberLookup member = await _membership.FindMemberAsync(command.AccountId, command.BearerToken, cancellationToken).ConfigureAwait(false);
        if (member.Outcome == MemberLookupOutcome.Unavailable)
        {
            return LeaveWaitlistOutcome.MembershipUnavailable;
        }

        if (member.Outcome != MemberLookupOutcome.Found)
        {
            return LeaveWaitlistOutcome.NoWaitlistEntry;
        }

        ClassSession? classSession = await _classSessions.GetByIdAsync(command.ClassSessionId, cancellationToken).ConfigureAwait(false);
        if (classSession is null)
        {
            return LeaveWaitlistOutcome.ClassSessionNotFound;
        }

        if (classSession.LeaveWaitlist(member.MemberId) == LeaveWaitlistResult.NoWaitlistEntry)
        {
            return LeaveWaitlistOutcome.NoWaitlistEntry;
        }

        // A refused save throws ConcurrencyConflictException: the shared mapping answers 409 ConcurrentChange (#245)
        await _classSessions.SaveAsync(classSession, cancellationToken).ConfigureAwait(false);
        return LeaveWaitlistOutcome.Left;
    }
}
