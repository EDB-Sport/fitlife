using BookingService.Domain;

namespace BookingService.Application;

/// <summary>
/// Handles <see cref="JoinWaitlistCommand"/> (#263): asks Membership who the member is, whether the membership is active and when it is paused (#537), then
/// lets <see cref="ClassSession.JoinWaitlist"/> decide, and saves once, only when the member joined (a refused save throws
/// <see cref="ConcurrencyConflictException"/>, #245). The position comes from the order the class session keeps. No waitlist
/// rule lives here.
/// </summary>
public sealed class JoinWaitlistCommandHandler
{
    private readonly IMembershipClient _membership;
    private readonly IClassSessionRepository _classSessions;
    private readonly TimeProvider _clock;

    /// <summary>Creates the handler.</summary>
    /// <param name="membership">Who the member behind an account is.</param>
    /// <param name="classSessions">Where class sessions are stored.</param>
    /// <param name="clock">Tells the time now.</param>
    public JoinWaitlistCommandHandler(IMembershipClient membership, IClassSessionRepository classSessions, TimeProvider clock)
    {
        _membership = membership;
        _classSessions = classSessions;
        _clock = clock;
    }

    /// <summary>Puts the member behind the account at the end of the waitlist.</summary>
    /// <param name="command">The class session, the account and the member's token.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>How far it got, the class session's answer and the position.</returns>
    public async Task<JoinWaitlistResult> Handle(JoinWaitlistCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        MemberLookup member = await _membership.FindMemberAsync(command.AccountId, command.BearerToken, cancellationToken).ConfigureAwait(false);
        if (member.Outcome == MemberLookupOutcome.Unavailable)
        {
            return Stopped(JoinWaitlistOutcome.MembershipUnavailable);
        }

        if (member.Outcome != MemberLookupOutcome.Found || !member.IsActive)
        {
            return Stopped(JoinWaitlistOutcome.MembershipNotActive);
        }

        ClassSession? classSession = await _classSessions.GetByIdAsync(command.ClassSessionId, cancellationToken).ConfigureAwait(false);
        if (classSession is null)
        {
            return Stopped(JoinWaitlistOutcome.ClassSessionNotFound);
        }

        if (member.IsPausedOn(classSession.StartTime))
        {
            // Inside the member's pause period, also before it has started: the same answer as an inactive membership (#537)
            return Stopped(JoinWaitlistOutcome.MembershipNotActive);
        }

        WaitlistResult waitlist = classSession.JoinWaitlist(member.MemberId, _clock);
        if (waitlist != WaitlistResult.Joined)
        {
            return new JoinWaitlistResult(JoinWaitlistOutcome.Answered, waitlist, Position: 0);
        }

        await _classSessions.SaveAsync(classSession, cancellationToken).ConfigureAwait(false);
        int position = classSession.Waitlist.Select(waitlistEntry => waitlistEntry.MemberId).ToList().IndexOf(member.MemberId) + 1;
        return new JoinWaitlistResult(JoinWaitlistOutcome.Answered, waitlist, position);
    }

    private static JoinWaitlistResult Stopped(JoinWaitlistOutcome outcome)
    {
        // Waitlist is not read unless the outcome is Answered; Joined is only the enum's first value
        return new JoinWaitlistResult(outcome, default, Position: 0);
    }
}
