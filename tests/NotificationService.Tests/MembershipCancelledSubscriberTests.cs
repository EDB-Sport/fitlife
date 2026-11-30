using System.Text;
using FitLife.Contracts.Testing;
using FitLife.Correlation;
using FitLife.Messaging;
using FitLife.Messaging.Events;
using Microsoft.Extensions.Logging.Abstractions;
using NotificationService.Models;
using NotificationService.Subscribers;

namespace NotificationService.Tests;

/// <summary>Notification tells a member that the membership is cancelled, and the last training day (#224).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // a fresh repository and logger for every test
public sealed class MembershipCancelledSubscriberTests
{
    private static readonly MembershipCancelled Cancelled = new("member-1", new DateOnly(2027, 1, 31));

    private static readonly string[] CorrelatedLine = ["Notification to member member-1: Dit medlemskab er opsagt. Din sidste træningsdag er 31.01.2027. (correlation ID corr-1)"];

    private readonly InMemoryNotificationRepository _repository = new();
    private readonly CapturingLogger<MembershipCancelledSubscriber> _logger = new();

    [Test]
    public async Task HandleAsync_TheContractExample_StoresANotification()
    {
        // Arrange
        MembershipCancelled example = EventJson.Deserialize<MembershipCancelled>(Encoding.UTF8.GetBytes(EventSchemas.Example("membership-cancelled")));

        // Act
        await Subscriber().HandleAsync(example, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_repository.Stored.Select(notification => notification.MemberId), Is.EqualTo(new[] { example.MemberId }));
    }

    [Test]
    public async Task HandleAsync_MembershipCancelled_TextNamesTheLastTrainingDay()
    {
        // Act
        await Subscriber().HandleAsync(Cancelled, CancellationToken.None).ConfigureAwait(false);

        // Assert: the day as dd.MM.yyyy
        Assert.That(_repository.Stored.Single().Text, Is.EqualTo("Dit medlemskab er opsagt. Din sidste træningsdag er 31.01.2027."));
    }

    [Test]
    public async Task HandleAsync_MembershipCancelled_StoresTheMemberTheKindAndTheTime()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 11, 30, 9, 15, 0, TimeSpan.Zero);

        // Act
        await new MembershipCancelledSubscriber(_repository, new FixedTime(now), _logger).HandleAsync(Cancelled, CancellationToken.None).ConfigureAwait(false);

        // Assert: the key is the member; a membership is cancelled once (contracts/events/README.md)
        Notification stored = _repository.Stored.Single();
        Assert.That((stored.Id, stored.MemberId, stored.Kind, stored.OccurredAt), Is.EqualTo(("membership-cancelled:member-1", "member-1", "MembershipCancelled", now)));
    }

    [Test]
    public async Task HandleAsync_SameEventTwice_StoresOneNotification()
    {
        // Arrange
        MembershipCancelledSubscriber subscriber = Subscriber();
        await subscriber.HandleAsync(Cancelled, CancellationToken.None).ConfigureAwait(false);

        // Act
        await subscriber.HandleAsync(Cancelled, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That((_repository.Stored.Count, _logger.NotificationLines.Count()), Is.EqualTo((1, 1)));
    }

    [Test]
    public async Task HandleAsync_InsideACorrelationId_LogsOneLineWithTheMemberTheTextAndTheId()
    {
        // Act
        using (CorrelationContext.Begin(NullLogger.Instance, "corr-1"))
        {
            await Subscriber().HandleAsync(Cancelled, CancellationToken.None).ConfigureAwait(false);
        }

        // Assert
        Assert.That(_logger.NotificationLines, Is.EqualTo(CorrelatedLine));
    }

    private MembershipCancelledSubscriber Subscriber()
    {
        return new MembershipCancelledSubscriber(_repository, TimeProvider.System, _logger);
    }
}
