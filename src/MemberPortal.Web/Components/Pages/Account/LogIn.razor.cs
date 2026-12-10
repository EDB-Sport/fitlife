using System.ComponentModel.DataAnnotations;
using MemberPortal.Web.Authentication;
using MemberPortal.Web.Clients.Identity;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Account;

/// <summary>
/// The page <c>/log-ind</c> (#206): gets a token from Identity and signs in with the cookie. It renders statically,
/// because Interactive Server components have no <see cref="HttpContext"/> to set the cookie on.
/// </summary>
/// <param name="identityClient">Identity, through the gateway.</param>
/// <param name="navigation">Redirects to the front page after logging in.</param>
public partial class LogIn(IIdentityClient identityClient, NavigationManager navigation)
{
    [CascadingParameter]
    private HttpContext? HttpContext { get; set; }

    // ?nulstillet=true: /nulstil-adgangskode set a new password and sent the person here (#1098)
    [SupplyParameterFromQuery(Name = "nulstillet")]
    private bool AfterReset { get; set; }

    // Set from the posted form, whose inputs are named after Fields (#892); null on the first GET, and then Fields makes an empty one
    [SupplyParameterFromForm(Name = nameof(Fields))]
    private LogInForm? Form { get; set; }

    private LogInForm Fields => Form ??= new LogInForm();

    private string? ErrorSentence { get; set; }

    // The input renders empty, so the value goes one way only: from the input to the form
    private void SetPassword(string? password)
    {
        Fields.Password = password ?? string.Empty;
    }

    private async Task LogInAsync()
    {
        TokenResponse? token;
        try
        {
            token = await identityClient.LogInAsync(new LogInRequest(Fields.Email, Fields.Password), CancellationToken.None).ConfigureAwait(false);
        }
        catch (IdentityUnavailableException)
        {
            ErrorSentence = AccountTexts.LogInTryAgainLater;
            return;
        }

        if (token is null)
        {
            ErrorSentence = AccountTexts.WrongLogIn;
            return;
        }

        HttpContext context = HttpContext ?? throw new InvalidOperationException("Found no HttpContext. Keep /log-ind statically rendered: an interactive page can't set the cookie.");
        await PortalAuthentication.SignInAsync(context, Fields.Email, token).ConfigureAwait(false);
        navigation.NavigateTo(PortalAuthentication.FrontPagePath);
    }

    /// <summary>The fields of the log-in form.</summary>
    internal sealed class LogInForm
    {
        [Required(ErrorMessage = AccountTexts.EmailRequired)]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = AccountTexts.SecretRequired)]
        public string Password { get; set; } = string.Empty;
    }
}
