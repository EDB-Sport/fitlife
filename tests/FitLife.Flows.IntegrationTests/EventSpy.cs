using FitLife.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace FitLife.Flows.IntegrationTests;

/// <summary>
/// A queue of the test's own, bound to one routing key on the events exchange: it sees the message the producer really sent
/// (#700), next to the services' own queues.
/// </summary>
internal sealed class EventSpy : IAsyncDisposable
{
    private readonly IConnection _connection;
    private readonly IChannel _channel;
    private readonly TaskCompletionSource<string> _first = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private EventSpy(IConnection connection, IChannel channel)
    {
        _connection = connection;
        _channel = channel;
    }

    /// <summary>Binds a new exclusive queue to the routing key and starts listening.</summary>
    /// <param name="routingKey">The event's routing key, e.g. <c>membership-paused</c>.</param>
    /// <returns>The spy, listening.</returns>
    public static async Task<EventSpy> ListenAsync(string routingKey)
    {
        var factory = new ConnectionFactory { Uri = new Uri(FlowInfrastructure.RabbitMq.GetConnectionString()) };
        IConnection connection = await factory.CreateConnectionAsync().ConfigureAwait(false);
        IChannel channel = await connection.CreateChannelAsync().ConfigureAwait(false);
        var spy = new EventSpy(connection, channel);
        await channel.ExchangeDeclareAsync(RabbitMqEventPublisher.Exchange, ExchangeType.Topic, durable: true, autoDelete: false).ConfigureAwait(false);
        QueueDeclareOk queue = await channel.QueueDeclareAsync(queue: string.Empty, durable: false, exclusive: true, autoDelete: true).ConfigureAwait(false);
        await channel.QueueBindAsync(queue.QueueName, RabbitMqEventPublisher.Exchange, routingKey).ConfigureAwait(false);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) =>
        {
            spy._first.TrySetResult(System.Text.Encoding.UTF8.GetString(delivery.Body.Span));
            return Task.CompletedTask;
        };
        await channel.BasicConsumeAsync(queue.QueueName, autoAck: true, consumer).ConfigureAwait(false);
        return spy;
    }

    /// <summary>The body of the first message on the routing key.</summary>
    /// <param name="timeout">How long to wait for it.</param>
    /// <returns>The message body as JSON text.</returns>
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
