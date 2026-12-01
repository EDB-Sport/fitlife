using FitLife.Authentication;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Clients.Notification;
using MemberPortal.Web.DevTools;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages;

/// <summary>
/// The status page's delivery log (#722): "Opdater" reads what Notification has sent to the logged-in demo Medlem, such
/// as after a Booking flow button (<see cref="BookingFlow"/>). Membership says which member the cookie's account is. The
/// log is staff only (docs/domain/ACCESS.md), so it is read with a token for the demo Træner, which stays on the server
/// and leaves the cookie as it is. It renders statically, as the status page does, and reads only on a press.
/// </summary>
/// <param name="membership">Membership, through the gateway, with the token of the cookie.</param>
/// <param name="identity">Identity, through the gateway.</param>
/// <param name="notification">Notification, through the gateway.</param>
/// <param name="configuration">Holds the demo Træner's password (<see cref="DemoAccount.PasswordKey"/>), set by the compose environment.</param>
public partial class DeliveryLog(
    IMembershipClient membership,
    IIdentityClient identity,
    INotificationClient notification,
    IConfiguration configuration)
{
    /// <summary>The line when Notification has sent the member nothing.</summary>
    public const string NoNotificationsSentence = "Ingen beskeder endnu.";

    /// <summary>The line when the logged-in demo Medlem has not joined in Membership, so there is no member id to read for.</summary>
    public const string NoMembershipSentence = "Demo-medlemmet er ikke meldt ind endnu.";

    [CascadingParameter]
    private HttpContext? HttpContext { get; set; }

    // Notification's answer, or null before a press and when there is none
    private IReadOnlyList<NotificationResponse>? Entries { get; set; }

    private string? Answer { get; set; }

    private string? ErrorSentence { get; set; }

    private async Task ReadAsync()
    {
        Entries = null;
        Answer = null;
        ErrorSentence = null;

        TokenSummary? loggedIn = await TokenSummary.ReadFromCookieAsync(HttpContext).ConfigureAwait(false);
        if (loggedIn is null || !loggedIn.Roles.Contains(FitLifeRoles.Medlem, StringComparer.Ordinal))
        {
            Answer = BookingFlow.LogInAsMedlemFirst;
            return;
        }

        try
        {
            await ReadForTheMemberAsync().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is MembershipUnavailableException or IdentityUnavailableException or NotificationUnavailableException)
        {
            ErrorSentence = ErrorSentences.Generic;
        }
    }

    private async Task ReadForTheMemberAsync()
    {
        if (await membership.GetMyMembershipAsync(CancellationToken.None).ConfigureAwait(false) is not { } member)
        {
            Answer = NoMembershipSentence;
            return;
        }

        DemoAccount traener = DemoAccount.All.Single(account => string.Equals(account.Role, FitLifeRoles.Traener, StringComparison.Ordinal));
        // A missing password is Identity's "no", like a wrong one
        var request = new LogInRequest(traener.Email, configuration[traener.PasswordKey] ?? string.Empty);
        if (await identity.LogInAsync(request, CancellationToken.None).ConfigureAwait(false) is not { } token)
        {
            ErrorSentence = ErrorSentences.Generic;
            return;
        }

        Entries = await notification.GetForMemberAsync(member.MemberId.ToString(), token.AccessToken, CancellationToken.None).ConfigureAwait(false);
        if (Entries.Count == 0)
        {
            Answer = NoNotificationsSentence;
        }
    }
}
