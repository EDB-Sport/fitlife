using BookingService.Seed;

namespace BookingService.Tests.Seed;

/// <summary>The demo class sessions start at the same Danish hour all year, 17:00 and 18:00 (#1296).</summary>
public sealed partial class ClassSessionSeederTests
{
    private static readonly TimeZoneInfo DanishTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");

    [TestCase("2026-11-24T12:00:00Z", 16, TestName = "SeedAsync_InWinter_StartsTheClassSessionsAt1700And1800DanishTime")]
    [TestCase("2027-06-01T12:00:00Z", 15, TestName = "SeedAsync_InSummer_StartsTheClassSessionsAt1700And1800DanishTime")]
    public async Task SeedAsync_StartsTheClassSessionsAtFixedDanishTimes(string now, int firstUtcHour)
    {
        // Arrange
        _clock.SetUtcNow(DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture));
        using ClassSessionSeeder seeder = Seeder();

        // Act
        await seeder.SeedAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert: in Danish time every start is 17:00 or 18:00; in UTC the first of the next day is an hour earlier in summer
        Assert.Multiple(() =>
        {
            Assert.That(
                _classSessions.All.Select(classSession => TimeZoneInfo.ConvertTime(classSession.StartTime, DanishTimeZone).TimeOfDay).Distinct().Order(),
                Is.EqualTo(new[] { TimeSpan.FromHours(17), TimeSpan.FromHours(18) }));
            Assert.That(_classSessions.All.Min(classSession => classSession.StartTime).UtcDateTime.Hour, Is.EqualTo(firstUtcHour));
        });
    }
}
