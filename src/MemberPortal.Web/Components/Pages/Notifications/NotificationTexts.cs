namespace MemberPortal.Web.Components.Pages.Notifications;

/// <summary>
/// The Danish sentences of <c>/mine-beskeder</c> (#1028). The page shows a sentence, never Notification's status code or
/// error text.
/// </summary>
public static class NotificationTexts
{
    /// <summary>The page's heading and its nav link.</summary>
    public const string Heading = "Mine beskeder";

    /// <summary>Shown when the member has got no notifications.</summary>
    public const string NoNotifications = "Du har ikke fået nogen notifikationer endnu.";

    /// <summary>Shown when Notification can't be read.</summary>
    public const string Unavailable = "Vi kan ikke hente dine beskeder lige nu. Prøv igen om lidt.";

    /// <summary>Who sent a Notifikation the member's personlige træner wrote (#1118).</summary>
    public const string FromYourTrainer = "Fra din personlige træner";
}
