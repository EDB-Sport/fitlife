using MembershipService.Domain;

namespace MembershipService.Tests;

/// <summary>
/// The Personalemedlemskab (#1140): staff pay no membership fee and always have a membership while they hold the role,
/// also a member who had a Standard membership before they were given Træner or Admin (review on #1142).
/// </summary>
public sealed class StaffMembershipTests
{
    private static readonly DateOnly Joined = new(2026, 10, 3);
    private static readonly DateOnly Today = new(2026, 12, 2);
    private static readonly DateOnly ChargeDay = new(2027, 1, 1);
    private static readonly DateTimeOffset JoinedAt = new(2026, 10, 3, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset GivenTraenerAt = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset TokenWrittenToday = new(2026, 12, 2, 8, 0, 0, TimeSpan.Zero);

    [Test]
    public void BecomeStaff_FromAPaidStandardMembership_IsAFreeStaffMembership()
    {
        // Arrange: a paying Medlem, later given Træner
        var membership = Membership.Start(Guid.NewGuid(), Joined);
        membership.MarkPaid();

        // Act
        membership.BecomeStaff(GivenTraenerAt);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(membership.Type, Is.EqualTo(MembershipType.Staff));
            Assert.That(membership.StatusOn(Today), Is.EqualTo(MembershipStatus.Active));
            Assert.That(membership.TryStartMonthlyCharge(ChargeDay), Is.False, "staff pay no membership fee");
        });
    }

    [Test]
    public void BecomeStaff_FromBetalingMangler_OwesNothingAndMayBook()
    {
        // Arrange: a Medlem whose fee is missing, later given Admin
        var membership = Membership.Start(Guid.NewGuid(), Joined);

        // Act
        membership.BecomeStaff(GivenTraenerAt);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(membership.OwesFee, Is.False);
            Assert.That(membership.PaymentDeadline, Is.Null);
            Assert.That(membership.MayBookOn(Today), Is.True);
        });
    }

    [Test]
    public void BecomeStaff_FromAnEndedMembership_IsActiveAgain()
    {
        // Arrange: a Medlem who cancelled; the last training day has passed (Afsluttet)
        var membership = Membership.Start(Guid.NewGuid(), Joined);
        membership.MarkPaid();
        membership.Cancel(Joined);

        // Act
        membership.BecomeStaff(GivenTraenerAt);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(membership.StatusOn(Today), Is.EqualTo(MembershipStatus.Active));
            Assert.That(membership.LastTrainingDay, Is.Null);
            Assert.That(membership.MayBookOn(Today), Is.True);
        });
    }

    [Test]
    public void Cancel_AStaffMembership_IsRefusedAndChangesNothing()
    {
        // Arrange: staff always have a membership while they hold the role (Lucas's answer 4 on #1137)
        var membership = Membership.StartForStaff(Guid.NewGuid(), Joined, JoinedAt);

        // Act
        CancelResult result = membership.Cancel(Today);

        // Assert
        Assert.That((result, membership.LastTrainingDay, membership.StatusOn(Today)), Is.EqualTo((CancelResult.StaffMembershipKept, (DateOnly?)null, MembershipStatus.Active)));
    }

    [Test]
    public void EndStaffMembership_WhenTheLastStaffRoleIsTaken_IsAfsluttetFromThatDay()
    {
        // Arrange: Lucas's decision on #1162, the Personalemedlemskab ends the day the last staff role goes
        var membership = Membership.StartForStaff(Guid.NewGuid(), Joined, JoinedAt);

        // Act
        bool ended = membership.EndStaffMembership(Today, TokenWrittenToday);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(ended, Is.True);
            Assert.That(membership.StatusOn(Today), Is.EqualTo(MembershipStatus.Ended));
            Assert.That(membership.MayBookOn(Today), Is.False);
            Assert.That(membership.TryStartMonthlyCharge(ChargeDay), Is.False, "an ended membership is never charged");
        });
    }

    [Test]
    public void EndStaffMembership_ForAStandardMembership_ChangesNothing()
    {
        // Arrange: a paying Medlem never held a staff role, so there is nothing to end
        var membership = Membership.Start(Guid.NewGuid(), Joined);
        membership.MarkPaid();

        // Act
        bool ended = membership.EndStaffMembership(Today, TokenWrittenToday);

        // Assert
        Assert.That((ended, membership.StatusOn(Today), membership.LastTrainingDay), Is.EqualTo((false, MembershipStatus.Active, (DateOnly?)null)));
    }

    [Test]
    public void EndStaffMembership_WhenItHasEnded_ChangesNothing()
    {
        // Arrange
        var membership = Membership.StartForStaff(Guid.NewGuid(), Joined, JoinedAt);
        membership.EndStaffMembership(Today.AddDays(-5), TokenWrittenToday.AddDays(-5));

        // Act
        bool ended = membership.EndStaffMembership(Today, TokenWrittenToday);

        // Assert
        Assert.That((ended, membership.LastTrainingDay), Is.EqualTo((false, (DateOnly?)Today.AddDays(-6))));
    }
}
