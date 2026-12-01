using FitLife.Correlation;
using RabbitMQ.Client;

namespace FitLife.Messaging;

/// <summary>Publishes events to the <see cref="Exchange"/> topic exchange, with the event's routing key.</summary>
/// <param name="connection">The service's RabbitMQ connection.</param>
public sealed class RabbitMqEventPublisher(RabbitMqConnection connection) : IEventPublisher
{
    /// <summary>The one durable topic exchange every event goes to.</summary>
    public const string Exchange = "fitlife.events";

    /// <summary>Publisher confirms: a publish completes once RabbitMQ has taken the message, and fails if it didn't (#980).</summary>
    private static readonly CreateChannelOptions Confirmed = new(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true);

    /// <inheritdoc />
    public Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : IIntegrationEvent
    {
        return PublishAsync(integrationEvent, Guid.NewGuid(), cancellationToken);
    }

    /// <inheritdoc />
    public async Task PublishAsync<TEvent>(TEvent integrationEvent, Guid messageId, CancellationToken cancellationToken)
        where TEvent : IIntegrationEvent
    {
        IChannel channel = await connection.CreateChannelAsync(Confirmed, cancellationToken).ConfigureAwait(false);
        await using (channel.ConfigureAwait(false))
        {
            await PublishAsync(channel, integrationEvent, messageId, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task PublishAsync<TEvent>(IChannel channel, TEvent integrationEvent, Guid messageId, CancellationToken cancellationToken)
        where TEvent : IIntegrationEvent
    {
        await DeclareExchangeAsync(channel, cancellationToken).ConfigureAwait(false);

        var properties = new BasicProperties
        {
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            MessageId = messageId.ToString(),
            Type = TEvent.RoutingKey,
            // Null by default in RabbitMQ.Client 7
            Headers = new Dictionary<string, object?>(StringComparer.Ordinal),
        };
        CorrelationHeaders.Write(properties.Headers);

        await channel.BasicPublishAsync(Exchange, TEvent.RoutingKey, mandatory: false, properties, EventJson.Serialize(integrationEvent), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Declares the exchange. Idempotent, so publishers and consumers both call it and either may start first.</summary>
    /// <param name="channel">An open channel.</param>
    /// <param name="cancellationToken">Cancels the declaration.</param>
    /// <returns>A task that completes when the exchange exists.</returns>
    internal static Task DeclareExchangeAsync(IChannel channel, CancellationToken cancellationToken)
    {
        return channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);
    }
}
