using MembershipService.Domain;

namespace MembershipService.Tests;

/// <summary>A pause covers at most 3 whole calendar months in a row (#1275, decided in #1125).</summary>
public sealed class MembershipPauseLengthTests
{
    private static readonly DateOnly Today = new(2026, 11, 24);

    [Test]
    public void Pause_ForFourWholeMonths_IsRejected()
    {
        // Arrange
        Membership membership = ActiveMembership();

        // Act
        PauseResult result = membership.Pause(new DateOnly(2026, 12, 1), new DateOnly(2027, 3, 31), Today);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(PauseResult.PauseTooLong));
            Assert.That(membership.PausedFrom, Is.Null);
            Assert.That(membership.PausedTo, Is.Null);
        });
    }

    [Test]
    public void Pause_EndingInsideAMonthAndLongerThanThreeMonths_IsRejectedAsEndingInsideAMonth()
    {
        // Arrange: the shape of the pause is checked before its length, in the order PauseResult names
        Membership membership = ActiveMembership();

        // Act
        PauseResult result = membership.Pause(new DateOnly(2026, 12, 1), new DateOnly(2027, 3, 30), Today);

        // Assert
        Assert.That(result, Is.EqualTo(PauseResult.PauseEndsInsideAMonth));
        Assert.That(membership.PausedFrom, Is.Null);
    }

    [Test]
    public void StatusOn_WithAStoredPauseLongerThanThreeMonths_StillEndsAsBefore()
    {
        // Arrange: a pause stored before #1275 keeps its dates
        Membership membership = ActiveMembership();
        membership.RestorePausePeriod(new DateOnly(2026, 12, 1), new DateOnly(2027, 3, 31));

        // Act
        MembershipStatus lastDay = membership.StatusOn(new DateOnly(2027, 3, 31));
        MembershipStatus dayAfter = membership.StatusOn(new DateOnly(2027, 4, 1));

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(lastDay, Is.EqualTo(MembershipStatus.Paused));
            Assert.That(dayAfter, Is.EqualTo(MembershipStatus.Active));
        });
    }

    private static Membership ActiveMembership()
    {
        var membership = Membership.Start(Guid.NewGuid(), Today);
        membership.MarkPaid();
        return membership;
    }
}
