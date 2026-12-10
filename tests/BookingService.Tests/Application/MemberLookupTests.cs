using BookingService.Application;

namespace BookingService.Tests.Application;

/// <summary>A class session's day is the Danish date of its start when it is compared with a pause period (#1296).</summary>
public sealed class MemberLookupTests
{
    private static readonly MemberLookup PausedInDecember =
        MemberLookup.Found(Guid.NewGuid(), isActive: true, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));

    [Test]
    public void IsPausedOn_AClassSessionAt0030DanishTimeOnTheFirst_IsInsideAPauseFromTheFirst()
    {
        // Arrange: 23:30 UTC on 30 Nov is 00:30 on 1 Dec in Denmark
        var startTime = new DateTimeOffset(2026, 11, 30, 23, 30, 0, TimeSpan.Zero);

        // Act
        bool paused = PausedInDecember.IsPausedOn(startTime);

        // Assert
        Assert.That(paused, Is.True);
    }

    [Test]
    public void IsPausedOn_AClassSessionAt0030DanishTimeTheDayAfterThePause_IsOutsideIt()
    {
        // Arrange: 23:30 UTC on 31 Dec is 00:30 on 1 Jan in Denmark
        var startTime = new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero);

        // Act
        bool paused = PausedInDecember.IsPausedOn(startTime);

        // Assert
        Assert.That(paused, Is.False);
    }
}
