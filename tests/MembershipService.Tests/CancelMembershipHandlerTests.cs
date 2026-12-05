using FitLife.Contracts.Testing;
using FitLife.Messaging.Events;
using MembershipService.Application;
using MembershipService.Domain;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace MembershipService.Tests;

/// <summary>
/// Cancelling a membership (UC8, #249): the handler finds the membership through the token's account, calls the root with
/// today's Danish date (#1295) and saves only a change, with <see cref="MembershipCancelled"/> in the same save (#649, #1032).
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
    private readonly SavedEvents _saved = new();

    public CancelMembershipHandlerTests()
    {
        _membership = Membership.Start(_member.Id, Today);
        _membership.MarkPaid();
        _members.Setup(members => members.FindByAccountIdAsync(AccountId, It.IsAny<CancellationToken>())).ReturnsAsync(_member);
        _memberships.Setup(memberships => memberships.FindByMemberIdAsync(_member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_membership);
        _saved.Record(_memberships);
    }

    [Test]
    public async Task HandleAsync_WhenCancelled_SavesTheMembershipOnce()
    {
        // Arrange: 23:30 UTC on 30 Nov is 00:30 on 1 Dec in Denmark, and "today" is the Danish date (#1295)
        var handler = new CancelMembershipHandler(_members.Object, _memberships.Object, _clock);

        // Act
        MembershipCommandResult<CancelResult> result = await handler.HandleAsync(new CancelMembershipCommand(AccountId), CancellationToken.None);

        // Assert: cancelled on 1 Dec, so the notice runs through January
        Assert.That(result.Result, Is.EqualTo(CancelResult.Cancelled));
        Assert.That(result.Membership?.LastTrainingDay, Is.EqualTo(new DateOnly(2027, 1, 31)));
        _memberships.Verify(memberships => memberships.SaveAsync(_membership, It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task HandleAsync_JustBeforeDanishMidnight_CancelsOnThatDay()
    {
        // Arrange: 22:59 UTC on 30 Nov is 23:59 on 30 Nov in Denmark (#1295)
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 30, 22, 59, 0, TimeSpan.Zero));
        var handler = new CancelMembershipHandler(_members.Object, _memberships.Object, clock);

        // Act
        MembershipCommandResult<CancelResult> result = await handler.HandleAsync(new CancelMembershipCommand(AccountId), CancellationToken.None);

        // Assert: cancelled on 30 Nov, so the notice runs through December
        Assert.That(result.Membership?.LastTrainingDay, Is.EqualTo(new DateOnly(2026, 12, 31)));
    }

    [Test]
    public async Task HandleAsync_WhenAlreadyCancelled_SavesNothing()
    {
        // Arrange
        _membership.Cancel(Today);
        var handler = new CancelMembershipHandler(_members.Object, _memberships.Object, _clock);

        // Act
        MembershipCommandResult<CancelResult> result = await handler.HandleAsync(new CancelMembershipCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.That(result.Result, Is.EqualTo(CancelResult.MembershipAlreadyCancelled));
        SavedEvents.VerifyNothingSaved(_memberships);
    }

    [Test]
    public async Task HandleAsync_WhenTheAccountHasNotJoined_IsNotAMember()
    {
        // Arrange
        var handler = new CancelMembershipHandler(_members.Object, _memberships.Object, _clock);

        // Act
        MembershipCommandResult<CancelResult> result = await handler.HandleAsync(new CancelMembershipCommand("another-account"), CancellationToken.None);

        // Assert
        Assert.That(result.IsMember, Is.False);
        SavedEvents.VerifyNothingSaved(_memberships);
    }

    [Test]
    public async Task HandleAsync_WhenCancelled_SavesMembershipCancelledWithTheCancellation()
    {
        // Arrange: #649, #1032: saved in the same save as the cancellation, with its last training day and when (#1289); the job publishes it
        var handler = new CancelMembershipHandler(_members.Object, _memberships.Object, _clock);

        // Act
        await handler.HandleAsync(new CancelMembershipCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.That(_saved.Events, Is.EqualTo(new object[] { new MembershipCancelled(_member.Id.ToString(), new DateOnly(2027, 1, 31), _clock.GetUtcNow()) }));
    }

    [Test]
    public async Task HandleAsync_WhenCancelled_SavesAnEventThatMatchesTheSchema()
    {
        // Arrange
        var handler = new CancelMembershipHandler(_members.Object, _memberships.Object, _clock);
        await handler.HandleAsync(new CancelMembershipCommand(AccountId), CancellationToken.None);
        PendingEvent saved = _saved.Pending.Single();

        // Act
        IReadOnlyList<string> errors = EventSchemas.Validate(saved.RoutingKey, saved.Body);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(saved.RoutingKey, Is.EqualTo(MembershipCancelled.RoutingKey));
            Assert.That(errors, Is.Empty);
        });
    }

    [Test]
    public async Task HandleAsync_WhenAlreadyCancelled_SavesNoEvent()
    {
        // Arrange
        _membership.Cancel(Today);
        var handler = new CancelMembershipHandler(_members.Object, _memberships.Object, _clock);

        // Act
        await handler.HandleAsync(new CancelMembershipCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.That(_saved.Events, Is.Empty);
    }

    [Test]
    public async Task HandleAsync_WhenTheAccountHasNotJoined_SavesNoEvent()
    {
        // Arrange
        var handler = new CancelMembershipHandler(_members.Object, _memberships.Object, _clock);

        // Act
        await handler.HandleAsync(new CancelMembershipCommand("another-account"), CancellationToken.None);

        // Assert
        Assert.That(_saved.Events, Is.Empty);
    }
}
