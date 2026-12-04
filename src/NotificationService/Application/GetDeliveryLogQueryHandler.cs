using NotificationService.Models;
using NotificationService.Repositories;

namespace NotificationService.Application;

/// <summary>
/// Answers <see cref="GetDeliveryLogQuery"/>: the member's notifications, newest first. An Admin reads all of them, a
/// Træner only those from Booking (#1278, data minimisation). A read: nothing changes.
/// </summary>
public sealed class GetDeliveryLogQueryHandler
{
    private readonly INotificationRepository _notifications;

    /// <summary>Creates the handler.</summary>
    /// <param name="notifications">Where the notifications are stored.</param>
    public GetDeliveryLogQueryHandler(INotificationRepository notifications)
    {
        _notifications = notifications;
    }

    /// <summary>The member's notifications that the reader may see.</summary>
    /// <param name="query">The member and the reader's role.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The notifications, newest first; empty when there are none to see.</returns>
    public async Task<IReadOnlyList<Notification>> Handle(GetDeliveryLogQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        IReadOnlyList<Notification> listed = await _notifications.ListForMemberAsync(query.MemberId, cancellationToken).ConfigureAwait(false);
        if (query.ReaderIsAdmin)
        {
            return listed;
        }

        return [.. listed.Where(notification => notification.IsFromBooking())];
    }
}
