using System.Text;
using FitLife.Contracts.Testing;
using FitLife.Correlation;
using FitLife.Messaging;
using FitLife.Messaging.Events;
using Microsoft.Extensions.Logging.Abstractions;
using NotificationService.Models;
using NotificationService.Subscribers;

namespace NotificationService.Tests;

/// <summary>Notification tells a member that a charge of the membership fee failed (#224).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // a fresh repository and logger for every test
public sealed class PaymentFailedSubscriberTests
{
    private static readonly PaymentFailed Failed = new("member-1", new DateTimeOffset(2026, 11, 24, 10, 0, 0, TimeSpan.FromHours(1)));

    private static readonly string[] CorrelatedLine = ["Notification to member member-1: Betalingen af dit medlemskab blev ikke gennemført. (correlation ID corr-1)"];

    private readonly InMemoryNotificationRepository _repository = new();
    private readonly CapturingLogger<PaymentFailedSubscriber> _logger = new();

    [Test]
    public async Task HandleAsync_TheContractExample_StoresANotification()
    {
        // Arrange
        PaymentFailed example = EventJson.Deserialize<PaymentFailed>(Encoding.UTF8.GetBytes(EventSchemas.Example("payment-failed")));

        // Act
        await Subscriber().HandleAsync(example, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_repository.Stored.Select(notification => notification.MemberId), Is.EqualTo(new[] { example.MemberId }));
    }

    [Test]
    public async Task HandleAsync_PaymentFailed_StoresTheText()
    {
        // Act
        await Subscriber().HandleAsync(Failed, CancellationToken.None).ConfigureAwait(false);

        // Assert: no deadline and no consequence, the 7-day rule is not in the PoC
        Assert.That(_repository.Stored.Single().Text, Is.EqualTo("Betalingen af dit medlemskab blev ikke gennemført."));
    }

    [Test]
    public async Task HandleAsync_PaymentFailed_StoresTheMemberTheKindAndTheTime()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 11, 30, 9, 15, 0, TimeSpan.Zero);

        // Act
        await new PaymentFailedSubscriber(_repository, new FixedTime(now), _logger).HandleAsync(Failed, CancellationToken.None).ConfigureAwait(false);

        // Assert: the key is the member and the moment of the failure, as UTC (contracts/events/README.md)
        Notification stored = _repository.Stored.Single();
        Assert.That((stored.Id, stored.MemberId, stored.Kind, stored.OccurredAt), Is.EqualTo(("payment-failed:member-1:2026-11-24T09:00:00Z", "member-1", "PaymentFailed", now)));
    }

    [Test]
    public async Task HandleAsync_SameEventTwice_StoresOneNotification()
    {
        // Arrange
        PaymentFailedSubscriber subscriber = Subscriber();
        await subscriber.HandleAsync(Failed, CancellationToken.None).ConfigureAwait(false);

        // Act
        await subscriber.HandleAsync(Failed, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That((_repository.Stored.Count, _logger.NotificationLines.Count()), Is.EqualTo((1, 1)));
    }

    [Test]
    public async Task HandleAsync_TheSameMomentInAnotherOffset_StoresOneNotification()
    {
        // Arrange
        PaymentFailedSubscriber subscriber = Subscriber();
        await subscriber.HandleAsync(Failed, CancellationToken.None).ConfigureAwait(false);

        // Act: one instant gives one id, whatever offset the event carries
        await subscriber.HandleAsync(Failed with { FailedAt = Failed.FailedAt.ToUniversalTime() }, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_repository.Stored, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task HandleAsync_ALaterFailure_StoresANewNotification()
    {
        // Arrange
        PaymentFailedSubscriber subscriber = Subscriber();
        await subscriber.HandleAsync(Failed, CancellationToken.None).ConfigureAwait(false);

        // Act: the next failed charge is a new event
        await subscriber.HandleAsync(Failed with { FailedAt = Failed.FailedAt.AddMonths(1) }, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_repository.Stored, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task HandleAsync_InsideACorrelationId_LogsOneLineWithTheMemberTheTextAndTheId()
    {
        // Act
        using (CorrelationContext.Begin(NullLogger.Instance, "corr-1"))
        {
            await Subscriber().HandleAsync(Failed, CancellationToken.None).ConfigureAwait(false);
        }

        // Assert
        Assert.That(_logger.NotificationLines, Is.EqualTo(CorrelatedLine));
    }

    private PaymentFailedSubscriber Subscriber()
    {
        return new PaymentFailedSubscriber(_repository, TimeProvider.System, _logger);
    }
}
