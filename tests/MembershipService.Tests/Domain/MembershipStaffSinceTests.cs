using MembershipService.Domain;

namespace MembershipService.Tests.Domain;

/// <summary>
/// A token written before the Personalemedlemskab started doesn't end it (#1335, decided on #1305): a token keeps its roles
/// for up to an hour (ADR 009), so a token from before a staff role was given, still valid on another device, would
/// otherwise end the new Personalemedlemskab at once (#1162). The token's issued-at (<c>iat</c>) is in whole seconds, so the
/// start is compared in whole seconds too: only a token written in a later second ends it.
/// </summary>
public sealed class MembershipStaffSinceTests
{
    private static readonly DateOnly Joined = new(2026, 10, 3);
    private static readonly DateOnly Today = new(2026, 12, 2);
    private static readonly DateTimeOffset GivenTraenerAt = new(2026, 12, 2, 9, 0, 0, 600, TimeSpan.Zero);

    [Test]
    public void StartForStaff_SavesWhenThePersonalemedlemskabStarted()
    {
        // Act
        var membership = Membership.StartForStaff(Guid.NewGuid(), Today, GivenTraenerAt);

        // Assert
        Assert.That((membership.StaffSince, membership.StartDate), Is.EqualTo(((DateTimeOffset?)GivenTraenerAt, Today)));
    }

    [Test]
    public void BecomeStaff_SavesWhenThePersonalemedlemskabStarted()
    {
        // Arrange
        Membership membership = PayingMember();

        // Act
        membership.BecomeStaff(GivenTraenerAt);

        // Assert
        Assert.That(membership.StaffSince, Is.EqualTo(GivenTraenerAt));
    }

    [Test]
    public void StaffSince_ForAStandardMembership_IsNull()
    {
        // Act
        Membership membership = PayingMember();

        // Assert
        Assert.That(membership.StaffSince, Is.Null);
    }

    [Test]
    public void EndStaffMembership_WithATokenWrittenBeforeTheStaffRoleWasGiven_ChangesNothing()
    {
        // Arrange: a paying Medlem given Træner; their token from before that is still valid on another device
        Membership membership = PayingMember();
        membership.BecomeStaff(GivenTraenerAt);

        // Act
        bool ended = membership.EndStaffMembership(Today, GivenTraenerAt.AddMinutes(-20));

        // Assert
        Assert.That((ended, membership.StatusOn(Today), membership.LastTrainingDay), Is.EqualTo((false, MembershipStatus.Active, (DateOnly?)null)));
    }

    [Test]
    public void EndStaffMembership_WithATokenWrittenBeforeStartForStaff_ChangesNothing()
    {
        // Arrange
        var membership = Membership.StartForStaff(Guid.NewGuid(), Today, GivenTraenerAt);

        // Act
        bool ended = membership.EndStaffMembership(Today, GivenTraenerAt.AddMinutes(-20));

        // Assert
        Assert.That((ended, membership.StatusOn(Today)), Is.EqualTo((false, MembershipStatus.Active)));
    }

    [Test]
    public void EndStaffMembership_WithATokenWrittenAfterItStarted_IsAfsluttetFromThatDay()
    {
        // Arrange: the role was taken after the Personalemedlemskab started, and the account logged in again (#1162)
        var membership = Membership.StartForStaff(Guid.NewGuid(), Today, GivenTraenerAt);

        // Act
        bool ended = membership.EndStaffMembership(Today, GivenTraenerAt.AddMinutes(20));

        // Assert
        Assert.That((ended, membership.StatusOn(Today), membership.LastTrainingDay), Is.EqualTo((true, MembershipStatus.Ended, (DateOnly?)Today.AddDays(-1))));
    }

    [Test]
    public void EndStaffMembership_WithATokenWrittenInTheSecondItStarted_ChangesNothing()
    {
        // Arrange: 09:00:00.600; a token written at 09:00:00.900 says iat 09:00:00, as does one written at 09:00:00.300, so
        // which came first can't be told, and a Personalemedlemskab isn't ended on a doubt
        var membership = Membership.StartForStaff(Guid.NewGuid(), Today, GivenTraenerAt);
        var issuedAt = new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);

        // Act
        bool ended = membership.EndStaffMembership(Today, issuedAt);

        // Assert
        Assert.That((ended, membership.StatusOn(Today)), Is.EqualTo((false, MembershipStatus.Active)));
    }

    [Test]
    public void EndStaffMembership_WithATokenWrittenTheSecondAfterItStarted_IsAfsluttet()
    {
        // Arrange: iat 09:00:01 was written after 09:00:00.600, so the next second already ends it
        var membership = Membership.StartForStaff(Guid.NewGuid(), Today, GivenTraenerAt);
        var issuedAt = new DateTimeOffset(2026, 12, 2, 9, 0, 1, TimeSpan.Zero);

        // Act
        bool ended = membership.EndStaffMembership(Today, issuedAt);

        // Assert
        Assert.That((ended, membership.StatusOn(Today)), Is.EqualTo((true, MembershipStatus.Ended)));
    }

    [Test]
    public void EndStaffMembership_WithATokenWithoutIssuedAt_IsAfsluttet()
    {
        // Arrange: Identity always writes iat; a token without one ends it as before #1335
        var membership = Membership.StartForStaff(Guid.NewGuid(), Today, GivenTraenerAt);

        // Act
        bool ended = membership.EndStaffMembership(Today, tokenIssuedAt: null);

        // Assert
        Assert.That((ended, membership.StatusOn(Today)), Is.EqualTo((true, MembershipStatus.Ended)));
    }

    [Test]
    public void EndStaffMembership_StoredWithoutWhenItStarted_IsAfsluttet()
    {
        // Arrange: a Personalemedlemskab stored before #1335 has no start time, so any token without a staff role ends it (#1162)
        var membership = Membership.Restore(Guid.NewGuid(), Guid.NewGuid(), MembershipType.Staff, MembershipStatus.Active, Joined);

        // Act
        bool ended = membership.EndStaffMembership(Today, GivenTraenerAt.AddMinutes(-20));

        // Assert
        Assert.That((ended, membership.StatusOn(Today)), Is.EqualTo((true, MembershipStatus.Ended)));
    }

    [Test]
    public void EndStaffMembership_WithATokenFromBeforeTheRoleWasGivenBack_ChangesNothing()
    {
        // Arrange: the role was taken (a token written at 10:00 ended it), then given back at 11:00
        var membership = Membership.StartForStaff(Guid.NewGuid(), Today, GivenTraenerAt);
        membership.EndStaffMembership(Today, GivenTraenerAt.AddHours(1));
        DateTimeOffset givenBackAt = GivenTraenerAt.AddHours(2);
        membership.BecomeStaff(givenBackAt);

        // Act: the 10:00 token, still valid, looks up again
        bool ended = membership.EndStaffMembership(Today, GivenTraenerAt.AddHours(1));

        // Assert
        Assert.That((ended, membership.StatusOn(Today), membership.StaffSince), Is.EqualTo((false, MembershipStatus.Active, (DateTimeOffset?)givenBackAt)));
    }

    private static Membership PayingMember()
    {
        var membership = Membership.Start(Guid.NewGuid(), Joined);
        membership.MarkPaid();
        return membership;
    }
}
