namespace IdentityService.Application;

/// <summary>
/// Asks Membership whether the account in the caller's token has a membership, before Identity gives it the role Medlem
/// (#1101, CONTEXT-MAP section 4, Open Host Service over REST). Never throws for a missing membership or an unavailable Membership.
/// </summary>
public interface IMembershipClient
{
    /// <summary>Asks Membership's <c>GET members/me</c>, passing the caller's own token on unchanged.</summary>
    /// <param name="bearerToken">The caller's token, without the <c>Bearer</c> prefix.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Has a membership, has none, or unavailable.</returns>
    Task<MembershipAnswer> FindMembershipAsync(string bearerToken, CancellationToken cancellationToken);
}
