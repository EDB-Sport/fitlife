using System.ComponentModel.DataAnnotations;
using FitLife.Authentication;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Clients.Notification;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>
/// The page <c>/personale/beskeder</c> (#740): staff choose a member by e-mail address (#894) and see the member's
/// Notification delivery log: an Admin all of it, a Træner the Booking notifications (#1278). Identity lists the accounts, Membership maps the chosen account to its member id, and every
/// rule behind the log is Notification's. It renders statically, because the clients send the request's cookie token.
/// </summary>
/// <param name="identityClient">Identity, for the accounts with the role Medlem.</param>
/// <param name="membershipClient">Membership, for the chosen account's member id.</param>
/// <param name="notificationClient">Notification, through the gateway, with the cookie's token.</param>
[Authorize(Policy = FitLifePolicies.TraenerOrAdmin)]
public partial class NotificationLog(IIdentityClient identityClient, IMembershipClient membershipClient, INotificationClient notificationClient)
{
    /// <summary>Shown when there is nothing to list. A Træner gets only the Booking notifications (#1278), so it doesn't say the member got none.</summary>
    public const string NoEntriesSentence = "Der er ingen notifikationer at vise for medlemmet.";

    // Set from the posted form, whose inputs are named after SearchFields (#892); null on a GET, and then SearchFields makes an empty one
    [SupplyParameterFromForm(FormName = "vis-notifikationer", Name = nameof(SearchFields))]
    private SearchForm? SearchFormValues { get; set; }

    private SearchForm SearchFields => SearchFormValues ??= new SearchForm();

    // The accounts with the role Medlem, ordered by e-mail address as Identity orders them
    private IReadOnlyList<AccountResponse> Members { get; set; } = [];

    // Notification's answer, or null before the first lookup and after a failure
    private IReadOnlyList<NotificationResponse>? Entries { get; set; }

    private string? ErrorSentence { get; set; }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        try
        {
            IReadOnlyList<AccountResponse> accounts = await identityClient.GetAccountsAsync(CancellationToken.None).ConfigureAwait(false);
            Members = [.. accounts.Where(account => account.Roles.Contains(FitLifeRoles.Medlem, StringComparer.Ordinal))];
        }
        catch (IdentityUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
        }
    }

    private async Task ShowAsync()
    {
        ErrorSentence = null;
        Entries = null;
        // OnValidSubmit runs only with an account, by the field's [Required]
        if (SearchFields.AccountId is not Guid accountId)
        {
            return;
        }

        try
        {
            Guid? memberId = await membershipClient.GetMemberIdAsync(accountId, CancellationToken.None).ConfigureAwait(false);
            if (memberId is null)
            {
                ErrorSentence = StaffTexts.NotAMember;
                return;
            }

            Entries = await notificationClient.GetForMemberAsync(memberId.Value.ToString(), accessToken: null, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is MembershipUnavailableException or NotificationUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
        }
    }

    /// <summary>The fields of the lookup form: a member's account is needed.</summary>
    internal sealed class SearchForm
    {
        [Required(ErrorMessage = StaffTexts.MemberRequired)]
        public Guid? AccountId { get; set; }
    }
}
