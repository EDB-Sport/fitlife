using FitLife.Messaging;
using FitLife.Messaging.Events;
using NotificationService.Models;
using NotificationService.Repositories;

namespace NotificationService.Subscribers;

/// <summary>
/// Tells a member that the Betalingsfrist overskredet: the fee is still missing and Booking has freed their upcoming seats
/// (CONTEXT-MAP section 5, #1022). The PoC only logs the notification; real SMS, e-mail or push sit behind an ACL later.
/// </summary>
/// <param name="notifications">The notifications sent so far.</param>
/// <param name="time">The clock the notification's time comes from.</param>
/// <param name="logger">The logger the notification is written to.</param>
public sealed class PaymentDeadlinePassedSubscriber(INotificationRepository notifications, TimeProvider time, ILogger<PaymentDeadlinePassedSubscriber> logger)
    : IEventSubscriber<PaymentDeadlinePassed>
{
    /// <inheritdoc />
    public Task HandleAsync(PaymentDeadlinePassed integrationEvent, CancellationToken cancellationToken)
    {
        return NotificationLog.SendAsync(notifications, [Notification.For(integrationEvent, time.GetUtcNow())], logger, cancellationToken);
    }
}
