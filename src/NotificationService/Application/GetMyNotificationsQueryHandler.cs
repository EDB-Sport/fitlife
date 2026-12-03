using NotificationService.Clients;
using NotificationService.Models;
using NotificationService.Repositories;

namespace NotificationService.Application;

/// <summary>
/// Answers <see cref="GetMyNotificationsQuery"/> (#1028): asks Membership who the member behind the account is, then reads
/// that member's notifications, newest first. A read: nothing changes and no rule is involved.
/// </summary>
public sealed class GetMyNotificationsQueryHandler
{
    private readonly IMembershipClient _membership;
    private readonly INotificationRepository _notifications;

    /// <summary>Creates the handler.</summary>
    /// <param name="membership">Who the member behind an account is.</param>
    /// <param name="notifications">Where the notifications are stored.</param>
    public GetMyNotificationsQueryHandler(IMembershipClient membership, INotificationRepository notifications)
    {
        _membership = membership;
        _notifications = notifications;
    }

    /// <summary>The member's own notifications.</summary>
    /// <param name="query">The account and the member's token.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>The notifications, newest first; empty for an account that isn't a member.</returns>
    public async Task<MyNotifications> Handle(GetMyNotificationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        MembershipLookup member = await _membership.FindMemberAsync(query.AccountId, query.BearerToken, cancellationToken).ConfigureAwait(false);
        if (member.Outcome == MembershipLookupOutcome.Unavailable)
        {
            return MyNotifications.MembershipUnavailable;
        }

        if (member.Outcome != MembershipLookupOutcome.Found)
        {
            return MyNotifications.None;
        }

        IReadOnlyList<Notification> listed = await _notifications.ListForMemberAsync(member.MemberId.ToString(), cancellationToken).ConfigureAwait(false);
        return new MyNotifications(IsMembershipUnavailable: false, listed);
    }
}
