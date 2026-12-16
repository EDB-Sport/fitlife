using System.Diagnostics;
using IdentityService.Domain;
using Microsoft.AspNetCore.Identity;

namespace IdentityService.Application;

/// <summary>
/// Handles <see cref="ResetPasswordCommand"/> (#1097): uses the Nulstillingslink with the token's hash, then stores the hash of
/// the new password. The password rule is checked first, so a too-short password leaves the link unused. Logs the account id
/// only, never the token or a password (TEAM003).
/// </summary>
public sealed partial class ResetPasswordHandler
{
    /// <summary>The rule of <c>POST /accounts</c> and <c>PUT /accounts/me/password</c>.</summary>
    public const int MinimumPasswordLength = 8;

    private readonly IAccountRepository _accounts;
    private readonly IPasswordResetLinkRepository _links;
    private readonly IPasswordHasher<Account> _hasher;
    private readonly TimeProvider _time;
    private readonly ILogger<ResetPasswordHandler> _logger;

    /// <summary>Creates the handler.</summary>
    /// <param name="accounts">Where accounts are stored.</param>
    /// <param name="links">Where links are stored.</param>
    /// <param name="hasher">Hashes the new password.</param>
    /// <param name="time">The clock that says whether the link's hour is over.</param>
    /// <param name="logger">Logs each reset and each rejected link, with the account id only.</param>
    public ResetPasswordHandler(
        IAccountRepository accounts,
        IPasswordResetLinkRepository links,
        IPasswordHasher<Account> hasher,
        TimeProvider time,
        ILogger<ResetPasswordHandler> logger)
    {
        _accounts = accounts;
        _links = links;
        _hasher = hasher;
        _time = time;
        _logger = logger;
    }

    /// <summary>Sets the new password, when the link is unused, within its hour, and the password keeps the rule.</summary>
    /// <param name="command">The token and the new password.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>Whether the password was reset, or why not.</returns>
    public async Task<ResetPasswordOutcome> HandleAsync(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.NewPassword is null || command.NewPassword.Length < MinimumPasswordLength)
        {
            return ResetPasswordOutcome.PasswordTooShort;
        }

        if (string.IsNullOrWhiteSpace(command.Token))
        {
            return ResetPasswordOutcome.UnknownLink;
        }

        PasswordResetLink? link = await _links.FindByTokenHashAsync(PasswordResetLink.HashToken(command.Token), cancellationToken).ConfigureAwait(false);
        if (link is null)
        {
            return ResetPasswordOutcome.UnknownLink;
        }

        Account? account = await _accounts.FindByIdAsync(link.AccountId, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return ResetPasswordOutcome.UnknownLink;
        }

        ResetPasswordOutcome outcome = await UseAsync(link, account, cancellationToken).ConfigureAwait(false);
        if (outcome != ResetPasswordOutcome.PasswordReset)
        {
            return outcome;
        }

        account.SetPasswordHash(_hasher.HashPassword(account, command.NewPassword));
        if (!await _accounts.SavePasswordHashAsync(account, cancellationToken).ConfigureAwait(false))
        {
            return ResetPasswordOutcome.UnknownLink;
        }

        LogPasswordReset(account.Id);
        return ResetPasswordOutcome.PasswordReset;
    }

    // Uses the link and stores it used; only one request can store it, so a second one at the same time is LinkAlreadyUsed
    private async Task<ResetPasswordOutcome> UseAsync(PasswordResetLink link, Account account, CancellationToken cancellationToken)
    {
        PasswordResetLinkOutcome used = link.Use(_time.GetUtcNow());
        if (used == PasswordResetLinkOutcome.Used && !await _links.SaveUsedAsync(link, cancellationToken).ConfigureAwait(false))
        {
            used = PasswordResetLinkOutcome.AlreadyUsed;
        }

        if (used != PasswordResetLinkOutcome.Used)
        {
            LogLinkRejected(account.Id, used);
        }

        return used switch
        {
            PasswordResetLinkOutcome.Used => ResetPasswordOutcome.PasswordReset,
            PasswordResetLinkOutcome.AlreadyUsed => ResetPasswordOutcome.LinkAlreadyUsed,
            PasswordResetLinkOutcome.Expired => ResetPasswordOutcome.LinkExpired,
            _ => throw new UnreachableException($"PasswordResetLinkOutcome.{used} has no ResetPasswordOutcome."),
        };
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "PasswordResetRejected: {Outcome} for account {AccountId}")]
    private partial void LogLinkRejected(Guid accountId, PasswordResetLinkOutcome outcome);

    [LoggerMessage(Level = LogLevel.Information, Message = "PasswordReset: account {AccountId}")]
    private partial void LogPasswordReset(Guid accountId);
}
