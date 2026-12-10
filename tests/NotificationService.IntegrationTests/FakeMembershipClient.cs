using NotificationService.Clients;

namespace NotificationService.IntegrationTests;

/// <summary>
/// Membership in front of the service's endpoints (#1028): an account in <see cref="MemberIds"/> is a member, an account in
/// <see cref="UnavailableFor"/> gets no usable answer, and every other account is not a member.
/// </summary>
internal sealed class FakeMembershipClient : IMembershipClient
{
    /// <summary>Gets the member id of each account that is a member.</summary>
    public Dictionary<Guid, Guid> MemberIds { get; } = [];

    /// <summary>Gets the accounts Membership gives no usable answer for.</summary>
    public HashSet<Guid> UnavailableFor { get; } = [];

    /// <summary>Gets the account id Membership was last asked about.</summary>
    public Guid? AskedAccountId { get; private set; }

    /// <summary>Gets the token Membership last got.</summary>
    public string? AskedBearerToken { get; private set; }

    /// <inheritdoc />
    public Task<MembershipLookup> FindMemberAsync(Guid accountId, string bearerToken, CancellationToken cancellationToken)
    {
        AskedAccountId = accountId;
        AskedBearerToken = bearerToken;
        if (UnavailableFor.Contains(accountId))
        {
            return Task.FromResult(MembershipLookup.Unavailable);
        }

        return Task.FromResult(MemberIds.TryGetValue(accountId, out Guid memberId)
            ? MembershipLookup.Found(memberId)
            : MembershipLookup.NotAMember);
    }
}
