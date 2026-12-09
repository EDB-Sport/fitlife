namespace MemberPortal.Web.Clients.Identity;

/// <summary>
/// Glemt adgangskode in Identity (#1097, #1098), for a person who isn't logged in. Apart from <see cref="IIdentityClient"/>, because
/// only <c>/glemt-adgangskode</c> and <c>/nulstil-adgangskode</c> need it.
/// </summary>
public interface IPasswordResetClient
{
    /// <summary>
    /// Asks for a Nulstillingslink with <c>POST api/identity/password-reset</c>. Identity answers 202 whether or not a Konto has the
    /// address, so the answer says nothing about who is a member.
    /// </summary>
    /// <param name="request">The e-mail address.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>A task that ends when Identity has taken the request.</returns>
    /// <exception cref="IdentityUnavailableException">Identity answered anything but 202 (such as the gateway's 429), or nothing.</exception>
    Task RequestLinkAsync(PasswordResetLinkRequest request, CancellationToken cancellationToken);

    /// <summary>Sets a new password with the link's token, with <c>POST api/identity/password-reset/confirm</c>.</summary>
    /// <param name="request">The token and the new password.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Set (204), or why not (400 with Identity's <c>code</c>).</returns>
    /// <exception cref="IdentityUnavailableException">Identity answered anything else, a 400 without a known code among them, or nothing.</exception>
    Task<ResetPasswordAnswer> ResetAsync(ResetPasswordRequest request, CancellationToken cancellationToken);
}
