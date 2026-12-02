using System.Collections.Concurrent;
using System.Text;
using FitLife.Messaging.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace FitLife.Messaging.Tests;

/// <summary>
/// A message the subscriber fails on is tried again after a wait that grows with each delivery, and the last failed delivery,
/// or a body that isn't the event, is dead-lettered with an Error line (#1204). On a mocked channel and a fake clock.
/// </summary>
public sealed class RabbitMqEventConsumerRedeliveryTests
{
    private const string Queue = "notification.reservation-made";

    private static readonly ReservationMade Sample = new("reservation-1", "class-session-1", "member-1", new DateTimeOffset(2026, 12, 1, 17, 0, 0, TimeSpan.Zero));

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    // QueueTopology.RedeliveryWaits written out, so that a changed wait fails here. x-delivery-count is how many
    // deliveries came before this one: none on the first
    [TestCase(0, 1)]
    [TestCase(1, 2)]
    [TestCase(2, 4)]
    [TestCase(3, 8)]
    [TestCase(4, 16)]
    public async Task Deliver_SubscriberThrows_DoesNotRejectItBeforeTheWaitForThatDelivery(long deliveryCount, int waitSeconds)
    {
        // Arrange
        using var rabbitMq = new FakeRabbitMq();
        var time = new FakeTimeProvider();
        using RabbitMqEventConsumer<ReservationMade> consumer = Create(rabbitMq, time, new CapturingLogger());
        await StartAsync(consumer).ConfigureAwait(false);
        await rabbitMq.DeliverAsync(7, EventJson.Serialize(Sample), DeliveryCount(deliveryCount)).ConfigureAwait(false);

        // Act: a timer that is due fires inside Advance
        time.Advance(TimeSpan.FromSeconds(waitSeconds) - TimeSpan.FromMilliseconds(1));

        // Assert
        rabbitMq.Channel.Verify(channel => channel.BasicRejectAsync(It.IsAny<ulong>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestCase(0, 1)]
    [TestCase(1, 2)]
    [TestCase(2, 4)]
    [TestCase(3, 8)]
    [TestCase(4, 16)]
    public async Task Deliver_SubscriberThrows_RejectsItWithRequeueOnceTheWaitForThatDeliveryHasPassed(long deliveryCount, int waitSeconds)
    {
        // Arrange
        using var rabbitMq = new FakeRabbitMq();
        TaskCompletionSource<bool> requeue = FirstRejection(rabbitMq);
        var time = new FakeTimeProvider();
        using RabbitMqEventConsumer<ReservationMade> consumer = Create(rabbitMq, time, new CapturingLogger());
        await StartAsync(consumer).ConfigureAwait(false);
        await rabbitMq.DeliverAsync(7, EventJson.Serialize(Sample), DeliveryCount(deliveryCount)).ConfigureAwait(false);

        // Act
        time.Advance(TimeSpan.FromSeconds(waitSeconds));

        // Assert
        Assert.That(await requeue.Task.WaitAsync(Timeout).ConfigureAwait(false), Is.True);
    }

    [Test]
    public async Task Deliver_SubscriberThrows_ReturnsBeforeTheWaitSoTheNextMessageIsHandedOver()
    {
        // Arrange: the clock never moves, so a consumer that waits inside the delivery never returns from it
        using var rabbitMq = new FakeRabbitMq();
        using RabbitMqEventConsumer<ReservationMade> consumer = Create(rabbitMq, new FakeTimeProvider(), new CapturingLogger());
        await StartAsync(consumer).ConfigureAwait(false);

        // Act
        Task delivered = rabbitMq.DeliverAsync(7, EventJson.Serialize(Sample));

        // Assert
        await Assert.ThatAsync(() => delivered.WaitAsync(Timeout), Throws.Nothing).ConfigureAwait(false);
    }

    [Test]
    public async Task Deliver_TheLastDeliveryFails_RejectsItWithoutRequeueAtOnce()
    {
        // Arrange
        using var rabbitMq = new FakeRabbitMq();
        TaskCompletionSource<bool> requeue = FirstRejection(rabbitMq);
        using RabbitMqEventConsumer<ReservationMade> consumer = Create(rabbitMq, new FakeTimeProvider(), new CapturingLogger());
        await StartAsync(consumer).ConfigureAwait(false);

        // Act: the first delivery plus DeliveryLimit (5) redeliveries, so 5 came before this one
        await rabbitMq.DeliverAsync(7, EventJson.Serialize(Sample), DeliveryCount(5)).ConfigureAwait(false);

        // Assert
        Assert.That(await requeue.Task.WaitAsync(Timeout).ConfigureAwait(false), Is.False);
    }

    [Test]
    public async Task Deliver_TheLastDeliveryFails_LogsAnErrorThatItIsDeadLetteredWithTheQueueAndMessageId()
    {
        // Arrange
        using var rabbitMq = new FakeRabbitMq();
        var logger = new CapturingLogger();
        using RabbitMqEventConsumer<ReservationMade> consumer = Create(rabbitMq, new FakeTimeProvider(), logger);
        await StartAsync(consumer).ConfigureAwait(false);

        // Act
        await rabbitMq.DeliverAsync(7, EventJson.Serialize(Sample), DeliveryCount(5), "message-42").ConfigureAwait(false);

        // Assert
        Assert.That(logger.Errors, Has.Some.Contains("is dead-lettered").And.Contains(Queue).And.Contains("message-42"));
    }

    [Test]
    public async Task Deliver_SubscriberThrowsBeforeTheLastDelivery_DoesNotLogThatItIsDeadLettered()
    {
        // Arrange
        using var rabbitMq = new FakeRabbitMq();
        var logger = new CapturingLogger();
        using RabbitMqEventConsumer<ReservationMade> consumer = Create(rabbitMq, new FakeTimeProvider(), logger);
        await StartAsync(consumer).ConfigureAwait(false);

        // Act
        await rabbitMq.DeliverAsync(7, EventJson.Serialize(Sample), DeliveryCount(4), "message-42").ConfigureAwait(false);

        // Assert
        Assert.That(logger.Errors, Has.None.Contains("is dead-lettered"));
    }

    [Test]
    public async Task Deliver_ABodyThatIsNotTheEvent_LogsAnErrorThatItIsDeadLetteredWithTheQueueAndMessageId()
    {
        // Arrange
        using var rabbitMq = new FakeRabbitMq();
        var logger = new CapturingLogger();
        using RabbitMqEventConsumer<ReservationMade> consumer = Create(rabbitMq, new FakeTimeProvider(), logger);
        await StartAsync(consumer).ConfigureAwait(false);

        // Act
        await rabbitMq.DeliverAsync(7, Encoding.UTF8.GetBytes("not json"), messageId: "message-42").ConfigureAwait(false);

        // Assert
        Assert.That(logger.Errors, Has.Some.Contains("is dead-lettered").And.Contains(Queue).And.Contains("message-42"));
    }

    private static Dictionary<string, object?> DeliveryCount(long count)
    {
        return new Dictionary<string, object?>(StringComparer.Ordinal) { ["x-delivery-count"] = count };
    }

    /// <summary>Completes with whether the first rejected message was requeued.</summary>
    private static TaskCompletionSource<bool> FirstRejection(FakeRabbitMq rabbitMq)
    {
        var first = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        rabbitMq.Channel
            .Setup(channel => channel.BasicRejectAsync(It.IsAny<ulong>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .Callback((ulong _, bool requeue, CancellationToken _) => first.TrySetResult(requeue))
            .Returns(ValueTask.CompletedTask);
        return first;
    }

    /// <summary>A consumer whose subscriber always throws.</summary>
    private static RabbitMqEventConsumer<ReservationMade> Create(FakeRabbitMq rabbitMq, TimeProvider time, CapturingLogger logger)
    {
        ServiceProvider services = new ServiceCollection().AddSingleton<IEventSubscriber<ReservationMade>>(new ThrowingSubscriber()).BuildServiceProvider();
        return new RabbitMqEventConsumer<ReservationMade>(rabbitMq.Client, services.GetRequiredService<IServiceScopeFactory>(), logger, time, "notification");
    }

    private static async Task StartAsync(RabbitMqEventConsumer<ReservationMade> consumer)
    {
        await consumer.StartAsync(CancellationToken.None).ConfigureAwait(false);
        await consumer.Consuming.WaitAsync(Timeout).ConfigureAwait(false);
    }

    /// <summary>Records every Error line as written.</summary>
    private sealed class CapturingLogger : ILogger<RabbitMqEventConsumer<ReservationMade>>
    {
        public ConcurrentQueue<string> Errors { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Error)
            {
                Errors.Enqueue(formatter(state, exception));
            }
        }
    }

    private sealed class ThrowingSubscriber : IEventSubscriber<ReservationMade>
    {
        public Task HandleAsync(ReservationMade integrationEvent, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("The subscriber fails on purpose.");
        }
    }
}
