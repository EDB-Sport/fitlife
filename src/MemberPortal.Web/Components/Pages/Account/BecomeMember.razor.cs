using System.ComponentModel.DataAnnotations;
using FitLife.Authentication;
using MemberPortal.Web.Authentication;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace MemberPortal.Web.Components.Pages.Account;

/// <summary>
/// The page <c>/bliv-medlem</c> (#209): a person becomes a member with one form. Behind it are the two steps of the
/// context map: an account in Identity, then joining in Membership with the token. A logged-in person only joins.
/// It renders statically, because Interactive Server components have no <see cref="HttpContext"/> to set the cookie on.
/// </summary>
/// <param name="identityClient">Identity, through the gateway.</param>
/// <param name="membershipClient">Membership, through the gateway.</param>
/// <param name="navigation">Redirects to the member's dashboard after joining.</param>
/// <param name="configuration">Holds <c>DevTools:Enabled</c>, which offers the declined first fee (#901).</param>
public partial class BecomeMember(IIdentityClient identityClient, IMembershipClient membershipClient, NavigationManager navigation, IConfiguration configuration)
{
    [CascadingParameter]
    private HttpContext? HttpContext { get; set; }

    [CascadingParameter]
    private Task<AuthenticationState>? AuthenticationState { get; set; }

    // Set from the posted form, whose inputs are named after Fields (#892); null on the first GET, and then Fields makes an empty one
    [SupplyParameterFromForm(Name = nameof(Fields))]
    private BecomeMemberForm? Form { get; set; }

    private BecomeMemberForm Fields => Form ??= new BecomeMemberForm();

    // Only the local stack, where the payment mock can decline, offers the declined first fee (#901)
    private bool DevToolsEnabled => configuration.GetValue<bool>("DevTools:Enabled");

    // Logged in with the cookie, or just now in this request
    private bool IsLoggedIn { get; set; }

    // Logged in with a cookie whose token has no Medlem, as a staff account (#1101): after joining, Identity gives the role
    private bool NeedsMedlemRole { get; set; }

    // The e-mail address of the cookie, kept when the cookie is signed again with the fresh token
    private string? LoggedInEmail { get; set; }

    private string? ErrorSentence { get; set; }

    private bool ShowLogInLink { get; set; }

    // Joined, but the first fee isn't paid: the page says so instead of the form (#546)
    private bool PaymentIsMissing { get; set; }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        if (AuthenticationState is not null)
        {
            AuthenticationState state = await AuthenticationState.ConfigureAwait(false);
            IsLoggedIn = state.User.Identity?.IsAuthenticated == true;
            NeedsMedlemRole = IsLoggedIn && !state.User.IsInRole(FitLifeRoles.Medlem);
            LoggedInEmail = state.User.Identity?.Name;
        }
    }

    // The input renders empty, so the value goes one way only: from the input to the form
    private void SetPassword(string? password)
    {
        Fields.Password = password ?? string.Empty;
    }

    private async Task BecomeMemberAsync()
    {
        string? accessToken = null;
        if (!IsLoggedIn)
        {
            TokenResponse? token = await CreateAccountAndLogInAsync(Fields.Password).ConfigureAwait(false);
            if (token is null)
            {
                return;
            }

            accessToken = token.AccessToken;
        }

        bool joined = await JoinAsync(accessToken).ConfigureAwait(false);
        if (NeedsMedlemRole && (joined || PaymentIsMissing))
        {
            // Also with the first fee missing: the account has a membership, and Booking checks that it is active
            joined = await GiveMedlemRoleAsync().ConfigureAwait(false) && joined;
        }

        if (joined)
        {
            // The dashboard, not the front page: in compose the status page owns the front page, so the new membership
            // only showed after another click (#1100)
            navigation.NavigateTo(PortalRoutes.Dashboard);
        }
    }

    // The account and the log-in. Null, with the sentence set, when either failed
    private async Task<TokenResponse?> CreateAccountAndLogInAsync(string password)
    {
        TokenResponse? token;
        try
        {
            CreateAccountAnswer answer = await identityClient.CreateAccountAsync(new CreateAccountRequest(Fields.Email, password), CancellationToken.None).ConfigureAwait(false);
            switch (answer)
            {
                case CreateAccountAnswer.EmailAlreadyTaken:
                    ErrorSentence = ErrorSentences.EmailAlreadyTaken;
                    ShowLogInLink = true;
                    return null;
                case CreateAccountAnswer.Rejected:
                    ErrorSentence = ErrorSentences.InvalidNewAccount;
                    return null;
                default:
                    break;
            }

            token = await identityClient.LogInAsync(new LogInRequest(Fields.Email, password), CancellationToken.None).ConfigureAwait(false);
        }
        catch (IdentityUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
            return null;
        }

        if (token is null)
        {
            ErrorSentence = ErrorSentences.Generic;
            return null;
        }

        HttpContext context = HttpContext ?? throw new InvalidOperationException("Found no HttpContext. Keep /bliv-medlem statically rendered: an interactive page can't set the cookie.");
        await PortalAuthentication.SignInAsync(context, Fields.Email, token).ConfigureAwait(false);
        IsLoggedIn = true;
        return token;
    }

    // Joins with the fresh token, or with the cookie's when accessToken is null. False, with the sentence set, when it failed
    // or the first fee isn't paid
    private async Task<bool> JoinAsync(string? accessToken)
    {
        JoinMembershipAnswer answer;
        try
        {
            if (DevToolsEnabled && Fields.DeclineFirstPayment)
            {
                answer = await membershipClient.JoinWithDeclinedChargeAsync(accessToken, CancellationToken.None).ConfigureAwait(false);
            }
            else
            {
                answer = await membershipClient.JoinAsync(accessToken, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (MembershipUnavailableException)
        {
            if (accessToken is null)
            {
                ErrorSentence = ErrorSentences.Generic;
            }
            else
            {
                ErrorSentence = ErrorSentences.AccountMadeButNotJoined;
            }

            return false;
        }

        if (answer == JoinMembershipAnswer.AlreadyAMember)
        {
            return AlreadyAMember();
        }

        if (answer == JoinMembershipAnswer.PaymentMissing)
        {
            PaymentIsMissing = true;
            return false;
        }

        return true;
    }

    // Membership's 409: a staff account that joined before, but didn't get the role then, gets it now by pressing again (#1101)
    private bool AlreadyAMember()
    {
        if (NeedsMedlemRole)
        {
            return true;
        }

        ErrorSentence = ErrorSentences.AlreadyAMember;
        return false;
    }

    // Identity gives the account the role Medlem and a fresh token, and the cookie is signed again with it, so the role
    // applies on the next page (#1101). False, with the sentence set, when Identity couldn't
    private async Task<bool> GiveMedlemRoleAsync()
    {
        TokenResponse? token;
        try
        {
            token = await identityClient.GiveMyMedlemRoleAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (IdentityUnavailableException)
        {
            token = null;
        }

        if (token is null)
        {
            PaymentIsMissing = false;
            ErrorSentence = ErrorSentences.MedlemRoleNotGiven;
            return false;
        }

        HttpContext context = HttpContext ?? throw new InvalidOperationException("Found no HttpContext. Keep /bliv-medlem statically rendered: an interactive page can't set the cookie.");
        await PortalAuthentication.SignInAsync(context, LoggedInEmail ?? string.Empty, token).ConfigureAwait(false);
        return true;
    }

    /// <summary>The fields of the form. A logged-in person fills in only the name.</summary>
    internal sealed class BecomeMemberForm
    {
        // No contract takes the name yet (identityservice.json, membershipservice.json), so it isn't sent
        [Required(ErrorMessage = AccountTexts.NameRequired)]
        public string Name { get; set; } = string.Empty;

        // Identity checks the e-mail address and the password (#234), not the portal
        public string Email { get; set; } = string.Empty;

        public string Password { get; set; } = string.Empty;

        // The local stack's choice (#901): the payment mock declines the first fee
        public bool DeclineFirstPayment { get; set; }
    }
}
