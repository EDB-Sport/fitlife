namespace IdentityService.Application;

/// <summary>Membership's answer to "has the account in this token a membership" (#1101).</summary>
public enum MembershipAnswer
{
    /// <summary>The account has a membership: Membership answered <c>GET members/me</c> with 200.</summary>
    HasMembership,

    /// <summary>The account has no membership: Membership answered 404.</summary>
    NoMembership,

    /// <summary>Membership couldn't be asked or gave another answer.</summary>
    Unavailable,
}
