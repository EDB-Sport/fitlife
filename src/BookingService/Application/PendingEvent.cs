using System.Text;
using FitLife.Correlation;
using FitLife.Messaging;

namespace BookingService.Application;

/// <summary>
/// An integration event saved with its class session, in the same write as the change, until RabbitMQ has taken it (#980,
/// the transactional outbox pattern). <c>Jobs/PendingEventsJob</c> publishes it and then removes it.
/// </summary>
/// <param name="Id">Fixed when the event is saved, and sent as the message's <c>MessageId</c>: a repeated publish keeps it.</param>
/// <param name="RoutingKey">The event's routing key, e.g. <c>reservation-made</c>.</param>
/// <param name="Body">The event as the JSON it is sent as (<see cref="EventJson"/>).</param>
/// <param name="CorrelationId">The correlation ID of the request that saved it, so the message carries it on (#19); null without one.</param>
public sealed record PendingEvent(Guid Id, string RoutingKey, string Body, string? CorrelationId)
{
    /// <summary>The pending event of an integration event, with a new id and the current correlation ID.</summary>
    /// <typeparam name="TEvent">The event type.</typeparam>
    /// <param name="integrationEvent">The event.</param>
    /// <returns>The pending event.</returns>
    public static PendingEvent For<TEvent>(TEvent integrationEvent)
        where TEvent : IIntegrationEvent
    {
        return new PendingEvent(Guid.NewGuid(), TEvent.RoutingKey, Encoding.UTF8.GetString(EventJson.Serialize(integrationEvent)), CorrelationContext.Current);
    }
}
