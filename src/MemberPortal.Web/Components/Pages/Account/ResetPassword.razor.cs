using System.ComponentModel.DataAnnotations;
using MemberPortal.Web.Clients.Identity;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Account;

/// <summary>
/// The page <c>/nulstil-adgangskode?token=...</c> (#1098), which the Nulstillingslink in the e-mail opens (#1097): the person types a
/// new password twice, Identity sets it with the link's token, and the page sends them to Log ind, which confirms it. A link that
/// is expired, used or unknown can't set a password, so the page then shows why and the way to a new link instead of the form.
/// Open to everyone, and it renders statically, as Log ind does.
/// </summary>
/// <param name="resetClient">Identity's Glemt adgangskode, through the gateway, without a token.</param>
/// <param name="navigation">Sends the person to Log ind once the password is set.</param>
public partial class ResetPassword(IPasswordResetClient resetClient, NavigationManager navigation)
{
    [SupplyParameterFromQuery(Name = "token")]
    private string? LinkToken { get; set; }

    // Set from the posted form, whose inputs are named after Fields; null on the first GET, and then Fields makes an empty one
    [SupplyParameterFromForm(Name = nameof(Fields))]
    private ResetPasswordForm? Form { get; set; }

    private ResetPasswordForm Fields => Form ??= new ResetPasswordForm();

    // Why the link can't set a password; the form is gone then
    private string? LinkProblem { get; set; }

    // Why this password wasn't set; the link can still be used, so the form stays
    private string? ErrorSentence { get; set; }

    /// <inheritdoc />
    protected override void OnInitialized()
    {
        if (string.IsNullOrEmpty(Fields.Token))
        {
            Fields.Token = LinkToken ?? string.Empty;
        }

        if (Fields.Token.Length == 0)
        {
            LinkProblem = AccountTexts.ResetLinkUnknown;
        }
    }

    // Each password input renders empty, so the value goes one way only: from the input to the form
    private void SetNewPassword(string? password)
    {
        Fields.NewPassword = password ?? string.Empty;
    }

    private void SetRepeatPassword(string? password)
    {
        Fields.RepeatPassword = password ?? string.Empty;
    }

    private async Task ResetAsync()
    {
        ResetPasswordAnswer answer;
        try
        {
            answer = await resetClient.ResetAsync(new ResetPasswordRequest(Fields.Token, Fields.NewPassword), CancellationToken.None).ConfigureAwait(false);
        }
        catch (IdentityUnavailableException)
        {
            ErrorSentence = AccountTexts.ResetUnavailable;
            return;
        }

        switch (answer)
        {
            case ResetPasswordAnswer.PasswordReset:
                navigation.NavigateTo(PortalRoutes.LogInAfterReset);
                break;
            case ResetPasswordAnswer.PasswordTooShort:
                ErrorSentence = AccountTexts.NewSecretTooShort;
                break;
            case ResetPasswordAnswer.LinkExpired:
                LinkProblem = AccountTexts.ResetLinkExpired;
                break;
            case ResetPasswordAnswer.LinkAlreadyUsed:
                LinkProblem = AccountTexts.ResetLinkUsed;
                break;
            default:
                LinkProblem = AccountTexts.ResetLinkUnknown;
                break;
        }
    }

    /// <summary>The fields of the form. Identity checks the new password, except that the two are the same.</summary>
    internal sealed class ResetPasswordForm
    {
        public string Token { get; set; } = string.Empty;

        [Required(ErrorMessage = AccountTexts.NewSecretRequired)]
        public string NewPassword { get; set; } = string.Empty;

        [Compare(nameof(NewPassword), ErrorMessage = AccountTexts.NewSecretsDiffer)]
        public string RepeatPassword { get; set; } = string.Empty;
    }
}
