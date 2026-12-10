using System.ComponentModel.DataAnnotations;
using MemberPortal.Web.Clients.Identity;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Account;

/// <summary>
/// The page <c>/glemt-adgangskode</c> (#1098): a person who forgot their password types the e-mail they log in with, and Identity
/// mails a Nulstillingslink if a Konto has it (#1097). The page says the same either way, so it shows nobody who is a member.
/// Open to everyone, and it renders statically, as Log ind does.
/// </summary>
/// <param name="resetClient">Identity's Glemt adgangskode, through the gateway, without a token.</param>
public partial class ForgotPassword(IPasswordResetClient resetClient)
{
    // Set from the posted form, whose inputs are named after Fields; null on the first GET, and then Fields makes an empty one
    [SupplyParameterFromForm(Name = nameof(Fields))]
    private ForgotPasswordForm? Form { get; set; }

    private ForgotPasswordForm Fields => Form ??= new ForgotPasswordForm();

    private bool Sent { get; set; }

    private bool Failed { get; set; }

    private async Task RequestLinkAsync()
    {
        try
        {
            await resetClient.RequestLinkAsync(new PasswordResetLinkRequest(Fields.Email), CancellationToken.None).ConfigureAwait(false);
            Sent = true;
        }
        catch (IdentityUnavailableException)
        {
            Failed = true;
        }
    }

    /// <summary>The field of the form.</summary>
    internal sealed class ForgotPasswordForm
    {
        [Required(ErrorMessage = AccountTexts.EmailRequired)]
        public string Email { get; set; } = string.Empty;
    }
}
