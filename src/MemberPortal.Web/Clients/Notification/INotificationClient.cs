namespace MemberPortal.Web.Clients.Notification;

/// <summary>Notification, reached through the gateway.</summary>
public interface INotificationClient
{
    /// <summary>A member's delivery log with <c>GET api/notification/notifications?memberId={id}</c>: the notifications the member has got, newest first.</summary>
    /// <param name="memberId">The member whose notifications to read.</param>
    /// <param name="accessToken">
    /// The token to send. <see langword="null"/> sends the cookie's token through the <see cref="BearerTokenHandler"/>;
    /// the status page passes the demo Træner's, because its cookie holds the demo Medlem (#722).
    /// </param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The member's notifications, in Notification's order.</returns>
    /// <exception cref="NotificationUnavailableException">Notification answered an error, a body that isn't a list, or nothing.</exception>
    Task<IReadOnlyList<NotificationResponse>> GetForMemberAsync(string memberId, string? accessToken, CancellationToken cancellationToken);

    /// <summary>
    /// The logged-in member's own notifications with <c>GET api/notification/notifications/mine</c> (#1028): the route has
    /// no member id, so the token's account decides whose list it is, and the cookie's token is sent.
    /// </summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The member's notifications, in Notification's order, newest first.</returns>
    /// <exception cref="NotificationUnavailableException">Notification answered an error, a body that isn't a list, or nothing.</exception>
    Task<IReadOnlyList<NotificationResponse>> GetMineAsync(CancellationToken cancellationToken);
}
