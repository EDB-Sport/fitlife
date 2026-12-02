using System.Collections.Concurrent;
using FitLife.Messaging;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>
/// Keeps what Booking publishes, so the HTTP tests need no RabbitMQ (#192). The flow tests use the real one. With
/// <see cref="Failure"/> set, every publish fails as a RabbitMQ that is down does (#980).
/// </summary>
internal sealed class RecordingEventPublisher : IEventPublisher
{
    private readonly ConcurrentQueue<object> _published = new();

    /// <summary>The published events, in order.</summary>
    public IReadOnlyList<object> Published => _published.ToArray();

    /// <summary>When set, every publish fails with it.</summary>
    public Exception? Failure { get; set; }

    /// <inheritdoc />
    public Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : IIntegrationEvent
    {
        return PublishAsync(integrationEvent, Guid.NewGuid(), cancellationToken);
    }

    /// <inheritdoc />
    public Task PublishAsync<TEvent>(TEvent integrationEvent, Guid messageId, CancellationToken cancellationToken)
        where TEvent : IIntegrationEvent
    {
        if (Failure is { } failure)
        {
            return Task.FromException(failure);
        }

        _published.Enqueue(integrationEvent);
        return Task.CompletedTask;
    }
}
