using NotificationService.Application;
using NotificationService.Clients;
using NotificationService.Models;

namespace NotificationService.Tests.Application;

/// <summary>
/// <c>GET /notifications/mine</c> (#1028): the member behind the token's account gets their own notifications, newest
/// first. Membership says who the account is; an account that isn't a member gets nothing.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class GetMyNotificationsQueryHandlerTests
{
    private const string BearerToken = "the-members-own-token";
    private static readonly Guid AccountId = Guid.Parse("3f2b8c1d-4e5a-4b6c-8d7e-9f0a1b2c3d4e");
    private static readonly Guid MemberId = Guid.Parse("7d0f6c1a-2b3c-4d5e-8f90-a1b2c3d4e5f6");
    private static readonly string[] ExpectedIds = ["newer", "older"];

    [Test]
    public async Task Handle_TheMemberNotifications_ReturnsThemNewestFirst()
    {
        // Arrange: two to the member, the older stored first, and one to someone else
        var repository = new InMemoryNotificationRepository();
        var older = new Notification("older", MemberId.ToString(), "ReservationMade", "Din booking er bekræftet.", new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero));
        var newer = new Notification("newer", MemberId.ToString(), "MembershipPaused", "Dit medlemskab er sat på pause.", new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.Zero));
        var someoneElses = new Notification("other", Guid.NewGuid().ToString(), "ReservationMade", "Ikke din.", new DateTimeOffset(2026, 12, 3, 8, 0, 0, TimeSpan.Zero));
        await repository.TryAddAsync(older, CancellationToken.None).ConfigureAwait(false);
        await repository.TryAddAsync(newer, CancellationToken.None).ConfigureAwait(false);
        await repository.TryAddAsync(someoneElses, CancellationToken.None).ConfigureAwait(false);
        var handler = new GetMyNotificationsQueryHandler(new RecordingMembershipClient(MembershipLookup.Found(MemberId)), repository);

        // Act
        MyNotifications answer = await handler.Handle(new GetMyNotificationsQuery(AccountId, BearerToken), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer.IsMembershipUnavailable, Is.False);
            Assert.That(answer.Notifications.Select(notification => notification.Id), Is.EqualTo(ExpectedIds));
        });
    }

    [Test]
    public async Task Handle_AsksMembershipForTheAccountsMemberAndPassesTheTokenOn()
    {
        // Arrange: the account id and the bearer token are the member's own
        var membership = new RecordingMembershipClient(MembershipLookup.Found(MemberId));
        var handler = new GetMyNotificationsQueryHandler(membership, new InMemoryNotificationRepository());

        // Act
        await handler.Handle(new GetMyNotificationsQuery(AccountId, BearerToken), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That((membership.AskedAccountId, membership.AskedBearerToken), Is.EqualTo((AccountId, BearerToken)));
    }

    [Test]
    public async Task Handle_AnAccountThatIsNotAMember_ReturnsAnEmptyList()
    {
        // Arrange: Membership answers 404 for the account, but another member has notifications stored
        var repository = new InMemoryNotificationRepository();
        await repository.TryAddAsync(
            new Notification("someone-elses", MemberId.ToString(), "ReservationMade", "Ikke din.", new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero)),
            CancellationToken.None).ConfigureAwait(false);
        var handler = new GetMyNotificationsQueryHandler(new RecordingMembershipClient(MembershipLookup.NotAMember), repository);

        // Act
        MyNotifications answer = await handler.Handle(new GetMyNotificationsQuery(AccountId, BearerToken), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer.IsMembershipUnavailable, Is.False);
            Assert.That(answer.Notifications, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenMembershipIsUnavailable_SaysSoAndReturnsNoNotifications()
    {
        // Arrange
        var handler = new GetMyNotificationsQueryHandler(new RecordingMembershipClient(MembershipLookup.Unavailable), new InMemoryNotificationRepository());

        // Act
        MyNotifications answer = await handler.Handle(new GetMyNotificationsQuery(AccountId, BearerToken), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer.IsMembershipUnavailable, Is.True);
            Assert.That(answer.Notifications, Is.Empty);
        });
    }

    /// <summary>Membership in front of the handler: answers one lookup and remembers what it was asked.</summary>
    private sealed class RecordingMembershipClient(MembershipLookup answer) : IMembershipClient
    {
        public Guid? AskedAccountId { get; private set; }

        public string? AskedBearerToken { get; private set; }

        public Task<MembershipLookup> FindMemberAsync(Guid accountId, string bearerToken, CancellationToken cancellationToken)
        {
            AskedAccountId = accountId;
            AskedBearerToken = bearerToken;
            return Task.FromResult(answer);
        }
    }
}
