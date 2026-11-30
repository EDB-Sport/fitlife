using FitLife.Authentication;
using MemberPortal.Web.Clients.Identity;
using Microsoft.AspNetCore.Authorization;

namespace MemberPortal.Web.Components.Pages.Admin;

/// <summary>
/// The Admin page <see cref="PortalRoutes.AdminAccounts"/> (#741): every account with its e-mail address and roles, and a
/// form per account that gives or takes the role Træner. It renders statically, because the
/// <see cref="MemberPortal.Web.Clients.BearerTokenHandler"/> needs the request's <see cref="HttpContext"/>. The page logs
/// no e-mail address (TEAM003), and Identity checks the role Admin again on every call (ADR 009).
/// </summary>
/// <param name="identityClient">Identity, through the gateway, with the Admin's token from the cookie.</param>
[Authorize(Policy = FitLifePolicies.Admin)]
public partial class Accounts(IIdentityClient identityClient)
{
    /// <summary>Shown on the page: a role change reaches the account's token only when it logs in again (ADR 009).</summary>
    public const string RoleChangeNote = "En ændret rolle gælder fra kontoens næste log-ind.";

    /// <summary>Shown when Identity lists no account.</summary>
    public const string NoAccountsSentence = "Der er ingen konti.";

    // Ends each confirmation
    private const string AppliesFromNextLogIn = "Det gælder fra kontoens næste log-ind.";

    private const string GiveText = "Giv træner";

    private const string TakeText = "Fjern træner";

    private IReadOnlyList<AccountResponse>? AccountList { get; set; }

    private string? ErrorSentence { get; set; }

    private string? ConfirmationSentence { get; set; }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        await LoadAsync().ConfigureAwait(false);
    }

    private static bool IsTraener(AccountResponse account)
    {
        return account.Roles.Contains(FitLifeRoles.Traener, StringComparer.Ordinal);
    }

    private static string RolesText(AccountResponse account)
    {
        return string.Join(", ", account.Roles);
    }

    private static string ButtonText(AccountResponse account)
    {
        if (IsTraener(account))
        {
            return TakeText;
        }

        return GiveText;
    }

    // One name per account, so the posted form finds its account when the page renders again
    private static string FormName(AccountResponse account)
    {
        return $"traener-{account.Id}";
    }

    private async Task LoadAsync()
    {
        try
        {
            AccountList = await identityClient.GetAccountsAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (IdentityUnavailableException)
        {
            AccountList = null;
            ErrorSentence = ErrorSentences.Generic;
        }
    }

    // "Giv træner" or "Fjern træner": the sentence, then the list as Identity has it now
    private async Task ChangeTraenerAsync(AccountResponse account)
    {
        try
        {
            if (IsTraener(account))
            {
                TakeTraenerAnswer answer = await identityClient.TakeTraenerAsync(account.Id, CancellationToken.None).ConfigureAwait(false);
                if (answer == TakeTraenerAnswer.OnlyRole)
                {
                    ErrorSentence = ErrorSentences.TraenerIsTheOnlyRole;
                    return;
                }

                ConfirmationSentence = $"{account.Email} er ikke længere træner. {AppliesFromNextLogIn}";
            }
            else
            {
                await identityClient.GiveTraenerAsync(account.Id, CancellationToken.None).ConfigureAwait(false);
                ConfirmationSentence = $"{account.Email} er nu træner. {AppliesFromNextLogIn}";
            }
        }
        catch (IdentityUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        await LoadAsync().ConfigureAwait(false);
    }
}
