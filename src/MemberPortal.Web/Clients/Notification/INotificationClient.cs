namespace MemberPortal.Web.Clients.Notification;

/// <summary>Notification, reached through the gateway.</summary>
public interface INotificationClient
{
    /// <summary>A member's delivery log with <c>GET api/notification/notifications?memberId={id}</c>: the notifications the member has got, newest first.</summary>
    /// <param name="memberId">The member whose notifications to read.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The member's notifications, in Notification's order.</returns>
    /// <exception cref="NotificationUnavailableException">Notification answered an error, a body that isn't a list, or nothing.</exception>
    Task<IReadOnlyList<NotificationResponse>> GetForMemberAsync(string memberId, CancellationToken cancellationToken);
}
