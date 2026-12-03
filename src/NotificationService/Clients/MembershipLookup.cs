namespace NotificationService.Clients;

/// <summary>What Membership said about an account: found, not a member, or unavailable.</summary>
/// <param name="Outcome">Which of the three it is.</param>
/// <param name="MemberId">The member id when found, otherwise <see cref="Guid.Empty"/>.</param>
public sealed record MembershipLookup(MembershipLookupOutcome Outcome, Guid MemberId)
{
    /// <summary>Gets the answer for an account that is not a member (Membership answered 404).</summary>
    public static MembershipLookup NotAMember { get; } = new(MembershipLookupOutcome.NotAMember, Guid.Empty);

    /// <summary>Gets the answer when Membership gave none we can use: 5xx after the retries, a time-out, an open circuit, no connection.</summary>
    public static MembershipLookup Unavailable { get; } = new(MembershipLookupOutcome.Unavailable, Guid.Empty);

    /// <summary>The account is a member.</summary>
    /// <param name="memberId">The member id.</param>
    /// <returns>The answer.</returns>
    public static MembershipLookup Found(Guid memberId)
    {
        return new MembershipLookup(MembershipLookupOutcome.Found, memberId);
    }
}
