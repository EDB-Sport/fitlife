using FitLife.Contracts.Testing;
using FitLife.Messaging.Events;
using MembershipService.Application;
using MembershipService.Domain;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace MembershipService.Tests;

/// <summary>
/// Pausing a membership and ending the pause early (UC6, #248): the handlers find the membership through the token's
/// account, call the root with today's UTC date and save only a change.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test
public sealed class PauseHandlerTests
{
    private const string AccountId = "account-1";
    private static readonly DateOnly Today = new(2026, 11, 24);

    private readonly Mock<IMemberRepository> _members = new();
    private readonly Mock<IMembershipRepository> _memberships = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 24, 23, 30, 0, TimeSpan.Zero));
    private readonly Member _member = Member.Join(AccountId);
    private readonly Membership _membership;
    private readonly SavedEvents _saved = new();

    public PauseHandlerTests()
    {
        _membership = Membership.Start(_member.Id, Today);
        _membership.MarkPaid();
        _members.Setup(members => members.FindByAccountIdAsync(AccountId, It.IsAny<CancellationToken>())).ReturnsAsync(_member);
        _memberships.Setup(memberships => memberships.FindByMemberIdAsync(_member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_membership);
        _saved.Record(_memberships);
    }

    [Test]
    public async Task HandleAsync_WhenPaused_SavesTheMembershipOnce()
    {
        // Arrange
        var handler = new PauseMembershipHandler(_members.Object, _memberships.Object, _clock);

        // Act
        MembershipCommandResult<PauseResult> result = await handler.HandleAsync(
            new PauseMembershipCommand(AccountId, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)), CancellationToken.None);

        // Assert
        Assert.That(result.Result, Is.EqualTo(PauseResult.Paused));
        Assert.That(result.Membership?.PausedFrom, Is.EqualTo(new DateOnly(2026, 12, 1)));
        _memberships.Verify(memberships => memberships.SaveAsync(_membership, It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task HandleAsync_WhenPaused_SavesMembershipPausedWithThePause()
    {
        // Arrange: #251, #1032: the event is saved in the same save as the pause, and the job publishes it
        var handler = new PauseMembershipHandler(_members.Object, _memberships.Object, _clock);

        // Act
        await handler.HandleAsync(new PauseMembershipCommand(AccountId, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)), CancellationToken.None);

        // Assert
        Assert.That(_saved.Events, Is.EqualTo(new object[] { new MembershipPaused(_member.Id.ToString(), new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)) }));
    }

    [Test]
    public async Task HandleAsync_WhenPaused_SavesAnEventThatMatchesTheSchema()
    {
        // Arrange
        var handler = new PauseMembershipHandler(_members.Object, _memberships.Object, _clock);
        await handler.HandleAsync(new PauseMembershipCommand(AccountId, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)), CancellationToken.None);
        PendingEvent saved = _saved.Pending.Single();

        // Act
        IReadOnlyList<string> errors = EventSchemas.Validate(saved.RoutingKey, saved.Body);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(saved.RoutingKey, Is.EqualTo(MembershipPaused.RoutingKey));
            Assert.That(errors, Is.Empty);
        });
    }

    [Test]
    public async Task HandleAsync_WhenThePauseIsRejected_SavesNoEvent()
    {
        // Arrange
        var handler = new PauseMembershipHandler(_members.Object, _memberships.Object, _clock);

        // Act
        await handler.HandleAsync(new PauseMembershipCommand(AccountId, Today.AddDays(-1), new DateOnly(2026, 12, 31)), CancellationToken.None);

        // Assert
        Assert.That(_saved.Events, Is.Empty);
    }

    [Test]
    public async Task HandleAsync_WhenThePauseIsRejected_SavesNothing()
    {
        // Arrange
        var handler = new PauseMembershipHandler(_members.Object, _memberships.Object, _clock);

        // Act
        MembershipCommandResult<PauseResult> result = await handler.HandleAsync(
            new PauseMembershipCommand(AccountId, Today.AddDays(-1), new DateOnly(2026, 12, 31)), CancellationToken.None);

        // Assert
        Assert.That(result.Result, Is.EqualTo(PauseResult.PauseStartsInThePast));
        SavedEvents.VerifyNothingSaved(_memberships);
    }

    [Test]
    public async Task HandleAsync_TodayIsTheDanishDate_APauseFromTheDanishDateIsAccepted()
    {
        // Arrange: 23:30 UTC on 24 Nov is 00:30 on 25 Nov in Denmark, and "today" is the Danish date (#1295)
        var handler = new PauseMembershipHandler(_members.Object, _memberships.Object, _clock);

        // Act
        MembershipCommandResult<PauseResult> result = await handler.HandleAsync(
            new PauseMembershipCommand(AccountId, new DateOnly(2026, 11, 25), new DateOnly(2026, 12, 31)), CancellationToken.None);

        // Assert
        Assert.That(result.Result, Is.EqualTo(PauseResult.Paused));
    }

    [Test]
    public async Task HandleAsync_TodayIsTheDanishDate_APauseFromTheUtcDateStartsInThePast()
    {
        // Arrange: at 00:30 on 25 Nov in Denmark, 24 Nov, still the UTC date, is yesterday (#1295)
        var handler = new PauseMembershipHandler(_members.Object, _memberships.Object, _clock);

        // Act
        MembershipCommandResult<PauseResult> result = await handler.HandleAsync(
            new PauseMembershipCommand(AccountId, Today, new DateOnly(2026, 12, 31)), CancellationToken.None);

        // Assert
        Assert.That(result.Result, Is.EqualTo(PauseResult.PauseStartsInThePast));
    }

    [Test]
    public async Task HandleAsync_WhenTheAccountHasNotJoined_IsNotAMember()
    {
        // Arrange
        var handler = new PauseMembershipHandler(_members.Object, _memberships.Object, _clock);

        // Act
        MembershipCommandResult<PauseResult> result = await handler.HandleAsync(
            new PauseMembershipCommand("another-account", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)), CancellationToken.None);

        // Assert
        Assert.That(result.IsMember, Is.False);
        SavedEvents.VerifyNothingSaved(_memberships);
    }

    [Test]
    public async Task EndPause_WhenThePauseIsEnded_SavesTheMembershipOnce()
    {
        // Arrange
        _membership.Pause(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), Today);
        var handler = new EndPauseHandler(_members.Object, _memberships.Object, _clock);

        // Act
        MembershipCommandResult<EndPauseResult> result = await handler.HandleAsync(new EndPauseCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.That(result.Result, Is.EqualTo(EndPauseResult.PauseEnded));
        _memberships.Verify(memberships => memberships.SaveAsync(_membership, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task EndPause_WithNoPause_SavesNothing()
    {
        // Arrange
        var handler = new EndPauseHandler(_members.Object, _memberships.Object, _clock);

        // Act
        MembershipCommandResult<EndPauseResult> result = await handler.HandleAsync(new EndPauseCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.That(result.Result, Is.EqualTo(EndPauseResult.NoPauseToEnd));
        _memberships.Verify(memberships => memberships.SaveAsync(It.IsAny<Membership>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task EndPause_WhenTheAccountHasNotJoined_IsNotAMember()
    {
        // Arrange
        var handler = new EndPauseHandler(_members.Object, _memberships.Object, _clock);

        // Act
        MembershipCommandResult<EndPauseResult> result = await handler.HandleAsync(new EndPauseCommand("another-account"), CancellationToken.None);

        // Assert
        Assert.That(result.IsMember, Is.False);
    }
}
