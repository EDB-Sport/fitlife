using System.Text;
using FitLife.Correlation;
using FitLife.Messaging;
using MembershipService.Domain;
using MembershipCancellationWithdrawnEvent = FitLife.Messaging.Events.MembershipCancellationWithdrawn;
using MembershipCancelledEvent = FitLife.Messaging.Events.MembershipCancelled;
using MembershipPausedEvent = FitLife.Messaging.Events.MembershipPaused;
using PaymentDeadlinePassedEvent = FitLife.Messaging.Events.PaymentDeadlinePassed;
using PaymentFailedEvent = FitLife.Messaging.Events.PaymentFailed;

namespace MembershipService.Application;

/// <summary>
/// Membership's five integration events (#251, #649, #863, #1289) as the pending events a handler saves with the membership (#1032),
/// and back. The handler saves them in the same save as the change; <c>Jobs/PendingEventsJob</c> publishes them.
/// </summary>
public static class MembershipEvents
{
    private static readonly Dictionary<string, Func<PendingEvent, object>> Readers = new(StringComparer.Ordinal)
    {
        [MembershipPausedEvent.RoutingKey] = ReadAs<MembershipPausedEvent>,
        [MembershipCancelledEvent.RoutingKey] = ReadAs<MembershipCancelledEvent>,
        [MembershipCancellationWithdrawnEvent.RoutingKey] = ReadAs<MembershipCancellationWithdrawnEvent>,
        [PaymentFailedEvent.RoutingKey] = ReadAs<PaymentFailedEvent>,
        [PaymentDeadlinePassedEvent.RoutingKey] = ReadAs<PaymentDeadlinePassedEvent>,
    };

    private static readonly Dictionary<string, Func<IEventPublisher, PendingEvent, CancellationToken, Task>> Publishers = new(StringComparer.Ordinal)
    {
        [MembershipPausedEvent.RoutingKey] = PublishAs<MembershipPausedEvent>,
        [MembershipCancelledEvent.RoutingKey] = PublishAs<MembershipCancelledEvent>,
        [MembershipCancellationWithdrawnEvent.RoutingKey] = PublishAs<MembershipCancellationWithdrawnEvent>,
        [PaymentFailedEvent.RoutingKey] = PublishAs<PaymentFailedEvent>,
        [PaymentDeadlinePassedEvent.RoutingKey] = PublishAs<PaymentDeadlinePassedEvent>,
    };

    /// <summary><c>MembershipPaused</c> for the member's pause.</summary>
    /// <param name="memberId">The member whose membership is paused.</param>
    /// <param name="from">The first day of the pause.</param>
    /// <param name="to">The last day of the pause.</param>
    /// <returns>The pending event.</returns>
    public static PendingEvent MembershipPaused(Guid memberId, DateOnly from, DateOnly to)
    {
        return Pending(new MembershipPausedEvent(memberId.ToString(), from, to));
    }

    /// <summary><c>MembershipCancelled</c> for the member's cancellation.</summary>
    /// <param name="memberId">The member whose membership is cancelled.</param>
    /// <param name="lastTrainingDay">The last day the member may train.</param>
    /// <param name="cancelledAt">When it was cancelled.</param>
    /// <returns>The pending event.</returns>
    public static PendingEvent MembershipCancelled(Guid memberId, DateOnly lastTrainingDay, DateTimeOffset cancelledAt)
    {
        return Pending(new MembershipCancelledEvent(memberId.ToString(), lastTrainingDay, cancelledAt));
    }

    /// <summary><c>MembershipCancellationWithdrawn</c> for the member who took back their cancellation (#1289).</summary>
    /// <param name="memberId">The member whose cancellation is taken back.</param>
    /// <param name="lastTrainingDay">The last training day of the cancellation, which no longer applies.</param>
    /// <param name="withdrawnAt">When the member took it back.</param>
    /// <returns>The pending event.</returns>
    public static PendingEvent MembershipCancellationWithdrawn(Guid memberId, DateOnly lastTrainingDay, DateTimeOffset withdrawnAt)
    {
        return Pending(new MembershipCancellationWithdrawnEvent(memberId.ToString(), lastTrainingDay, withdrawnAt));
    }

    /// <summary><c>PaymentFailed</c> for the member's declined charge.</summary>
    /// <param name="memberId">The member whose fee was not paid.</param>
    /// <param name="failedAt">When the charge failed.</param>
    /// <returns>The pending event.</returns>
    public static PendingEvent PaymentFailed(Guid memberId, DateTimeOffset failedAt)
    {
        return Pending(new PaymentFailedEvent(memberId.ToString(), failedAt));
    }

    /// <summary><c>PaymentDeadlinePassed</c> for the member whose fee is still missing.</summary>
    /// <param name="memberId">The member whose fee is still missing.</param>
    /// <param name="paymentMissingSince">The day the membership became Betaling mangler.</param>
    /// <param name="passedAt">When Membership found the deadline passed.</param>
    /// <returns>The pending event.</returns>
    public static PendingEvent PaymentDeadlinePassed(Guid memberId, DateOnly paymentMissingSince, DateTimeOffset passedAt)
    {
        return Pending(new PaymentDeadlinePassedEvent(memberId.ToString(), paymentMissingSince, passedAt));
    }

    /// <summary>The pending event of an integration event, with a new id and the current correlation ID.</summary>
    /// <typeparam name="TEvent">The event type.</typeparam>
    /// <param name="integrationEvent">The event.</param>
    /// <returns>The pending event.</returns>
    public static PendingEvent Pending<TEvent>(TEvent integrationEvent)
        where TEvent : IIntegrationEvent
    {
        return new PendingEvent(Guid.NewGuid(), TEvent.RoutingKey, Encoding.UTF8.GetString(EventJson.Serialize(integrationEvent)), CorrelationContext.Current);
    }

    /// <summary>The integration event a pending event holds.</summary>
    /// <param name="pendingEvent">The pending event.</param>
    /// <returns>The event, as the record of its routing key.</returns>
    /// <exception cref="InvalidOperationException">The routing key is none of Membership's five events.</exception>
    public static object Read(PendingEvent pendingEvent)
    {
        ArgumentNullException.ThrowIfNull(pendingEvent);
        return ValueFor(Readers, pendingEvent)(pendingEvent);
    }

    /// <summary>Publishes a pending event with its id as the message id. The caller sets the correlation ID it was saved with.</summary>
    /// <param name="events">The RabbitMQ publisher.</param>
    /// <param name="pendingEvent">The pending event.</param>
    /// <param name="cancellationToken">Cancels the publish.</param>
    /// <returns>A task that completes when RabbitMQ has taken the message.</returns>
    /// <exception cref="InvalidOperationException">The routing key is none of Membership's five events.</exception>
    public static Task PublishAsync(IEventPublisher events, PendingEvent pendingEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(pendingEvent);
        return ValueFor(Publishers, pendingEvent)(events, pendingEvent, cancellationToken);
    }

    private static TValue ValueFor<TValue>(Dictionary<string, TValue> byRoutingKey, PendingEvent pendingEvent)
    {
        if (byRoutingKey.TryGetValue(pendingEvent.RoutingKey, out TValue? value))
        {
            return value;
        }

        throw new InvalidOperationException($"Pending event {pendingEvent.Id} has routing key {pendingEvent.RoutingKey}, which is none of Membership's events.");
    }

    private static TEvent Deserialize<TEvent>(PendingEvent pendingEvent)
        where TEvent : IIntegrationEvent
    {
        return EventJson.Deserialize<TEvent>(Encoding.UTF8.GetBytes(pendingEvent.Body));
    }

    private static object ReadAs<TEvent>(PendingEvent pendingEvent)
        where TEvent : IIntegrationEvent
    {
        return Deserialize<TEvent>(pendingEvent);
    }

    private static Task PublishAs<TEvent>(IEventPublisher events, PendingEvent pendingEvent, CancellationToken cancellationToken)
        where TEvent : IIntegrationEvent
    {
        return events.PublishAsync(Deserialize<TEvent>(pendingEvent), pendingEvent.Id, cancellationToken);
    }
}
