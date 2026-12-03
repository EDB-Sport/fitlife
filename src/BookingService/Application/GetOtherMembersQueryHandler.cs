using BookingService.Domain;

namespace BookingService.Application;

/// <summary>
/// Answers <see cref="GetOtherMembersQuery"/> (#1145): asks Membership who the member is, then answers only when that member
/// has a reservation on the class session. A waitlist entry is not enough, and the waitlist is never shown.
/// </summary>
public sealed class GetOtherMembersQueryHandler
{
    private readonly IMembershipClient _membership;
    private readonly IClassSessionRepository _classSessions;

    /// <summary>Creates the handler.</summary>
    /// <param name="membership">Who the member behind an account is.</param>
    /// <param name="classSessions">Where class sessions are stored.</param>
    public GetOtherMembersQueryHandler(IMembershipClient membership, IClassSessionRepository classSessions)
    {
        _membership = membership;
        _classSessions = classSessions;
    }

    /// <summary>The other members with a reservation on the class session.</summary>
    /// <param name="query">The class session, the account and the member's token.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>The members, or why there is no answer.</returns>
    public async Task<GetOtherMembersResult> Handle(GetOtherMembersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        MemberLookup member = await _membership.FindMemberAsync(query.AccountId, query.BearerToken, cancellationToken).ConfigureAwait(false);
        if (member.Outcome == MemberLookupOutcome.Unavailable)
        {
            return GetOtherMembersResult.Without(GetOtherMembersOutcome.MembershipUnavailable);
        }

        if (member.Outcome != MemberLookupOutcome.Found)
        {
            return GetOtherMembersResult.Without(GetOtherMembersOutcome.NoReservation);
        }

        ClassSession? classSession = await _classSessions.GetByIdAsync(query.ClassSessionId, cancellationToken).ConfigureAwait(false);
        if (classSession is null)
        {
            return GetOtherMembersResult.Without(GetOtherMembersOutcome.ClassSessionNotFound);
        }

        IReadOnlyList<Guid> reserved = Participants.Of(classSession).ReservedMemberIds;
        if (!reserved.Contains(member.MemberId))
        {
            return GetOtherMembersResult.Without(GetOtherMembersOutcome.NoReservation);
        }

        return new GetOtherMembersResult(GetOtherMembersOutcome.Found, [.. reserved.Where(memberId => memberId != member.MemberId)]);
    }
}
