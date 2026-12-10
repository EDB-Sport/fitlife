using IdentityService.Domain;

namespace IdentityService.Application;

/// <summary>Handles <see cref="GetAccountsQuery"/>: the accounts, ordered by e-mail address.</summary>
public sealed class GetAccountsHandler
{
    private readonly IAccountRepository _repository;

    /// <summary>Creates the handler.</summary>
    /// <param name="repository">Where accounts are stored.</param>
    public GetAccountsHandler(IAccountRepository repository)
    {
        _repository = repository;
    }

    /// <summary>Reads every account, or only the members.</summary>
    /// <param name="query">The query.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The accounts, ordered by e-mail address without regard to letter case.</returns>
    public async Task<IReadOnlyList<Account>> HandleAsync(GetAccountsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        IReadOnlyList<Account> accounts = await _repository.ListAsync(cancellationToken).ConfigureAwait(false);
        return [.. accounts.Where(account => !query.MembersOnly || account.Roles.Contains(Role.Medlem)).OrderBy(account => account.Email, StringComparer.OrdinalIgnoreCase)];
    }
}
