namespace NotificationService.Application;

/// <summary>
/// Asks for the notifications of the member behind the token's account (#1028): the route has no member id, so a member
/// can't read another member's notifications.
/// </summary>
/// <param name="AccountId">The account id from the token (<c>sub</c>).</param>
/// <param name="BearerToken">The member's own token, without the <c>Bearer</c> prefix.</param>
public sealed record GetMyNotificationsQuery(Guid AccountId, string BearerToken);
