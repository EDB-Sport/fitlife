namespace MemberPortal.Web.Clients.Membership;

/// <summary>Membership, reached through the gateway.</summary>
public interface IMembershipClient
{
    /// <summary>The account in the token joins with <c>POST api/membership/members</c>.</summary>
    /// <param name="accessToken">
    /// The token to send. <see langword="null"/> sends the cookie's token through the <see cref="BearerTokenHandler"/>;
    /// right after logging in the request has no cookie yet, so the fresh token is passed in.
    /// </param>
    /// <param name="name">The person's name, which staff see on a class session (#1024), or null.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>
    /// <see cref="JoinMembershipAnswer.Joined"/>, <see cref="JoinMembershipAnswer.PaymentMissing"/> when the first fee isn't paid,
    /// or <see cref="JoinMembershipAnswer.AlreadyAMember"/> on a 409.
    /// </returns>
    /// <exception cref="MembershipUnavailableException">Membership answered another error, a body that isn't a member, or nothing.</exception>
    Task<JoinMembershipAnswer> JoinAsync(string? accessToken, string? name, CancellationToken cancellationToken);

    /// <summary>What joining costs today, with the open <c>GET api/membership/members/first-fee</c> (#1294).</summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The first fee and the monthly fee, or <see langword="null"/> when Membership didn't answer them: the page goes on without.</returns>
    Task<FirstFeeResponse?> GetFirstFeeAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult<FirstFeeResponse?>(null);
    }

    /// <summary>The membership of the account in the cookie's token, with <c>GET api/membership/members/me</c>.</summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The membership, or <see langword="null"/> on a 404: the account has not joined.</returns>
    /// <exception cref="MembershipUnavailableException">Membership answered another error, a body that isn't a membership, or nothing.</exception>
    Task<MyMembershipResponse?> GetMyMembershipAsync(CancellationToken cancellationToken);

    /// <summary>The account in the cookie's token pays the missing fee with <c>POST api/membership/members/me/payment</c>, without a body.</summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Ok with the membership after a 200; on a 404 or a 409 a problem with Membership's <c>code</c>, empty when it had none.</returns>
    /// <exception cref="MembershipUnavailableException">Membership answered another error, a body that isn't a membership, or nothing.</exception>
    Task<ClientResult<MyMembershipResponse>> PayAsync(CancellationToken cancellationToken);

    /// <summary>Pauses the membership of the account in the cookie's token with <c>PUT api/membership/members/me/pause</c> (#211).</summary>
    /// <param name="request">The first and the last day of the pause.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Ok with the membership after a 200; on a 400, a 404 or a 409 a problem with Membership's <c>code</c>, empty when it had none.</returns>
    /// <exception cref="MembershipUnavailableException">Membership answered another error, a body that isn't a membership, or nothing.</exception>
    Task<ClientResult<MyMembershipResponse>> PauseAsync(PauseRequest request, CancellationToken cancellationToken);

    /// <summary>Ends the pause with <c>DELETE api/membership/members/me/pause</c> (#211).</summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Ok with the membership after a 200; on a 404 or a 409 a problem with Membership's <c>code</c>, empty when it had none.</returns>
    /// <exception cref="MembershipUnavailableException">Membership answered another error, a body that isn't a membership, or nothing.</exception>
    Task<ClientResult<MyMembershipResponse>> EndPauseAsync(CancellationToken cancellationToken);

    /// <summary>Cancels the membership of the account in the cookie's token with <c>POST api/membership/members/me/cancellation</c>, without a body (#210).</summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Ok with the last training day after a 200; on a 404 or a 409 a problem with Membership's <c>code</c>, empty when it had none.</returns>
    /// <exception cref="MembershipUnavailableException">Membership answered another error, a body without a last training day, or nothing.</exception>
    Task<ClientResult<DateOnly>> CancelAsync(CancellationToken cancellationToken);

    /// <summary>Takes the cancellation back with <c>DELETE api/membership/members/me/cancellation</c>, without a body (#1292).</summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Ok with the membership after a 200; on a 404 or a 409 a problem with Membership's <c>code</c>, empty when it had none.</returns>
    /// <exception cref="MembershipUnavailableException">Membership answered another error, a body that isn't a membership, or nothing.</exception>
    Task<ClientResult<MyMembershipResponse>> WithdrawCancellationAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The member id of an account with <c>GET api/membership/members/by-account/{accountId}</c>, with staff's token from the
    /// cookie (#894): staff choose a member by account, and Notification knows the member id.
    /// </summary>
    /// <param name="accountId">The account.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The member id, or null when the account hasn't joined (404).</returns>
    /// <exception cref="MembershipUnavailableException">Membership answered another error, an answer that can't be read, or nothing.</exception>
    Task<Guid?> GetMemberIdAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>The names of the members, with <c>GET api/membership/members/names</c> (#1024). Træner or Admin only.</summary>
    /// <param name="memberIds">The members. None asks nothing.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The name by member id; a member without a name isn't in it.</returns>
    /// <exception cref="MembershipUnavailableException">Membership answered an error, a body that can't be read, or nothing.</exception>
    Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken);

    /// <summary>
    /// Joins as <see cref="JoinAsync"/> does, and asks the payment mock for its declined example (#901), so the membership
    /// starts in Betaling mangler. Only the local stack forwards the header to the mock.
    /// </summary>
    /// <param name="accessToken">The token to join with; null uses the cookie's.</param>
    /// <param name="name">The person's name, or null.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The answer, as <see cref="JoinAsync"/>.</returns>
    Task<JoinMembershipAnswer> JoinWithDeclinedChargeAsync(string? accessToken, string? name, CancellationToken cancellationToken)
    {
        throw new NotSupportedException("This client joins only with the usual charge.");
    }
}
