using System.Text;
using BookingService.Application;
using FitLife.Contracts.Testing;
using FitLife.Messaging;
using FitLife.Messaging.Events;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BookingService.Tests.Application;

/// <summary>
/// A cancelled membership keeps the right to book until it ends (#913), so Medlemskab opsagt frees nothing at once: Booking keeps
/// the member's last training day. Freeing the seats after it, once it has passed, is <see cref="EndCancelledMembershipsHandlerTests"/>.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test, so no call counts carry over
public sealed class MembershipCancelledSubscriberTests
{
    private static readonly DateOnly LastTrainingDay = new(2026, 12, 7);
    private static readonly DateTimeOffset CancelledAt = new(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);

    private readonly Mock<ICancelledMembershipRepository> _cancelledMemberships = new();
    private readonly Guid _memberId = Guid.NewGuid();

    [Test]
    public async Task HandleAsync_ForACancelledMembership_KeepsTheLastTrainingDay()
    {
        // Act
        await Subscriber().HandleAsync(new MembershipCancelled(_memberId.ToString(), LastTrainingDay, CancelledAt), CancellationToken.None).ConfigureAwait(false);

        // Assert: with when it was cancelled, so a withdrawal after it wins whichever arrives first (#1290)
        _cancelledMemberships.Verify(repository => repository.SaveAsync(new CancelledMembership(_memberId, LastTrainingDay, CancelledAt), It.IsAny<CancellationToken>()), Times.Once);
        _cancelledMemberships.VerifyNoOtherCalls();
    }

    [Test]
    public async Task HandleAsync_TheSchemaExample_IsReadAndKeepsNothing()
    {
        // Arrange: the example's memberId is not one of Membership's ids (a Guid), so no seat can be the member's
        MembershipCancelled example = EventJson.Deserialize<MembershipCancelled>(Encoding.UTF8.GetBytes(EventSchemas.Example("membership-cancelled")));

        // Act
        await Subscriber().HandleAsync(example, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(example.LastTrainingDay, Is.EqualTo(new DateOnly(2027, 1, 31)));
        _cancelledMemberships.VerifyNoOtherCalls();
    }

    private MembershipCancelledSubscriber Subscriber()
    {
        return new MembershipCancelledSubscriber(_cancelledMemberships.Object, NullLogger<MembershipCancelledSubscriber>.Instance);
    }
}
