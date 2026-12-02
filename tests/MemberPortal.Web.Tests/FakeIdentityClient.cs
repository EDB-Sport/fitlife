using FitLife.Authentication;
using MemberPortal.Web.Clients.Identity;

namespace MemberPortal.Web.Tests;

/// <summary>
/// Identity in front of the portal's pages: answers one token, no token (401), or throws, answers one
/// <see cref="CreateAccountAnswer"/>, lists <see cref="Accounts"/> and gives or takes Træner in it, and remembers the requests.
/// </summary>
internal sealed class FakeIdentityClient : IIdentityClient
{
    private readonly TokenResponse? _token;
    private readonly Exception? _failure;

    public FakeIdentityClient(TokenResponse? token)
    {
        _token = token;
    }

    public FakeIdentityClient(Exception failure)
    {
        _failure = failure;
    }

    public LogInRequest? Request { get; private set; }

    public CreateAccountAnswer CreateAccountAnswer { get; set; } = CreateAccountAnswer.Created;

    public CreateAccountRequest? CreateAccountRequest { get; private set; }

    /// <summary>What <c>GET accounts</c> answers.</summary>
    public List<AccountResponse> Accounts { get; } = [];

    /// <summary>Thrown by the calls of the Admin page instead of an answer.</summary>
    public Exception? AccountsFailure { get; set; }

    /// <summary>What <c>DELETE accounts/{id}/roles/traener</c> answers.</summary>
    public TakeTraenerAnswer TakeTraenerAnswer { get; set; } = TakeTraenerAnswer.Taken;

    public List<Guid> GivenTraener { get; } = [];

    public List<Guid> TakenTraener { get; } = [];

    public Task<IReadOnlyList<AccountResponse>> GetAccountsAsync(CancellationToken cancellationToken)
    {
        if (AccountsFailure is not null)
        {
            return Task.FromException<IReadOnlyList<AccountResponse>>(AccountsFailure);
        }

        return Task.FromResult<IReadOnlyList<AccountResponse>>([.. Accounts]);
    }

    public Task GiveTraenerAsync(Guid accountId, CancellationToken cancellationToken)
    {
        GivenTraener.Add(accountId);
        int index = Accounts.FindIndex(account => account.Id == accountId);
        Accounts[index] = Accounts[index] with { Roles = [.. Accounts[index].Roles, FitLifeRoles.Traener] };
        return Task.CompletedTask;
    }

    public int MedlemRoleCalls { get; private set; }

    public Task<TokenResponse?> GiveMyMedlemRoleAsync(CancellationToken cancellationToken)
    {
        MedlemRoleCalls++;
        return Task.FromResult<TokenResponse?>(null);
    }

    public Task<TakeTraenerAnswer> TakeTraenerAsync(Guid accountId, CancellationToken cancellationToken)
    {
        TakenTraener.Add(accountId);
        if (TakeTraenerAnswer == TakeTraenerAnswer.Taken)
        {
            int index = Accounts.FindIndex(account => account.Id == accountId);
            Accounts[index] = Accounts[index] with { Roles = [.. Accounts[index].Roles.Where(role => !string.Equals(role, FitLifeRoles.Traener, StringComparison.Ordinal))] };
        }

        return Task.FromResult(TakeTraenerAnswer);
    }

    public Task<CreateAccountAnswer> CreateAccountAsync(CreateAccountRequest request, CancellationToken cancellationToken)
    {
        CreateAccountRequest = request;
        return Task.FromResult(CreateAccountAnswer);
    }

    public Task<TokenResponse?> LogInAsync(LogInRequest request, CancellationToken cancellationToken)
    {
        Request = request;
        if (_failure is not null)
        {
            return Task.FromException<TokenResponse?>(_failure);
        }

        return Task.FromResult(_token);
    }
}
