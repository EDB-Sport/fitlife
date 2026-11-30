namespace MemberPortal.Web.Clients.Identity;

/// <summary>Identity, reached through the gateway.</summary>
public interface IIdentityClient
{
    /// <summary>Creates an account with <c>POST api/identity/accounts</c>.</summary>
    /// <param name="request">The e-mail address and the password.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Whether the account is made, the e-mail address is taken (409), or Identity refuses the e-mail address or the password (400).</returns>
    /// <exception cref="IdentityUnavailableException">Identity answered another error, or nothing.</exception>
    Task<CreateAccountAnswer> CreateAccountAsync(CreateAccountRequest request, CancellationToken cancellationToken);

    /// <summary>Logs in with <c>POST api/identity/tokens</c>.</summary>
    /// <param name="request">The e-mail address and the password.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The token, or <see langword="null"/> when the e-mail address or the password is wrong (401).</returns>
    /// <exception cref="IdentityUnavailableException">Identity answered another error, an answer that can't be read, or nothing.</exception>
    Task<TokenResponse?> LogInAsync(LogInRequest request, CancellationToken cancellationToken);

    /// <summary>Lists every account with <c>GET api/identity/accounts</c>, with the Admin's token from the cookie.</summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The accounts, ordered by e-mail address as Identity orders them.</returns>
    /// <exception cref="IdentityUnavailableException">Identity answered an error, an answer that can't be read, or nothing.</exception>
    Task<IReadOnlyList<AccountResponse>> GetAccountsAsync(CancellationToken cancellationToken)
    {
        throw new NotSupportedException("This client lists no accounts.");
    }

    /// <summary>Gives the account the role Træner with <c>PUT api/identity/accounts/{id}/roles/traener</c>. It applies from the account's next log-in.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>A task that completes when Identity answers 204.</returns>
    /// <exception cref="IdentityUnavailableException">Identity answered an error (404 for an unknown account), or nothing.</exception>
    Task GiveTraenerAsync(Guid accountId, CancellationToken cancellationToken)
    {
        throw new NotSupportedException("This client gives no role.");
    }

    /// <summary>Takes the role Træner from the account with <c>DELETE api/identity/accounts/{id}/roles/traener</c>. It applies from the account's next log-in.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Taken (204), or the account's only role (409).</returns>
    /// <exception cref="IdentityUnavailableException">Identity answered another error, or nothing.</exception>
    Task<TakeTraenerAnswer> TakeTraenerAsync(Guid accountId, CancellationToken cancellationToken)
    {
        throw new NotSupportedException("This client takes no role.");
    }
}
