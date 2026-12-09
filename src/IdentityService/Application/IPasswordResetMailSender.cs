namespace IdentityService.Application;

/// <summary>Sends the e-mail with a Nulstillingslink (#1097). Over SMTP in the service (ADR 012), faked in the tests.</summary>
public interface IPasswordResetMailSender
{
    /// <summary>Sends one e-mail with the link that carries the token to the address.</summary>
    /// <param name="email">The e-mail address of the account.</param>
    /// <param name="token">The link's token, URL-safe. The sender puts it in the link to the portal page that sets a new password.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the mail server has taken the mail.</returns>
    Task SendAsync(string email, string token, CancellationToken cancellationToken);
}
