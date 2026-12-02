using System.Text;
using FitLife.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace FitLife.Flows.IntegrationTests;

/// <summary>
/// A queue of the test's own on the events exchange: keeps the first message with the routing key, as it went over the wire.
/// The services' queues still get their copy.
/// </summary>
internal sealed class EventSpy : IAsyncDisposable
{
    private readonly TaskCompletionSource<string> _first = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly IConnection _connection;
    private readonly IChannel _channel;

    private EventSpy(IConnection connection, IChannel channel)
    {
        _connection = connection;
        _channel = channel;
    }

    /// <summary>Binds the queue, so every message published from now on is seen.</summary>
    /// <param name="routingKey">The event's routing key.</param>
    /// <returns>The listening spy.</returns>
    public static async Task<EventSpy> ListenAsync(string routingKey)
    {
        var factory = new ConnectionFactory { Uri = new Uri(FlowInfrastructure.RabbitMq.GetConnectionString()) };
        IConnection connection = await factory.CreateConnectionAsync().ConfigureAwait(false);
        IChannel channel = await connection.CreateChannelAsync().ConfigureAwait(false);
        var spy = new EventSpy(connection, channel);

        // As the services declare it; the queue is named by the broker and goes away with the connection
        await channel.ExchangeDeclareAsync(RabbitMqEventPublisher.Exchange, ExchangeType.Topic, durable: true).ConfigureAwait(false);
        QueueDeclareOk queue = await channel.QueueDeclareAsync().ConfigureAwait(false);
        await channel.QueueBindAsync(queue.QueueName, RabbitMqEventPublisher.Exchange, routingKey).ConfigureAwait(false);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) =>
        {
            spy._first.TrySetResult(Encoding.UTF8.GetString(delivery.Body.Span));
            return Task.CompletedTask;
        };
        await channel.BasicConsumeAsync(queue.QueueName, autoAck: true, consumer).ConfigureAwait(false);
        return spy;
    }

    /// <summary>Waits for the first message.</summary>
    /// <param name="timeout">How long to wait.</param>
    /// <returns>The message body.</returns>
    public Task<string> FirstAsync(TimeSpan timeout)
    {
        return _first.Task.WaitAsync(timeout);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _channel.DisposeAsync().ConfigureAwait(false);
        await _connection.DisposeAsync().ConfigureAwait(false);
    }
}
