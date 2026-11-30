using System.Text;
using FitLife.Contracts.Testing;
using FitLife.Correlation;
using FitLife.Messaging;
using FitLife.Messaging.Events;
using Microsoft.Extensions.Logging.Abstractions;
using NotificationService.Models;
using NotificationService.Subscribers;

namespace NotificationService.Tests;

/// <summary>Notification tells a member that the membership is paused, and for which period (#224).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // a fresh repository and logger for every test
public sealed class MembershipPausedSubscriberTests
{
    private static readonly MembershipPaused December = new("member-1", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));

    private static readonly string[] CorrelatedLine = ["Notification to member member-1: Dit medlemskab er sat på pause fra 01.12.2026 til 31.12.2026. (correlation ID corr-1)"];

    private readonly InMemoryNotificationRepository _repository = new();
    private readonly CapturingLogger<MembershipPausedSubscriber> _logger = new();

    [Test]
    public async Task HandleAsync_TheContractExample_StoresANotification()
    {
        // Arrange
        MembershipPaused example = EventJson.Deserialize<MembershipPaused>(Encoding.UTF8.GetBytes(EventSchemas.Example("membership-paused")));

        // Act
        await Subscriber().HandleAsync(example, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_repository.Stored.Select(notification => notification.MemberId), Is.EqualTo(new[] { example.MemberId }));
    }

    [Test]
    public async Task HandleAsync_MembershipPaused_TextNamesThePeriod()
    {
        // Act
        await Subscriber().HandleAsync(December, CancellationToken.None).ConfigureAwait(false);

        // Assert: both days, as dd.MM.yyyy
        Assert.That(_repository.Stored.Single().Text, Is.EqualTo("Dit medlemskab er sat på pause fra 01.12.2026 til 31.12.2026."));
    }

    [Test]
    public async Task HandleAsync_MembershipPaused_StoresTheMemberTheKindAndTheTime()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 11, 30, 9, 15, 0, TimeSpan.Zero);

        // Act
        await new MembershipPausedSubscriber(_repository, new FixedTime(now), _logger).HandleAsync(December, CancellationToken.None).ConfigureAwait(false);

        // Assert: the key is the member and the pause's first day (contracts/events/README.md)
        Notification stored = _repository.Stored.Single();
        Assert.That((stored.Id, stored.MemberId, stored.Kind, stored.OccurredAt), Is.EqualTo(("membership-paused:member-1:2026-12-01", "member-1", "MembershipPaused", now)));
    }

    [Test]
    public async Task HandleAsync_SameEventTwice_StoresOneNotification()
    {
        // Arrange
        MembershipPausedSubscriber subscriber = Subscriber();
        await subscriber.HandleAsync(December, CancellationToken.None).ConfigureAwait(false);

        // Act
        await subscriber.HandleAsync(December, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That((_repository.Stored.Count, _logger.NotificationLines.Count()), Is.EqualTo((1, 1)));
    }

    [Test]
    public async Task HandleAsync_ALaterPause_StoresANewNotification()
    {
        // Arrange
        MembershipPausedSubscriber subscriber = Subscriber();
        await subscriber.HandleAsync(December, CancellationToken.None).ConfigureAwait(false);

        // Act: a pause that starts on another day is a new event
        await subscriber.HandleAsync(new MembershipPaused("member-1", new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 31)), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_repository.Stored, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task HandleAsync_InsideACorrelationId_LogsOneLineWithTheMemberTheTextAndTheId()
    {
        // Act
        using (CorrelationContext.Begin(NullLogger.Instance, "corr-1"))
        {
            await Subscriber().HandleAsync(December, CancellationToken.None).ConfigureAwait(false);
        }

        // Assert
        Assert.That(_logger.NotificationLines, Is.EqualTo(CorrelatedLine));
    }

    private MembershipPausedSubscriber Subscriber()
    {
        return new MembershipPausedSubscriber(_repository, TimeProvider.System, _logger);
    }
}
