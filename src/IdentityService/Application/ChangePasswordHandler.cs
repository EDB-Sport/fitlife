using IdentityService.Domain;
using Microsoft.AspNetCore.Identity;

namespace IdentityService.Application;

/// <summary>
/// Handles <see cref="ChangePasswordCommand"/> (#1195): checks the current password against the stored hash, then stores the
/// hash of the new one. A token issued before the change stays valid until it expires (ADR 009). Logs the account id only, never
/// a password or a hash (TEAM003).
/// </summary>
public sealed partial class ChangePasswordHandler
{
    private readonly IAccountRepository _repository;
    private readonly IPasswordHasher<Account> _hasher;
    private readonly ILogger<ChangePasswordHandler> _logger;

    /// <summary>Creates the handler.</summary>
    /// <param name="repository">Where accounts are stored.</param>
    /// <param name="hasher">Checks the current password and hashes the new one.</param>
    /// <param name="logger">Logs each change and each wrong current password, with the account id only.</param>
    public ChangePasswordHandler(IAccountRepository repository, IPasswordHasher<Account> hasher, ILogger<ChangePasswordHandler> logger)
    {
        _repository = repository;
        _hasher = hasher;
        _logger = logger;
    }

    /// <summary>Changes the account's password, when the current one is right.</summary>
    /// <param name="command">The account, the current password and the new one.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>Whether the password changed, the current one was wrong, or the account is unknown.</returns>
    public async Task<ChangePasswordOutcome> HandleAsync(ChangePasswordCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        Account? account = await _repository.FindByIdAsync(command.AccountId, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return ChangePasswordOutcome.AccountNotFound;
        }

        if (_hasher.VerifyHashedPassword(account, account.PasswordHash, command.CurrentPassword) == PasswordVerificationResult.Failed)
        {
            LogWrongPassword(account.Id);
            return ChangePasswordOutcome.WrongPassword;
        }

        account.SetPasswordHash(_hasher.HashPassword(account, command.NewPassword));
        if (!await _repository.SavePasswordHashAsync(account, cancellationToken).ConfigureAwait(false))
        {
            return ChangePasswordOutcome.AccountNotFound;
        }

        LogPasswordChanged(account.Id);
        return ChangePasswordOutcome.Changed;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "PasswordChangeRejected: WrongPassword for account {AccountId}")]
    private partial void LogWrongPassword(Guid accountId);

    [LoggerMessage(Level = LogLevel.Information, Message = "PasswordChanged: account {AccountId}")]
    private partial void LogPasswordChanged(Guid accountId);
}
