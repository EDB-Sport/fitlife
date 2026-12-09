using FitLife.Authentication;
using MemberPortal.Web.Clients.Notification;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;

namespace MemberPortal.Web.Components.Pages.Notifications;

/// <summary>
/// The page <c>/mine-beskeder</c> (#1028): the logged-in member's own notifications, newest first. The route has no member
/// id, so Notification answers from the token's account alone and a member can't read another member's list. It renders
/// statically, because the <see cref="MemberPortal.Web.Clients.BearerTokenHandler"/> needs the request's <c>HttpContext</c>.
/// </summary>
/// <param name="notificationClient">Notification, through the gateway, with the cookie's token.</param>
[Authorize(Policy = FitLifePolicies.Medlem)]
public partial class MyNotifications(INotificationClient notificationClient)
{
    private IReadOnlyList<NotificationResponse>? Entries { get; set; }

    private string? ErrorSentence { get; set; }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        try
        {
            Entries = await notificationClient.GetMineAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (NotificationUnavailableException)
        {
            ErrorSentence = NotificationTexts.Unavailable;
        }
    }

    // Who sent it, when the member's personlige træner wrote it (#1118); nothing for one about an event
    private static RenderFragment Sender(NotificationResponse entry)
    {
        if (entry.SentBy is null)
        {
            return static _ => { };
        }

        return static builder =>
        {
            builder.OpenElement(0, "span");
            builder.AddAttribute(1, "class", "notification-sender label");
            builder.AddContent(2, NotificationTexts.FromYourTrainer);
            builder.CloseElement();
        };
    }
}
