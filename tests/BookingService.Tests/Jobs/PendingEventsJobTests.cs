using BookingService.Application;
using BookingService.Jobs;
using BookingService.Tests.Application;
using FitLife.Correlation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ReservationMadeEvent = FitLife.Messaging.Events.ReservationMade;

namespace BookingService.Tests.Jobs;

/// <summary>
/// The job that publishes the events saved with each class session and removes each one once RabbitMQ has taken it (#980):
/// a RabbitMQ outage keeps them, and the next run publishes them.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // a fresh clock, store and publisher for every test
public sealed class PendingEventsJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);
    // Only a guard so a broken job fails the test instead of hanging it; the job itself runs on the fake clock
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly InMemoryPendingEvents _pending = new();
    private readonly RecordingEventPublisher _rabbitMq = new();

    [Test]
    public async Task RunOnceAsync_PublishesEachPendingEventWithItsIdAsTheMessageIdAndRemovesIt()
    {
        // Arrange
        PendingEvent first = Pending("first");
        PendingEvent second = Pending("second");
        _pending.Add(first, second);
        using PendingEventsJob job = Job();

        // Act
        await job.RunOnceAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_rabbitMq.Published, Is.EqualTo(new object[] { Event("first"), Event("second") }));
            Assert.That(_rabbitMq.MessageIds, Is.EqualTo(new[] { first.Id, second.Id }));
            Assert.That(_pending.Stored, Is.Empty);
        });
    }

    [Test]
    public async Task RunOnceAsync_WhenRabbitMqIsDown_KeepsEveryEvent()
    {
        // Arrange
        _pending.Add(Pending("first"), Pending("second"));
        _rabbitMq.Failure = new InvalidOperationException("RabbitMQ is down.");
        using PendingEventsJob job = Job();

        // Act
        await job.RunOnceAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_pending.Stored, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task RunOnceAsync_WhenAPublishFails_StopsThereSoTheOrderIsKept()
    {
        // Arrange: RabbitMQ takes the first and then goes away
        PendingEvent first = Pending("first");
        PendingEvent second = Pending("second");
        PendingEvent third = Pending("third");
        _pending.Add(first, second, third);
        _rabbitMq.SucceedingPublishes = 1;
        using PendingEventsJob job = Job();

        // Act
        await job.RunOnceAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_rabbitMq.Published, Is.EqualTo(new object[] { Event("first") }));
            Assert.That(_pending.Stored, Is.EqualTo(new[] { second, third }));
        });
    }

    [Test]
    public async Task RunOnceAsync_PublishesInsideTheCorrelationIdTheEventWasSavedWith()
    {
        // Arrange: the request that saved the event is long gone when the job publishes it
        PendingEvent saved;
        using (CorrelationContext.Begin(NullLogger.Instance, "the-requests-id"))
        {
            saved = Pending("first");
        }

        _pending.Add(saved);
        string? correlationIdAtPublish = null;
        _rabbitMq.OnPublish = () => correlationIdAtPublish = CorrelationContext.Current;
        using PendingEventsJob job = Job();

        // Act
        await job.RunOnceAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(correlationIdAtPublish, Is.EqualTo("the-requests-id"));
    }

    [Test]
    public async Task ExecuteAsync_WhenRabbitMqComesBack_PublishesAfterOneInterval()
    {
        // Arrange: the first run, at start, finds RabbitMQ down
        _pending.Add(Pending("first"));
        _rabbitMq.Failure = new InvalidOperationException("RabbitMQ is down.");
        using PendingEventsJob job = Job();
        await job.StartAsync(CancellationToken.None).ConfigureAwait(false);
        await _rabbitMq.FirstAttempt.WaitAsync(TestTimeout).ConfigureAwait(false);
        _rabbitMq.Failure = null;

        // Act
        _clock.Advance(Interval);
        await _pending.FirstRemove.WaitAsync(TestTimeout).ConfigureAwait(false);

        // Assert
        await job.StopAsync(CancellationToken.None).ConfigureAwait(false);
        Assert.That(_rabbitMq.Published, Is.EqualTo(new object[] { Event("first") }));
    }

    [Test]
    public async Task ExecuteAsync_BeforeTheIntervalHasPassed_DoesNotRunAgain()
    {
        // Arrange
        _pending.Add(Pending("first"));
        _rabbitMq.Failure = new InvalidOperationException("RabbitMQ is down.");
        using PendingEventsJob job = Job();
        await job.StartAsync(CancellationToken.None).ConfigureAwait(false);
        // FirstAttempt completes only once the attempt's outcome is decided, so this cannot make that attempt publish (#1214)
        await _rabbitMq.FirstAttempt.WaitAsync(TestTimeout).ConfigureAwait(false);
        _rabbitMq.Failure = null;

        // Act: a second short of the interval, then the second that completes it
        _clock.Advance(Interval - TimeSpan.FromSeconds(1));
        _clock.Advance(TimeSpan.FromSeconds(1));
        await _pending.FirstRemove.WaitAsync(TestTimeout).ConfigureAwait(false);

        // Assert: one run at start and one at the interval, none at the first advance
        await job.StopAsync(CancellationToken.None).ConfigureAwait(false);
        Assert.That(_rabbitMq.Attempts, Is.EqualTo(2));
    }

    [Test]
    public async Task ExecuteAsync_WhenTheStoreFails_KeepsRunning()
    {
        // Arrange: MongoDB is down at the first run
        _pending.Add(Pending("first"));
        _pending.ListsToFail = 1;
        using PendingEventsJob job = Job();
        await job.StartAsync(CancellationToken.None).ConfigureAwait(false);
        await _pending.FirstList.WaitAsync(TestTimeout).ConfigureAwait(false);

        // Act
        _clock.Advance(Interval);
        await _pending.FirstRemove.WaitAsync(TestTimeout).ConfigureAwait(false);

        // Assert
        await job.StopAsync(CancellationToken.None).ConfigureAwait(false);
        Assert.That(_rabbitMq.Published, Is.EqualTo(new object[] { Event("first") }));
    }

    /// <summary>A ReservationMade whose reservation id tells the events apart.</summary>
    private static ReservationMadeEvent Event(string reservationId)
    {
        return new ReservationMadeEvent(reservationId, "the-class-session", "the-member", Now.AddDays(1));
    }

    private static PendingEvent Pending(string reservationId)
    {
        return PendingEvent.For(Event(reservationId));
    }

    private PendingEventsJob Job()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IPendingEventRepository>(_pending);
        ServiceProvider provider = services.BuildServiceProvider();
        return new PendingEventsJob(
            provider.GetRequiredService<IServiceScopeFactory>(),
            _rabbitMq,
            Options.Create(new PendingEventsOptions { Interval = Interval }),
            _clock,
            NullLogger<PendingEventsJob>.Instance);
    }

    /// <summary>The pending events of every class session, in the order they were saved.</summary>
    private sealed class InMemoryPendingEvents : IPendingEventRepository
    {
        private readonly List<PendingEvent> _stored = [];
        private readonly TaskCompletionSource _firstList = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _firstRemove = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IReadOnlyList<PendingEvent> Stored
        {
            get
            {
                lock (_stored)
                {
                    return [.. _stored];
                }
            }
        }

        /// <summary>How many of the next lists fail as an unreachable MongoDB does.</summary>
        public int ListsToFail { get; set; }

        public Task FirstList => _firstList.Task;

        public Task FirstRemove => _firstRemove.Task;

        public void Add(params PendingEvent[] pendingEvents)
        {
            lock (_stored)
            {
                _stored.AddRange(pendingEvents);
            }
        }

        public Task<IReadOnlyList<PendingEvent>> ListAsync(CancellationToken cancellationToken)
        {
            _firstList.TrySetResult();
            if (ListsToFail > 0)
            {
                ListsToFail--;
                return Task.FromException<IReadOnlyList<PendingEvent>>(new TimeoutException("MongoDB didn't answer."));
            }

            return Task.FromResult(Stored);
        }

        public Task RemoveAsync(Guid pendingEventId, CancellationToken cancellationToken)
        {
            lock (_stored)
            {
                _stored.RemoveAll(pendingEvent => pendingEvent.Id == pendingEventId);
            }

            _firstRemove.TrySetResult();
            return Task.CompletedTask;
        }
    }
}
