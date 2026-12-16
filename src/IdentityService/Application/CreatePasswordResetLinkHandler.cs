using System.Buffers.Text;
using System.Security.Cryptography;
using IdentityService.Domain;

namespace IdentityService.Application;

/// <summary>
/// Handles <see cref="CreatePasswordResetLinkCommand"/> (#1097): when an account has the e-mail address, stores a new
/// <see cref="PasswordResetLink"/> and mails its link. The caller learns nothing either way, so nobody can find out who is a
/// member: an address without an account and a failed mail look the same as a sent one. Logs the account id only, never the
/// token or the address.
/// </summary>
public sealed partial class CreatePasswordResetLinkHandler
{
    private const int TokenBytes = 32;

    private readonly IAccountRepository _accounts;
    private readonly IPasswordResetLinkRepository _links;
    private readonly IPasswordResetMailSender _mail;
    private readonly TimeProvider _time;
    private readonly ILogger<CreatePasswordResetLinkHandler> _logger;

    /// <summary>Creates the handler.</summary>
    /// <param name="accounts">Where accounts are stored.</param>
    /// <param name="links">Where links are stored.</param>
    /// <param name="mail">Sends the link.</param>
    /// <param name="time">The clock the link's hour starts from.</param>
    /// <param name="logger">Logs each sent link and each failed mail, with the account id only.</param>
    public CreatePasswordResetLinkHandler(
        IAccountRepository accounts,
        IPasswordResetLinkRepository links,
        IPasswordResetMailSender mail,
        TimeProvider time,
        ILogger<CreatePasswordResetLinkHandler> logger)
    {
        _accounts = accounts;
        _links = links;
        _mail = mail;
        _time = time;
        _logger = logger;
    }

    /// <summary>Mails a new link when an account has the address; otherwise does nothing.</summary>
    /// <param name="command">The e-mail address.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>A task that completes when the link is stored and the mail is sent or has failed.</returns>
    public async Task HandleAsync(CreatePasswordResetLinkCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        Account? account = await _accounts.FindByEmailAsync(command.Email, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return;
        }

        string token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        await _links.AddAsync(PasswordResetLink.Create(account.Id, token, _time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        try
        {
            await _mail.SendAsync(account.Email, token, cancellationToken).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // #1097: any failure of the mail server: the answer must stay the same, so it is logged, not thrown
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogMailFailed(exception, account.Id);
            return;
        }

        LogLinkSent(account.Id);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "PasswordResetLinkSent: account {AccountId}")]
    private partial void LogLinkSent(Guid accountId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PasswordResetMailFailed: account {AccountId}")]
    private partial void LogMailFailed(Exception exception, Guid accountId);
}
