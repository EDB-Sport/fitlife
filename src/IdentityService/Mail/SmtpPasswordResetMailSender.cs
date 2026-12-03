using System.Globalization;
using IdentityService.Application;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace IdentityService.Mail;

/// <summary>
/// Sends the Nulstillingslink e-mail over SMTP (ADR 012, #1097): to Mailpit in compose, to the Azure Communication Services SMTP
/// relay in production. Reads its settings when it sends, so the service starts without them:
/// <list type="bullet">
/// <item><c>Smtp:Host</c>, <c>Smtp:From</c> and <c>PasswordReset:LinkPage</c> (the portal page that sets a new password) are required.</item>
/// <item><c>Smtp:Port</c> (default 587) and <c>Smtp:Security</c> (<c>None</c>, <c>StartTls</c> or <c>SslOnConnect</c>; default <c>StartTls</c>).</item>
/// <item><c>Smtp:Username</c> and <c>Smtp:Password</c>: it logs in only when a username is set. The password comes from Vault.</item>
/// </list>
/// </summary>
public sealed class SmtpPasswordResetMailSender : IPasswordResetMailSender
{
    private const int DefaultPort = 587;

    private readonly IConfiguration _configuration;

    /// <summary>Creates the sender.</summary>
    /// <param name="configuration">Holds the <c>Smtp:*</c> settings and <c>PasswordReset:LinkPage</c>, read when a mail is sent.</param>
    public SmtpPasswordResetMailSender(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _configuration = configuration;
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">A required setting is missing, or <c>Smtp:Security</c> is not one of its values.</exception>
    public async Task SendAsync(string email, string token, CancellationToken cancellationToken)
    {
        string host = Required("Smtp:Host");
        string from = Required("Smtp:From");
        string linkPage = Required("PasswordReset:LinkPage");
        int port = DefaultPort;
        if (_configuration["Smtp:Port"] is { Length: > 0 } portText)
        {
            port = int.Parse(portText, CultureInfo.InvariantCulture);
        }

        SecureSocketOptions security = Security();

        using var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(from));
        message.To.Add(MailboxAddress.Parse(email));
        message.Subject = "Nulstil din adgangskode";
        message.Body = new TextPart("plain")
        {
            Text = $"""
                Hej

                Du har bedt om at nulstille din adgangskode til FitLife. Åbn linket for at vælge en ny:

                {linkPage}?token={Uri.EscapeDataString(token)}

                Linket virker i 1 time og kan kun bruges én gang. Har du ikke bedt om det, kan du se bort fra denne e-mail.

                Venlig hilsen
                FitLife
                """,
        };

        using var client = new SmtpClient();
        await client.ConnectAsync(host, port, security, cancellationToken).ConfigureAwait(false);
        if (_configuration["Smtp:Username"] is { Length: > 0 } username)
        {
            await client.AuthenticateAsync(username, _configuration["Smtp:Password"] ?? string.Empty, cancellationToken).ConfigureAwait(false);
        }

        await client.SendAsync(message, cancellationToken).ConfigureAwait(false);
        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);
    }

    private string Required(string key)
    {
        if (_configuration[key] is { Length: > 0 } value)
        {
            return value;
        }

        throw new InvalidOperationException($"The setting {key} is missing, so no Nulstillingslink can be mailed.");
    }

    private SecureSocketOptions Security()
    {
        return _configuration["Smtp:Security"] switch
        {
            null or "" or "StartTls" => SecureSocketOptions.StartTls,
            "None" => SecureSocketOptions.None,
            "SslOnConnect" => SecureSocketOptions.SslOnConnect,
            string other => throw new InvalidOperationException($"Smtp:Security is {other}; use None, StartTls or SslOnConnect."),
        };
    }
}
