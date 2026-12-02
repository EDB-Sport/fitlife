using FitLife.Authentication;
using MemberPortal.Web.Clients.Identity;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>
/// The Træner accounts an Admin can choose to lead a class session (#1143). A component of its own, so only an Admin's page asks
/// Identity, which refuses anyone else. Without Identity the list is empty: scheduling doesn't need an account.
/// </summary>
/// <param name="identityClient">Identity, through the gateway, with the Admin's token.</param>
public partial class TraenerAccountOptions(IIdentityClient identityClient)
{
    private IReadOnlyList<AccountResponse> Accounts { get; set; } = [];

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        try
        {
            IReadOnlyList<AccountResponse> accounts = await identityClient.GetAccountsAsync(CancellationToken.None).ConfigureAwait(false);
            Accounts = [.. accounts.Where(account => account.Roles.Contains(FitLifeRoles.Traener, StringComparer.Ordinal))];
        }
        catch (IdentityUnavailableException)
        {
            Accounts = [];
        }
    }
}
