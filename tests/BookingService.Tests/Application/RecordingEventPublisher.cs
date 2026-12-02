using FitLife.Messaging;

namespace BookingService.Tests.Application;

/// <summary>
/// An <see cref="IEventPublisher"/> that keeps what is published with its message id, or fails as a RabbitMQ that is down does
/// (#192, #980).
/// </summary>
public sealed class RecordingEventPublisher : IEventPublisher
{
    private readonly List<object> _published = [];
    private readonly List<Guid> _messageIds = [];
    private readonly TaskCompletionSource _firstAttempt = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _attempts;

    /// <summary>The published events, in order.</summary>
    public IReadOnlyList<object> Published
    {
        get
        {
            lock (_published)
            {
                return [.. _published];
            }
        }
    }

    /// <summary>The message id of each published event, in the same order.</summary>
    public IReadOnlyList<Guid> MessageIds
    {
        get
        {
            lock (_published)
            {
                return [.. _messageIds];
            }
        }
    }

    /// <summary>When set, every publish fails with it.</summary>
    public Exception? Failure { get; set; }

    /// <summary>When set, that many publishes succeed and every later one fails, as a RabbitMQ that goes away does.</summary>
    public int? SucceedingPublishes { get; set; }

    /// <summary>Runs at each publish, before the event is kept, e.g. to see the correlation ID it runs in.</summary>
    public Action? OnPublish { get; set; }

    /// <summary>How many publishes were tried, failed ones included.</summary>
    public int Attempts => Volatile.Read(ref _attempts);

    /// <summary>Completes at the first publish attempt, once its outcome is decided (#1214).</summary>
    public Task FirstAttempt => _firstAttempt.Task;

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
        Interlocked.Increment(ref _attempts);
        Exception? failure = Failure;
        if (failure is null && SucceedingPublishes is { } succeeding && Published.Count >= succeeding)
        {
            failure = new InvalidOperationException("RabbitMQ went away.");
        }

        // Only once the outcome is decided: a test that changes Failure or SucceedingPublishes after this signal
        // must not change an attempt it was told about (#1214)
        _firstAttempt.TrySetResult();

        if (failure is not null)
        {
            return Task.FromException(failure);
        }

        OnPublish?.Invoke();
        lock (_published)
        {
            _published.Add(integrationEvent);
            _messageIds.Add(messageId);
        }

        return Task.CompletedTask;
    }
}
