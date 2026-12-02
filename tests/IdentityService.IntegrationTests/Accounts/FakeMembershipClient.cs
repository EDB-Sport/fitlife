using IdentityService.Application;

namespace IdentityService.IntegrationTests.Accounts;

/// <summary>Membership's answer to "has this account a membership" (#1101), set by the test; it keeps the token it was asked with.</summary>
internal sealed class FakeMembershipClient : IMembershipClient
{
    public MembershipAnswer Answer { get; set; } = MembershipAnswer.HasMembership;

    public string? BearerToken { get; private set; }

    public Task<MembershipAnswer> FindMembershipAsync(string bearerToken, CancellationToken cancellationToken)
    {
        BearerToken = bearerToken;
        return Task.FromResult(Answer);
    }
}
