using MembershipService.Domain;

namespace MembershipService.Tests.Domain;

/// <summary>
/// The first fee at Indmeldelse is pro rata (#1294, Lucas's decision in #1176): the share of the month from the joining day,
/// that day included, to the end of the month, rounded to whole øre. The monthly charge on the 1st stays the full fee.
/// </summary>
public sealed class MembershipFirstFeeTests
{
    private const decimal MonthlyFeeDkk = 350m;

    [Test]
    public void FirstFee_JoiningOnTheFirst_IsTheFullFee()
    {
        // Act
        decimal firstFee = Membership.FirstFee(MonthlyFeeDkk, new DateOnly(2026, 12, 1));

        // Assert
        Assert.That(firstFee, Is.EqualTo(350m));
    }

    [Test]
    public void FirstFee_JoiningOnThe31stOfA31DayMonth_IsOne31st()
    {
        // Act: 350 / 31 = 11.2903...
        decimal firstFee = Membership.FirstFee(MonthlyFeeDkk, new DateOnly(2026, 1, 31));

        // Assert
        Assert.That(firstFee, Is.EqualTo(11.29m));
    }

    [Test]
    public void FirstFee_JoiningOnThe15thOfA30DayMonth_Is16Of30()
    {
        // Act: 350 * 16 / 30 = 186.666...
        decimal firstFee = Membership.FirstFee(MonthlyFeeDkk, new DateOnly(2026, 11, 15));

        // Assert
        Assert.That(firstFee, Is.EqualTo(186.67m));
    }

    [Test]
    public void FirstFee_JoiningOn29February_IsOne29th()
    {
        // Act: 350 / 29 = 12.0689...
        decimal firstFee = Membership.FirstFee(MonthlyFeeDkk, new DateOnly(2028, 2, 29));

        // Assert
        Assert.That(firstFee, Is.EqualTo(12.07m));
    }

    [Test]
    public void FirstFee_HalfAnØre_IsRoundedUp()
    {
        // Act: 0.45 * 15 / 30 = 0.225, half an øre
        decimal firstFee = Membership.FirstFee(0.45m, new DateOnly(2026, 11, 16));

        // Assert
        Assert.That(firstFee, Is.EqualTo(0.23m));
    }
}
