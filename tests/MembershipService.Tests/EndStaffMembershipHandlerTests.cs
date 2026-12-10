using FitLife.Messaging.Events;
using MembershipService.Application;
using MembershipService.Domain;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace MembershipService.Tests;

/// <summary>
/// The account's token no longer holds Træner or Admin (#1162): its Personalemedlemskab ends that day, saved with
/// <see cref="MembershipCancelled"/> so Booking frees the seats and Notification tells the member. A staff role given back
/// makes it Aktiv again (#1140).
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class EndStaffMembershipHandlerTests
{
    private const string AccountId = "former-staff";
    private static readonly DateOnly Joined = new(2026, 10, 3);
    private static readonly DateOnly Today = new(2026, 12, 2);

    private readonly Member _member = Member.Join(AccountId);
    private readonly Mock<IMemberRepository> _members = new();
    private readonly StoredMemberships _memberships = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero));

    public EndStaffMembershipHandlerTests()
    {
        _members.Setup(members => members.FindByAccountIdAsync(AccountId, It.IsAny<CancellationToken>())).ReturnsAsync(_member);
    }

    [Test]
    public async Task HandleAsync_ForAStaffMembership_EndsItTodayAndSavesMembershipCancelled()
    {
        // Arrange
        _memberships.Put(Membership.StartForStaff(_member.Id, Joined));

        // Act
        await Handler().HandleAsync(AccountId, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_memberships.Get(_member.Id).StatusOn(Today), Is.EqualTo(MembershipStatus.Ended));
            Assert.That(_memberships.Saved.Events, Is.EqualTo(new object[] { new MembershipCancelled(_member.Id.ToString(), Today.AddDays(-1), _clock.GetUtcNow()) }));
        });
    }

    [Test]
    public async Task HandleAsync_ForAStandardMembership_SavesNothing()
    {
        // Arrange
        var membership = Membership.Start(_member.Id, Joined);
        membership.MarkPaid();
        _memberships.Put(membership);

        // Act
        await Handler().HandleAsync(AccountId, CancellationToken.None);

        // Assert
        Assert.That((_memberships.Get(_member.Id).StatusOn(Today), _memberships.Saved.Events.Count), Is.EqualTo((MembershipStatus.Active, 0)));
    }

    [Test]
    public async Task HandleAsync_ForAnAccountThatHasNotJoined_SavesNothing()
    {
        // Act
        await Handler().HandleAsync("never-joined", CancellationToken.None);

        // Assert
        Assert.That(_memberships.Saved.Events, Is.Empty);
    }

    [Test]
    public async Task JoinAsStaff_AfterTheStaffMembershipEnded_MakesItActiveAgain()
    {
        // Arrange: the role was taken, then given back
        var membership = Membership.StartForStaff(_member.Id, Joined);
        membership.EndStaffMembership(Today.AddDays(-3));
        _memberships.Put(membership);
        var join = new JoinMembershipHandler(
            _members.Object, _memberships, new MembershipFee(Mock.Of<IPaymentProvider>(), Options.Create(new MembershipFeeSettings())), _clock);

        // Act
        await join.HandleAsync(new JoinMembershipCommand(AccountId, IsStaff: true), CancellationToken.None);

        // Assert
        Assert.That(_memberships.Get(_member.Id).StatusOn(Today), Is.EqualTo(MembershipStatus.Active));
    }

    private EndStaffMembershipHandler Handler()
    {
        return new EndStaffMembershipHandler(_members.Object, _memberships, _clock);
    }
}
