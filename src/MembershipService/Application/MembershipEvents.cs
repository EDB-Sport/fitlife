using System.Text;
using FitLife.Correlation;
using FitLife.Messaging;
using FitLife.Messaging.Events;
using MembershipService.Domain;

namespace MembershipService.Application;

/// <summary>
/// Membership's four integration events (#251, #649, #863) as the pending events a handler saves with the membership (#1032),
/// and back. The handler saves them in the same save as the change; <c>Jobs/PendingEventsJob</c> publishes them.
/// </summary>
public static class MembershipEvents
{
    private static readonly Dictionary<string, Func<PendingEvent, object>> Readers = new(StringComparer.Ordinal)
    {
        [MembershipPaused.RoutingKey] = ReadAs<MembershipPaused>,
        [MembershipCancelled.RoutingKey] = ReadAs<MembershipCancelled>,
        [PaymentFailed.RoutingKey] = ReadAs<PaymentFailed>,
        [PaymentDeadlinePassed.RoutingKey] = ReadAs<PaymentDeadlinePassed>,
    };

    private static readonly Dictionary<string, Func<IEventPublisher, PendingEvent, CancellationToken, Task>> Publishers = new(StringComparer.Ordinal)
    {
        [MembershipPaused.RoutingKey] = PublishAs<MembershipPaused>,
        [MembershipCancelled.RoutingKey] = PublishAs<MembershipCancelled>,
        [PaymentFailed.RoutingKey] = PublishAs<PaymentFailed>,
        [PaymentDeadlinePassed.RoutingKey] = PublishAs<PaymentDeadlinePassed>,
    };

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
    /// <exception cref="InvalidOperationException">The routing key is none of Membership's four events.</exception>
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
    /// <exception cref="InvalidOperationException">The routing key is none of Membership's four events.</exception>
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
