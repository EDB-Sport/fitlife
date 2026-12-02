namespace IdentityService.Application;

/// <summary>What a <see cref="GiveMedlemCommand"/> did (#1101).</summary>
public enum GiveMedlemOutcome
{
    /// <summary>The account has the role Medlem, also when it had it already, and a fresh token says so.</summary>
    Given,

    /// <summary>No account has the token's id.</summary>
    AccountNotFound,

    /// <summary>Membership has no membership for the account, so it gets no role.</summary>
    NoMembership,

    /// <summary>Membership couldn't be asked, so nothing changed.</summary>
    MembershipUnavailable,
}
