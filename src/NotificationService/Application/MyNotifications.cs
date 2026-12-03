using NotificationService.Models;

namespace NotificationService.Application;

/// <summary>
/// The answer to <see cref="GetMyNotificationsQuery"/> (#1028): the member's notifications, newest first, or Membership
/// unavailable.
/// </summary>
/// <param name="IsMembershipUnavailable">Membership gave no usable answer, so Notification can't tell who the member is; the list is empty.</param>
/// <param name="Notifications">The member's notifications, newest first; empty for an account that isn't a member.</param>
public sealed record MyNotifications(bool IsMembershipUnavailable, IReadOnlyList<Notification> Notifications)
{
    /// <summary>Gets the answer for an account that is not a member: no notifications.</summary>
    public static MyNotifications None { get; } = new(IsMembershipUnavailable: false, []);

    /// <summary>Gets the answer when Membership is unavailable.</summary>
    public static MyNotifications MembershipUnavailable { get; } = new(IsMembershipUnavailable: true, []);
}
