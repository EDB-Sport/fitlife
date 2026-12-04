namespace MemberPortal.Web.Clients.Identity;

/// <summary>
/// The logged-in person's own password, in Identity (#1195). Apart from <see cref="IIdentityClient"/>, because only
/// <c>/skift-adgangskode</c> needs it.
/// </summary>
public interface IAccountPasswordClient
{
    /// <summary>Changes the password with <c>PUT api/identity/accounts/me/password</c>, with the cookie's token.</summary>
    /// <param name="request">The current password and the new one.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Changed (204), the new password breaks the rule (400), or the current one is wrong (409 <c>WrongPassword</c>).</returns>
    /// <exception cref="IdentityUnavailableException">Identity answered another error (such as the gateway's 429), or nothing.</exception>
    Task<ChangePasswordAnswer> ChangeAsync(ChangePasswordRequest request, CancellationToken cancellationToken);
}
