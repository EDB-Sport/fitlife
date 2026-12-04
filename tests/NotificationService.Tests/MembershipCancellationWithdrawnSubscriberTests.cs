using System.Text;
using FitLife.Contracts.Testing;
using FitLife.Correlation;
using FitLife.Messaging;
using FitLife.Messaging.Events;
using Microsoft.Extensions.Logging.Abstractions;
using NotificationService.Models;
using NotificationService.Subscribers;

namespace NotificationService.Tests;

/// <summary>Notification tells a member that the cancellation is taken back and the membership continues (#1291).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // a fresh repository and logger for every test
public sealed class MembershipCancellationWithdrawnSubscriberTests
{
    private static readonly MembershipCancellationWithdrawn Withdrawn = new("member-1", new DateOnly(2027, 1, 31), new DateTimeOffset(2026, 12, 4, 10, 15, 0, TimeSpan.Zero));

    // The member cancels again and takes it back again in the same month (#1289): the same last training day
    private static readonly MembershipCancellationWithdrawn WithdrawnAgain = new("member-1", new DateOnly(2027, 1, 31), new DateTimeOffset(2026, 12, 20, 15, 0, 0, TimeSpan.Zero));

    private static readonly string[] CorrelatedLine = ["Notification to member member-1: Din opsigelse er trukket tilbage. Dit medlemskab fortsætter. (correlation ID corr-1)"];

    private static readonly string[] TwoWithdrawalIds = ["membership-cancellation-withdrawn:member-1:2026-12-04T10:15:00Z", "membership-cancellation-withdrawn:member-1:2026-12-20T15:00:00Z"];

    private readonly InMemoryNotificationRepository _repository = new();
    private readonly CapturingLogger<MembershipCancellationWithdrawnSubscriber> _logger = new();

    [Test]
    public async Task HandleAsync_TheContractExample_StoresANotification()
    {
        // Arrange
        MembershipCancellationWithdrawn example = EventJson.Deserialize<MembershipCancellationWithdrawn>(Encoding.UTF8.GetBytes(EventSchemas.Example("membership-cancellation-withdrawn")));

        // Act
        await Subscriber().HandleAsync(example, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_repository.Stored.Select(notification => notification.MemberId), Is.EqualTo(new[] { example.MemberId }));
    }

    [Test]
    public async Task HandleAsync_MembershipCancellationWithdrawn_TextSaysTheMembershipContinues()
    {
        // Act
        await Subscriber().HandleAsync(Withdrawn, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_repository.Stored.Single().Text, Is.EqualTo("Din opsigelse er trukket tilbage. Dit medlemskab fortsætter."));
    }

    [Test]
    public async Task HandleAsync_MembershipCancellationWithdrawn_StoresTheMemberTheKindAndTheTime()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 12, 4, 10, 16, 0, TimeSpan.Zero);

        // Act
        await new MembershipCancellationWithdrawnSubscriber(_repository, new FixedTime(now), _logger).HandleAsync(Withdrawn, CancellationToken.None).ConfigureAwait(false);

        // Assert: the key is the member and when the cancellation was taken back (contracts/events/README.md)
        Notification stored = _repository.Stored.Single();
        Assert.That((stored.Id, stored.MemberId, stored.Kind, stored.OccurredAt), Is.EqualTo(("membership-cancellation-withdrawn:member-1:2026-12-04T10:15:00Z", "member-1", "MembershipCancellationWithdrawn", now)));
    }

    [Test]
    public async Task HandleAsync_SameEventTwice_StoresOneNotification()
    {
        // Arrange
        MembershipCancellationWithdrawnSubscriber subscriber = Subscriber();
        await subscriber.HandleAsync(Withdrawn, CancellationToken.None).ConfigureAwait(false);

        // Act: a redelivery of the same event, the same moment
        await subscriber.HandleAsync(new MembershipCancellationWithdrawn("member-1", new DateOnly(2027, 1, 31), new DateTimeOffset(2026, 12, 4, 10, 15, 0, TimeSpan.Zero)), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That((_repository.Stored.Count, _logger.NotificationLines.Count()), Is.EqualTo((1, 1)));
    }

    [Test]
    public async Task HandleAsync_TakenBackAgainInTheSameMonth_StoresTwoNotifications()
    {
        // Arrange: taken back, cancelled again and taken back again, with the same last training day
        MembershipCancellationWithdrawnSubscriber subscriber = Subscriber();

        // Act
        await subscriber.HandleAsync(Withdrawn, CancellationToken.None).ConfigureAwait(false);
        await subscriber.HandleAsync(WithdrawnAgain, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(_repository.Stored.Select(notification => notification.Id), Is.EquivalentTo(TwoWithdrawalIds));
    }

    [Test]
    public async Task HandleAsync_InsideACorrelationId_LogsOneLineWithTheMemberTheTextAndTheId()
    {
        // Act
        using (CorrelationContext.Begin(NullLogger.Instance, "corr-1"))
        {
            await Subscriber().HandleAsync(Withdrawn, CancellationToken.None).ConfigureAwait(false);
        }

        // Assert
        Assert.That(_logger.NotificationLines, Is.EqualTo(CorrelatedLine));
    }

    private MembershipCancellationWithdrawnSubscriber Subscriber()
    {
        return new MembershipCancellationWithdrawnSubscriber(_repository, TimeProvider.System, _logger);
    }
}
