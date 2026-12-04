using System.Text;
using BookingService.Application;
using FitLife.Contracts.Testing;
using FitLife.Messaging;
using FitLife.Messaging.Events;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BookingService.Tests.Application;

/// <summary>
/// Opsigelse trukket tilbage (#1290): the membership no longer ends, so Booking forgets the member's
/// <see cref="CancelledMembership"/> and <see cref="EndCancelledMembershipsHandler"/> frees nothing after the old last
/// training day (<see cref="EndCancelledMembershipsHandlerTests"/>). Idempotent: forgetting twice is forgetting once.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test, so no call counts carry over
public sealed class MembershipCancellationWithdrawnSubscriberTests
{
    private static readonly DateOnly LastTrainingDay = new(2026, 12, 31);
    private static readonly DateTimeOffset WithdrawnAt = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    private readonly Mock<ICancelledMembershipRepository> _cancelledMemberships = new();
    private readonly Guid _memberId = Guid.NewGuid();

    [Test]
    public async Task HandleAsync_ForAWithdrawnCancellation_WithdrawsItAtItsMoment()
    {
        // Act
        await Subscriber().HandleAsync(new MembershipCancellationWithdrawn(_memberId.ToString(), LastTrainingDay, WithdrawnAt), CancellationToken.None).ConfigureAwait(false);

        // Assert: the repository forgets a cancellation from before it and remembers the moment (#1290)
        _cancelledMemberships.Verify(repository => repository.WithdrawAsync(_memberId, WithdrawnAt, It.IsAny<CancellationToken>()), Times.Once);
        _cancelledMemberships.VerifyNoOtherCalls();
    }

    [Test]
    public async Task HandleAsync_TheWithdrawalBeforeTheCancellationArrives_KeepsNoCancellation()
    {
        // Arrange: the two events go to two queues, so the withdrawal can be handled first (#1290)
        var stored = new InMemoryCancelledMemberships();
        var cancelled = new MembershipCancelledSubscriber(stored, NullLogger<MembershipCancelledSubscriber>.Instance);
        var withdrawn = new MembershipCancellationWithdrawnSubscriber(stored, NullLogger<MembershipCancellationWithdrawnSubscriber>.Instance);

        // Act
        await withdrawn.HandleAsync(new MembershipCancellationWithdrawn(_memberId.ToString(), LastTrainingDay, WithdrawnAt), CancellationToken.None).ConfigureAwait(false);
        await cancelled.HandleAsync(new MembershipCancelled(_memberId.ToString(), LastTrainingDay, WithdrawnAt.AddMinutes(-1)), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(stored.Stored, Is.Empty);
    }

    [Test]
    public async Task HandleAsync_AnOldWithdrawalAfterANewCancellation_KeepsTheNewCancellation()
    {
        // Arrange: cancelled, taken back, cancelled again; the withdrawal is then delivered again
        var stored = new InMemoryCancelledMemberships();
        var cancelled = new MembershipCancelledSubscriber(stored, NullLogger<MembershipCancelledSubscriber>.Instance);
        var withdrawn = new MembershipCancellationWithdrawnSubscriber(stored, NullLogger<MembershipCancellationWithdrawnSubscriber>.Instance);
        var withdrawal = new MembershipCancellationWithdrawn(_memberId.ToString(), LastTrainingDay, WithdrawnAt);
        await cancelled.HandleAsync(new MembershipCancelled(_memberId.ToString(), LastTrainingDay, WithdrawnAt.AddMinutes(-1)), CancellationToken.None).ConfigureAwait(false);
        await withdrawn.HandleAsync(withdrawal, CancellationToken.None).ConfigureAwait(false);
        await cancelled.HandleAsync(new MembershipCancelled(_memberId.ToString(), LastTrainingDay, WithdrawnAt.AddMinutes(5)), CancellationToken.None).ConfigureAwait(false);

        // Act
        await withdrawn.HandleAsync(withdrawal, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(stored.Stored, Is.EqualTo(new[] { new CancelledMembership(_memberId, LastTrainingDay, WithdrawnAt.AddMinutes(5)) }));
    }

    [Test]
    public async Task HandleAsync_TheSameEventTwice_OnlyForgetsAgain()
    {
        // Arrange
        var withdrawn = new MembershipCancellationWithdrawn(_memberId.ToString(), LastTrainingDay, WithdrawnAt);

        // Act: a redelivery; withdrawing what is already gone changes nothing
        await Subscriber().HandleAsync(withdrawn, CancellationToken.None).ConfigureAwait(false);
        await Subscriber().HandleAsync(withdrawn, CancellationToken.None).ConfigureAwait(false);

        // Assert
        _cancelledMemberships.Verify(repository => repository.WithdrawAsync(_memberId, WithdrawnAt, It.IsAny<CancellationToken>()), Times.Exactly(2));
        _cancelledMemberships.VerifyNoOtherCalls();
    }

    [Test]
    public async Task HandleAsync_TheSchemaExample_IsReadAndForgetsNothing()
    {
        // Arrange: the example's memberId is not one of Membership's ids (a Guid), so Booking keeps nothing for it
        MembershipCancellationWithdrawn example = EventJson.Deserialize<MembershipCancellationWithdrawn>(
            Encoding.UTF8.GetBytes(EventSchemas.Example("membership-cancellation-withdrawn")));

        // Act
        await Subscriber().HandleAsync(example, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(example.LastTrainingDay, Is.EqualTo(new DateOnly(2027, 1, 31)));
        _cancelledMemberships.VerifyNoOtherCalls();
    }

    private MembershipCancellationWithdrawnSubscriber Subscriber()
    {
        return new MembershipCancellationWithdrawnSubscriber(_cancelledMemberships.Object, NullLogger<MembershipCancellationWithdrawnSubscriber>.Instance);
    }
}
