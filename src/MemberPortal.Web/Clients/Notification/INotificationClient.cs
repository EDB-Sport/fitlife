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

    /// <summary>
    /// A personlig træner's own Notifikation (#1118): <c>POST api/notification/notifications/from-trainer</c> with the
    /// cookie's token, to one of the trainer's members, or to all their active members.
    /// </summary>
    /// <param name="memberId">The member, or null for all the trainer's active members.</param>
    /// <param name="text">The trainer's text.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>Ok with how many members got it, or a problem with Notification's <c>code</c>.</returns>
    /// <exception cref="NotificationUnavailableException">Notification can't be reached, or answered something else.</exception>
    Task<ClientResult<int>> SendFromTrainerAsync(Guid? memberId, string text, CancellationToken cancellationToken);
}
