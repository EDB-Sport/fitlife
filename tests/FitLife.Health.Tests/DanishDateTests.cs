namespace FitLife.Health.Tests;

/// <summary>
/// "Today" is the Danish date (Europe/Copenhagen), not the UTC date (#1295, decided in #1068): on each side of Danish
/// midnight, in winter (UTC+1) and summer (UTC+2) time, and on the two days the clocks change.
/// </summary>
public sealed class DanishDateTests
{
    [TestCase("2026-11-30T23:30:00Z", "2026-12-01", TestName = "Today_At2330UtcOn30Nov_Is1Dec")]
    [TestCase("2026-11-30T22:59:59Z", "2026-11-30", TestName = "Today_JustBeforeDanishMidnightInWinter_IsTheUtcDate")]
    [TestCase("2026-11-30T23:00:00Z", "2026-12-01", TestName = "Today_AtDanishMidnightInWinter_IsTheNextDay")]
    [TestCase("2026-06-30T21:59:59Z", "2026-06-30", TestName = "Today_JustBeforeDanishMidnightInSummer_IsTheUtcDate")]
    [TestCase("2026-06-30T22:00:00Z", "2026-07-01", TestName = "Today_AtDanishMidnightInSummer_IsTheNextDay")]
    [TestCase("2026-03-28T23:00:00Z", "2026-03-29", TestName = "Today_AtMidnightOnTheDayTheClocksGoForward_IsThatDay")]
    [TestCase("2026-03-29T21:59:59Z", "2026-03-29", TestName = "Today_LateOnTheDayTheClocksGoForward_IsStillThatDay")]
    [TestCase("2026-03-29T22:00:00Z", "2026-03-30", TestName = "Today_AtMidnightAfterTheClocksWentForward_IsTheNextDay")]
    [TestCase("2026-10-24T22:00:00Z", "2026-10-25", TestName = "Today_AtMidnightOnTheDayTheClocksGoBack_IsThatDay")]
    [TestCase("2026-10-25T22:59:59Z", "2026-10-25", TestName = "Today_LateOnTheDayTheClocksGoBack_IsStillThatDay")]
    [TestCase("2026-10-25T23:00:00Z", "2026-10-26", TestName = "Today_AtMidnightAfterTheClocksWentBack_IsTheNextDay")]
    public void Today_IsTheDanishDateOfTheClock(string utcNow, string expected)
    {
        // Arrange
        var clock = new FixedClock(DateTimeOffset.Parse(utcNow, System.Globalization.CultureInfo.InvariantCulture));

        // Act
        DateOnly today = DanishDate.Today(clock);

        // Assert
        Assert.That(today, Is.EqualTo(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Test]
    public void Of_AMomentWithAnyOffset_IsItsDanishDate()
    {
        // Arrange: 23:30 UTC on 30 Nov, written with a -05:00 offset
        var moment = new DateTimeOffset(2026, 11, 30, 18, 30, 0, TimeSpan.FromHours(-5));

        // Act
        DateOnly date = DanishDate.Of(moment);

        // Assert
        Assert.That(date, Is.EqualTo(new DateOnly(2026, 12, 1)));
    }

    /// <summary>A clock that always says the same moment.</summary>
    private sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return utcNow;
        }
    }
}
