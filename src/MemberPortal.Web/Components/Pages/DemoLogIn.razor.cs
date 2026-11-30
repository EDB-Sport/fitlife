using MemberPortal.Web.Authentication;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.DevTools;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages;

/// <summary>
/// The status page's log-in as a demo account (#718): one button per role, which logs in like <c>/log-ind</c>, with the
/// same cookie, and the roles and the account id of the logged-in token. It renders statically, as the status page does,
/// and only there, so only where <c>DevTools:Enabled</c> is on.
/// </summary>
/// <param name="identityClient">Identity, through the gateway.</param>
/// <param name="configuration">Holds the demo accounts' passwords (<see cref="DemoAccount.PasswordKey"/>), set by the compose environment.</param>
/// <param name="navigation">Redirects after logging in, so the next request carries the new cookie.</param>
public partial class DemoLogIn(IIdentityClient identityClient, IConfiguration configuration, NavigationManager navigation)
{
    [CascadingParameter]
    private HttpContext? HttpContext { get; set; }

    private TokenSummary? LoggedIn { get; set; }

    private string? ErrorSentence { get; set; }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        if (HttpContext is null)
        {
            return;
        }

        string? accessToken = await HttpContext.GetTokenAsync(CookieAuthenticationDefaults.AuthenticationScheme, PortalAuthentication.AccessTokenName).ConfigureAwait(false);
        if (accessToken is not null)
        {
            LoggedIn = TokenSummary.Read(accessToken);
        }
    }

    private async Task LogInAsync(DemoAccount account)
    {
        // A missing password is Identity's "no", like a wrong one
        var request = new LogInRequest(account.Email, configuration[account.PasswordKey] ?? string.Empty);
        TokenResponse? token;
        try
        {
            token = await identityClient.LogInAsync(request, CancellationToken.None).ConfigureAwait(false);
        }
        catch (IdentityUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        if (token is null)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        HttpContext context = HttpContext ?? throw new InvalidOperationException("Found no HttpContext. Keep the status page statically rendered: an interactive page can't set the cookie.");
        await PortalAuthentication.SignInAsync(context, account.Email, token).ConfigureAwait(false);
        // A redirect, not this response: the menu and the other pages read the new cookie from the next request on
        navigation.NavigateTo(PortalRoutes.FrontPage);
    }
}
