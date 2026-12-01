using System.ComponentModel.DataAnnotations;
using FitLife.Authentication;
using MemberPortal.Web.Clients.Notification;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Staff;

/// <summary>
/// The page <c>/personale/beskeder</c> (#740): staff look up a member's Notification delivery log by its member id. Every
/// rule behind the log is Notification's. It renders statically, because the client sends the request's cookie token.
/// </summary>
/// <param name="notificationClient">Notification, through the gateway, with the cookie's token.</param>
[Authorize(Policy = FitLifePolicies.TraenerOrAdmin)]
public partial class NotificationLog(INotificationClient notificationClient)
{
    /// <summary>Shown when the member has got no notifications.</summary>
    public const string NoEntriesSentence = "Medlemmet har ikke fået nogen notifikationer.";

    // Set from the posted form, whose inputs are named after SearchFields (#892); null on a GET, and then SearchFields makes an empty one
    [SupplyParameterFromForm(FormName = "vis-notifikationer", Name = nameof(SearchFields))]
    private SearchForm? SearchFormValues { get; set; }

    private SearchForm SearchFields => SearchFormValues ??= new SearchForm();

    // Notification's answer, or null before the first lookup and after a failure
    private IReadOnlyList<NotificationResponse>? Entries { get; set; }

    private string? ErrorSentence { get; set; }

    private async Task ShowAsync()
    {
        ErrorSentence = null;
        try
        {
            Entries = await notificationClient.GetForMemberAsync(SearchFields.MemberId, accessToken: null, CancellationToken.None).ConfigureAwait(false);
        }
        catch (NotificationUnavailableException)
        {
            Entries = null;
            ErrorSentence = ErrorSentences.Generic;
        }
    }

    /// <summary>The fields of the lookup form: a member id is needed.</summary>
    internal sealed class SearchForm
    {
        [Required(ErrorMessage = "Skriv et medlems-id.")]
        public string MemberId { get; set; } = string.Empty;
    }
}
