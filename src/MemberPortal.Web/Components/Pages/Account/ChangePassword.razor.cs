using System.ComponentModel.DataAnnotations;
using MemberPortal.Web.Clients.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Account;

/// <summary>
/// The page <c>/skift-adgangskode</c> (#1195): a logged-in person, of any role, gives the current password and the new one twice.
/// Identity checks the current one and the rule of the new one; the page checks only that the two new ones are the same. It
/// renders statically, because the <see cref="MemberPortal.Web.Clients.BearerTokenHandler"/> needs the request's
/// <see cref="HttpContext"/>. The cookie stays: the token in it stays valid until it expires (ADR 009).
/// </summary>
/// <param name="passwordClient">Identity's password change, through the gateway, with the cookie's token.</param>
[Authorize]
public partial class ChangePassword(IAccountPasswordClient passwordClient)
{
    // Set from the posted form, whose inputs are named after Fields; null on the first GET, and then Fields makes an empty one
    [SupplyParameterFromForm(Name = nameof(Fields))]
    private ChangePasswordForm? Form { get; set; }

    private ChangePasswordForm Fields => Form ??= new ChangePasswordForm();

    private string? ConfirmationSentence { get; set; }

    private string? ErrorSentence { get; set; }

    // Each input renders empty, so the value goes one way only: from the input to the form
    private void SetCurrentPassword(string? password)
    {
        Fields.CurrentPassword = password ?? string.Empty;
    }

    private void SetNewPassword(string? password)
    {
        Fields.NewPassword = password ?? string.Empty;
    }

    private void SetRepeatPassword(string? password)
    {
        Fields.RepeatPassword = password ?? string.Empty;
    }

    private async Task ChangeAsync()
    {
        ChangePasswordAnswer answer;
        try
        {
            answer = await passwordClient.ChangeAsync(new ChangePasswordRequest(Fields.CurrentPassword, Fields.NewPassword), CancellationToken.None).ConfigureAwait(false);
        }
        catch (IdentityUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        switch (answer)
        {
            case ChangePasswordAnswer.Changed:
                ConfirmationSentence = AccountTexts.SecretChanged;
                break;
            case ChangePasswordAnswer.WrongPassword:
                ErrorSentence = AccountTexts.WrongCurrentSecret;
                break;
            default:
                ErrorSentence = AccountTexts.NewSecretTooShort;
                break;
        }
    }

    /// <summary>The fields of the form. Identity checks the passwords, except that the two new ones are the same.</summary>
    internal sealed class ChangePasswordForm
    {
        [Required(ErrorMessage = AccountTexts.CurrentSecretRequired)]
        public string CurrentPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = AccountTexts.NewSecretRequired)]
        public string NewPassword { get; set; } = string.Empty;

        [Compare(nameof(NewPassword), ErrorMessage = AccountTexts.NewSecretsDiffer)]
        public string RepeatPassword { get; set; } = string.Empty;
    }
}
