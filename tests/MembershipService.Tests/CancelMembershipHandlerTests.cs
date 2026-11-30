using System.Text;
using FitLife.Contracts.Testing;
using FitLife.Messaging;
using FitLife.Messaging.Events;
using MembershipService.Application;
using MembershipService.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace MembershipService.Tests;

/// <summary>
/// Cancelling a membership (UC8, #249): the handler finds the membership through the token's account, calls the root with
/// today's UTC date and saves only a change, and then publishes <see cref="MembershipCancelled"/> (#649).
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test
public sealed class CancelMembershipHandlerTests
{
    private const string AccountId = "account-1";
    private static readonly DateOnly Today = new(2026, 11, 24);

    private readonly Mock<IMemberRepository> _members = new();
    private readonly Mock<IMembershipRepository> _memberships = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 30, 23, 30, 0, TimeSpan.Zero));
    private readonly Member _member = Member.Join(AccountId);
    private readonly Membership _membership;
    private readonly RecordingEventPublisher _events = new();

    public CancelMembershipHandlerTests()
    {
        _membership = Membership.Start(_member.Id, Today);
        _membership.MarkPaid();
        _members.Setup(members => members.FindByAccountIdAsync(AccountId, It.IsAny<CancellationToken>())).ReturnsAsync(_member);
        _memberships.Setup(memberships => memberships.FindByMemberIdAsync(_member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_membership);
    }

    private MembershipEventPublisher Events()
    {
        return new MembershipEventPublisher(_events, NullLogger<MembershipEventPublisher>.Instance);
    }

    [Test]
    public async Task HandleAsync_WhenCancelled_SavesTheMembershipOnce()
    {
        // Arrange: 23:30 UTC on 30 Nov is already 1 Dec in Denmark, but "today" is the UTC date
        var handler = new CancelMembershipHandler(_members.Object, _memberships.Object, _clock, Events());

        // Act
        MembershipCommandResult<CancelResult> result = await handler.HandleAsync(new CancelMembershipCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.That(result.Result, Is.EqualTo(CancelResult.Cancelled));
        Assert.That(result.Membership?.LastTrainingDay, Is.EqualTo(new DateOnly(2026, 12, 31)));
        _memberships.Verify(memberships => memberships.SaveAsync(_membership, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task HandleAsync_WhenAlreadyCancelled_SavesNothing()
    {
        // Arrange
        _membership.Cancel(Today);
        var handler = new CancelMembershipHandler(_members.Object, _memberships.Object, _clock, Events());

        // Act
        MembershipCommandResult<CancelResult> result = await handler.HandleAsync(new CancelMembershipCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.That(result.Result, Is.EqualTo(CancelResult.MembershipAlreadyCancelled));
        _memberships.Verify(memberships => memberships.SaveAsync(It.IsAny<Membership>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task HandleAsync_WhenTheAccountHasNotJoined_IsNotAMember()
    {
        // Arrange
        var handler = new CancelMembershipHandler(_members.Object, _memberships.Object, _clock, Events());

        // Act
        MembershipCommandResult<CancelResult> result = await handler.HandleAsync(new CancelMembershipCommand("another-account"), CancellationToken.None);

        // Assert
        Assert.That(result.IsMember, Is.False);
        _memberships.Verify(memberships => memberships.SaveAsync(It.IsAny<Membership>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task HandleAsync_WhenTheCancellationIsSaved_PublishesMembershipCancelled()
    {
        // Arrange: #649, published after the save has returned, with the last training day of the saved membership
        bool savedFirst = false;
        _memberships.Setup(memberships => memberships.SaveAsync(_membership, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask)
            .Callback(() => _events.OnPublish = () => savedFirst = true);
        var handler = new CancelMembershipHandler(_members.Object, _memberships.Object, _clock, Events());

        // Act
        await handler.HandleAsync(new CancelMembershipCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_events.Published, Is.EqualTo(new object[] { new MembershipCancelled(_member.Id.ToString(), new DateOnly(2026, 12, 31)) }));
            Assert.That(savedFirst, Is.True);
        });
    }

    [Test]
    public async Task HandleAsync_WhenTheCancellationIsSaved_PublishesAnEventThatMatchesTheSchema()
    {
        // Arrange
        var handler = new CancelMembershipHandler(_members.Object, _memberships.Object, _clock, Events());
        await handler.HandleAsync(new CancelMembershipCommand(AccountId), CancellationToken.None);
        var published = (MembershipCancelled)_events.Published.Single();

        // Act
        IReadOnlyList<string> errors = EventSchemas.Validate(MembershipCancelled.RoutingKey, Encoding.UTF8.GetString(EventJson.Serialize(published)));

        // Assert
        Assert.That(errors, Is.Empty);
    }

    [Test]
    public async Task HandleAsync_WhenPublishingThrows_TheCancellationIsStillSaved()
    {
        // Arrange: RabbitMQ can't be reached; the cancellation is kept and the member gets the same answer (#192's safe default)
        _events.Failure = new InvalidOperationException("RabbitMQ is down.");
        var handler = new CancelMembershipHandler(_members.Object, _memberships.Object, _clock, Events());

        // Act
        MembershipCommandResult<CancelResult> result = await handler.HandleAsync(new CancelMembershipCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.Result, Is.EqualTo(CancelResult.Cancelled));
            Assert.That(result.Membership?.LastTrainingDay, Is.EqualTo(new DateOnly(2026, 12, 31)));
        });
        _memberships.Verify(memberships => memberships.SaveAsync(_membership, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task HandleAsync_WhenAlreadyCancelled_PublishesNothing()
    {
        // Arrange
        _membership.Cancel(Today);
        var handler = new CancelMembershipHandler(_members.Object, _memberships.Object, _clock, Events());

        // Act
        await handler.HandleAsync(new CancelMembershipCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.That(_events.Published, Is.Empty);
    }

    [Test]
    public async Task HandleAsync_WhenTheAccountHasNotJoined_PublishesNothing()
    {
        // Arrange
        var handler = new CancelMembershipHandler(_members.Object, _memberships.Object, _clock, Events());

        // Act
        await handler.HandleAsync(new CancelMembershipCommand("another-account"), CancellationToken.None);

        // Assert
        Assert.That(_events.Published, Is.Empty);
    }
}
