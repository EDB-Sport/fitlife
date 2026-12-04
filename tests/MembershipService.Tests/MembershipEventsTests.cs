using FitLife.Messaging.Events;
using MembershipService.Application;
using MembershipService.Domain;

namespace MembershipService.Tests;

/// <summary>
/// Membership's four integration events as the pending events saved with the membership, and back (#1032): the job publishes
/// each as the record it was saved as, with the pending event's id as the message id.
/// </summary>
public sealed class MembershipEventsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static IEnumerable<object> EveryEvent()
    {
        yield return new MembershipPaused("member-1", new DateOnly(2026, 12, 7), new DateOnly(2027, 1, 6));
        yield return new MembershipCancelled("member-1", new DateOnly(2026, 12, 31), Now);
        yield return new MembershipCancellationWithdrawn("member-1", new DateOnly(2026, 12, 31), Now);
        yield return new PaymentFailed("member-1", Now);
        yield return new PaymentDeadlinePassed("member-1", new DateOnly(2026, 12, 1), Now);
    }

    [TestCaseSource(nameof(EveryEvent))]
    public async Task PublishAsync_APendingEvent_PublishesTheEventItWasSavedFromWithItsIdAsTheMessageId(object integrationEvent)
    {
        // Arrange
        PendingEvent pendingEvent = PendingOf(integrationEvent);
        var rabbitMq = new RecordingEventPublisher();

        // Act
        await MembershipEvents.PublishAsync(rabbitMq, pendingEvent, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(rabbitMq.Published, Is.EqualTo(new[] { integrationEvent }));
            Assert.That(rabbitMq.MessageIds, Is.EqualTo(new[] { pendingEvent.Id }));
        });
    }

    [Test]
    public void PublishAsync_ARoutingKeyThatIsNoneOfMembershipsEvents_Throws()
    {
        // Arrange
        var pendingEvent = new PendingEvent(Guid.NewGuid(), "reservation-made", "{}", CorrelationId: null);

        // Act & Assert
        Assert.That(
            () => MembershipEvents.PublishAsync(new RecordingEventPublisher(), pendingEvent, CancellationToken.None),
            Throws.InvalidOperationException);
    }

    [Test]
    public void Pending_TwoEvents_GetTheirOwnIds()
    {
        // Act
        PendingEvent first = MembershipEvents.Pending(new PaymentFailed("member-1", Now));
        PendingEvent second = MembershipEvents.Pending(new PaymentFailed("member-1", Now));

        // Assert
        Assert.That(first.Id, Is.Not.EqualTo(second.Id));
    }

    private static PendingEvent PendingOf(object integrationEvent)
    {
        return integrationEvent switch
        {
            MembershipPaused paused => MembershipEvents.Pending(paused),
            MembershipCancelled cancelled => MembershipEvents.Pending(cancelled),
            MembershipCancellationWithdrawn withdrawn => MembershipEvents.Pending(withdrawn),
            PaymentFailed failed => MembershipEvents.Pending(failed),
            PaymentDeadlinePassed passed => MembershipEvents.Pending(passed),
            _ => throw new ArgumentException($"{integrationEvent.GetType().Name} is none of Membership's events.", nameof(integrationEvent)),
        };
    }
}
