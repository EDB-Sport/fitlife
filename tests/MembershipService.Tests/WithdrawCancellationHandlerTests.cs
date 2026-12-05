using FitLife.Contracts.Testing;
using FitLife.Messaging.Events;
using MembershipService.Application;
using MembershipService.Domain;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace MembershipService.Tests;

/// <summary>
/// Opsigelse trukket tilbage (#1289): the handler finds the membership through the token's account, calls the root with
/// today's UTC date and saves only a change, with <see cref="MembershipCancellationWithdrawn"/> in the same save (#1032).
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // fresh mocks for every test
public sealed class WithdrawCancellationHandlerTests
{
    private const string AccountId = "account-1";
    private static readonly DateOnly Joined = new(2026, 11, 2);
    private static readonly DateOnly CancelledOn = new(2026, 11, 24);

    private readonly Mock<IMemberRepository> _members = new();
    private readonly Mock<IMembershipRepository> _memberships = new();
    // Late on the last training day, 31 Dec, in Denmark: 23:30 Danish winter time is 22:30 UTC (#1295)
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero));
    private readonly Member _member = Member.Join(AccountId);
    private readonly Membership _membership;
    private readonly SavedEvents _saved = new();

    public WithdrawCancellationHandlerTests()
    {
        _membership = Membership.Start(_member.Id, Joined);
        _membership.MarkPaid();
        _members.Setup(members => members.FindByAccountIdAsync(AccountId, It.IsAny<CancellationToken>())).ReturnsAsync(_member);
        _memberships.Setup(memberships => memberships.FindByMemberIdAsync(_member.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_membership);
        _saved.Record(_memberships);
    }

    [Test]
    public async Task HandleAsync_OnTheLastTrainingDay_SavesTheWithdrawalWithMembershipCancellationWithdrawn()
    {
        // Arrange: 23:30 UTC on 31 Dec is already 1 Jan in Denmark, but "today" is the UTC date, the last training day
        _membership.Cancel(CancelledOn);
        var handler = new WithdrawCancellationHandler(_members.Object, _memberships.Object, _clock);

        // Act
        MembershipCommandResult<WithdrawCancellationResult> result = await handler.HandleAsync(new WithdrawCancellationCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.Result, Is.EqualTo(WithdrawCancellationResult.CancellationWithdrawn));
            Assert.That(result.Membership?.LastTrainingDay, Is.Null);
            Assert.That(_saved.Events, Is.EqualTo(new object[] { new MembershipCancellationWithdrawn(_member.Id.ToString(), new DateOnly(2026, 12, 31), _clock.GetUtcNow()) }));
        });
        _memberships.Verify(memberships => memberships.SaveAsync(_membership, It.IsAny<IReadOnlyList<PendingEvent>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task HandleAsync_WhenWithdrawn_SavesAnEventThatMatchesTheSchema()
    {
        // Arrange
        _membership.Cancel(CancelledOn);
        var handler = new WithdrawCancellationHandler(_members.Object, _memberships.Object, _clock);
        await handler.HandleAsync(new WithdrawCancellationCommand(AccountId), CancellationToken.None);
        PendingEvent saved = _saved.Pending.Single();

        // Act
        IReadOnlyList<string> errors = EventSchemas.Validate(saved.RoutingKey, saved.Body);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(saved.RoutingKey, Is.EqualTo(MembershipCancellationWithdrawn.RoutingKey));
            Assert.That(errors, Is.Empty);
        });
    }

    [Test]
    public async Task HandleAsync_WithoutACancellation_SavesNothing()
    {
        // Arrange
        var handler = new WithdrawCancellationHandler(_members.Object, _memberships.Object, _clock);

        // Act
        MembershipCommandResult<WithdrawCancellationResult> result = await handler.HandleAsync(new WithdrawCancellationCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.That(result.Result, Is.EqualTo(WithdrawCancellationResult.NoCancellationToWithdraw));
        SavedEvents.VerifyNothingSaved(_memberships);
    }

    [Test]
    public async Task HandleAsync_AfterTheLastTrainingDay_SavesNothing()
    {
        // Arrange: cancelled in October, so the last training day was 30 Nov
        _membership.Cancel(new DateOnly(2026, 10, 15));
        var handler = new WithdrawCancellationHandler(_members.Object, _memberships.Object, _clock);

        // Act
        MembershipCommandResult<WithdrawCancellationResult> result = await handler.HandleAsync(new WithdrawCancellationCommand(AccountId), CancellationToken.None);

        // Assert
        Assert.That(result.Result, Is.EqualTo(WithdrawCancellationResult.LastTrainingDayPassed));
        SavedEvents.VerifyNothingSaved(_memberships);
    }

    [Test]
    public async Task HandleAsync_WhenTheAccountHasNotJoined_IsNotAMember()
    {
        // Arrange
        var handler = new WithdrawCancellationHandler(_members.Object, _memberships.Object, _clock);

        // Act
        MembershipCommandResult<WithdrawCancellationResult> result = await handler.HandleAsync(new WithdrawCancellationCommand("another-account"), CancellationToken.None);

        // Assert
        Assert.That(result.IsMember, Is.False);
        SavedEvents.VerifyNothingSaved(_memberships);
    }
}
