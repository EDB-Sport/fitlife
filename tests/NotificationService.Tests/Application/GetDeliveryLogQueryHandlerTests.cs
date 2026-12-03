using NotificationService.Application;
using NotificationService.Models;

namespace NotificationService.Tests.Application;

/// <summary>
/// <c>GET /notifications?memberId={id}</c> by role (#1278): a Træner reads only the member's Booking notifications, an
/// Admin reads them all.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class GetDeliveryLogQueryHandlerTests
{
    private const string MemberId = "7d0f6c1a-2b3c-4d5e-8f90-a1b2c3d4e5f6";
    private static readonly string[] BookingKinds = ["ReservationMade", "ReservationCancelled", "ClassSessionCancelled", "ClassSessionChanged"];
    private static readonly string[] MembershipKinds = ["MembershipPaused", "MembershipCancelled", "PaymentFailed", "PaymentDeadlinePassed"];

    [Test]
    public async Task Handle_ForATraener_ReturnsOnlyTheBookingNotifications()
    {
        // Arrange: one notification of every kind to the member
        GetDeliveryLogQueryHandler handler = await HandlerWithEveryKind().ConfigureAwait(false);

        // Act
        IReadOnlyList<Notification> listed = await handler.Handle(new GetDeliveryLogQuery(MemberId, ReaderIsAdmin: false), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(listed.Select(notification => notification.Kind), Is.EquivalentTo(BookingKinds));
    }

    [Test]
    public async Task Handle_ForAnAdmin_ReturnsEveryKind()
    {
        // Arrange
        GetDeliveryLogQueryHandler handler = await HandlerWithEveryKind().ConfigureAwait(false);

        // Act
        IReadOnlyList<Notification> listed = await handler.Handle(new GetDeliveryLogQuery(MemberId, ReaderIsAdmin: true), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(listed.Select(notification => notification.Kind), Is.EquivalentTo(BookingKinds.Concat(MembershipKinds)));
    }

    private static async Task<GetDeliveryLogQueryHandler> HandlerWithEveryKind()
    {
        var repository = new InMemoryNotificationRepository();
        foreach (string kind in BookingKinds.Concat(MembershipKinds))
        {
            var notification = new Notification(kind, MemberId, kind, "Tekst.", new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero));
            await repository.TryAddAsync(notification, CancellationToken.None).ConfigureAwait(false);
        }

        return new GetDeliveryLogQueryHandler(repository);
    }
}
