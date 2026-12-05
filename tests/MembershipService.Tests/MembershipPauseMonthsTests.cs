using MembershipService.Domain;

namespace MembershipService.Tests;

/// <summary>A pause covers one or more whole calendar months, from the 1st of next month at the earliest (#1108).</summary>
public sealed class MembershipPauseMonthsTests
{
    private static readonly DateOnly Today = new(2026, 11, 24);

    [TestCase(24)]
    [TestCase(30)]
    public void Pause_StartingThisMonth_IsRejected(int day)
    {
        // Arrange
        Membership membership = ActiveMembership();

        // Act
        PauseResult result = membership.Pause(new DateOnly(2026, 11, day), new DateOnly(2026, 12, 31), Today);

        // Assert
        Assert.That(result, Is.EqualTo(PauseResult.PauseStartsThisMonth));
        Assert.That(membership.PausedFrom, Is.Null);
    }

    [Test]
    public void Pause_StartingOnAnotherDayThanTheFirst_IsRejected()
    {
        // Arrange
        Membership membership = ActiveMembership();

        // Act
        PauseResult result = membership.Pause(new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 31), Today);

        // Assert
        Assert.That(result, Is.EqualTo(PauseResult.PauseStartsInsideAMonth));
        Assert.That(membership.PausedFrom, Is.Null);
    }

    [Test]
    public void Pause_EndingOnAnotherDayThanTheLastOfAMonth_IsRejected()
    {
        // Arrange
        Membership membership = ActiveMembership();

        // Act
        PauseResult result = membership.Pause(new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 30), Today);

        // Assert
        Assert.That(result, Is.EqualTo(PauseResult.PauseEndsInsideAMonth));
        Assert.That(membership.PausedFrom, Is.Null);
    }

    [Test]
    public void Pause_ForOneWholeMonth_IsPausedThatMonth()
    {
        // Arrange
        Membership membership = ActiveMembership();

        // Act
        PauseResult result = membership.Pause(new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28), Today);

        // Assert
        Assert.That(result, Is.EqualTo(PauseResult.Paused));
        Assert.That(membership.StatusOn(new DateOnly(2027, 1, 31)), Is.EqualTo(MembershipStatus.Active));
        Assert.That(membership.StatusOn(new DateOnly(2027, 2, 1)), Is.EqualTo(MembershipStatus.Paused));
        Assert.That(membership.StatusOn(new DateOnly(2027, 2, 28)), Is.EqualTo(MembershipStatus.Paused));
        Assert.That(membership.StatusOn(new DateOnly(2027, 3, 1)), Is.EqualTo(MembershipStatus.Active));
    }

    [Test]
    public void Pause_ForThreeWholeMonths_IsPausedFromTheFirstToTheLastDay()
    {
        // Arrange
        Membership membership = ActiveMembership();

        // Act
        PauseResult result = membership.Pause(new DateOnly(2026, 12, 1), new DateOnly(2027, 2, 28), Today);

        // Assert
        Assert.That(result, Is.EqualTo(PauseResult.Paused));
        Assert.That(membership.PausedFrom, Is.EqualTo(new DateOnly(2026, 12, 1)));
        Assert.That(membership.PausedTo, Is.EqualTo(new DateOnly(2027, 2, 28)));
    }

    [Test]
    public void StatusOn_WithAStoredPauseOutsideWholeMonths_StillEndsAsBefore()
    {
        // Arrange
        Membership membership = ActiveMembership();
        membership.RestorePausePeriod(Today, Today.AddDays(6));

        // Act
        MembershipStatus lastDay = membership.StatusOn(Today.AddDays(6));
        MembershipStatus dayAfter = membership.StatusOn(Today.AddDays(7));

        // Assert
        Assert.That(lastDay, Is.EqualTo(MembershipStatus.Paused));
        Assert.That(dayAfter, Is.EqualTo(MembershipStatus.Active));
    }

    private static Membership ActiveMembership()
    {
        var membership = Membership.Start(Guid.NewGuid(), Today);
        membership.MarkPaid();
        return membership;
    }
}
