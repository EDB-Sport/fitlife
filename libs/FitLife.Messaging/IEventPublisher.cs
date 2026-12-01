namespace FitLife.Messaging;

/// <summary>Publishes events to the other contexts. Register it with <c>AddEventPublisher()</c>.</summary>
public interface IEventPublisher
{
    /// <summary>Publishes an event, with the current correlation ID in its headers.</summary>
    /// <typeparam name="TEvent">The event type.</typeparam>
    /// <param name="integrationEvent">The event.</param>
    /// <param name="cancellationToken">Cancels the publish.</param>
    /// <returns>A task that completes when RabbitMQ has the message.</returns>
    Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : IIntegrationEvent;

    /// <summary>
    /// Publishes an event with a message id of the caller's, as the message's <c>MessageId</c>: an event that is published again
    /// (at-least-once, #980) keeps its id.
    /// </summary>
    /// <typeparam name="TEvent">The event type.</typeparam>
    /// <param name="integrationEvent">The event.</param>
    /// <param name="messageId">The event's id, fixed when it was saved.</param>
    /// <param name="cancellationToken">Cancels the publish.</param>
    /// <returns>A task that completes when RabbitMQ has confirmed the message.</returns>
    Task PublishAsync<TEvent>(TEvent integrationEvent, Guid messageId, CancellationToken cancellationToken)
        where TEvent : IIntegrationEvent;
}
