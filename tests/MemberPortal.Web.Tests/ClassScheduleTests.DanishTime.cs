using System.Globalization;
using Bunit;
using MemberPortal.Web.Components.Pages.Booking;

namespace MemberPortal.Web.Tests;

/// <summary><c>/hold</c> shows a class session's start in Danish time, whatever offset Booking sends (#1336).</summary>
public sealed partial class ClassScheduleTests
{
    [TestCase("2026-12-01T17:00:00Z", "18:00", TestName = "ClassSchedule_AStartAt1700UtcInWinter_Shows1800")]
    [TestCase("2027-06-01T17:00:00Z", "19:00", TestName = "ClassSchedule_AStartAt1700UtcInSummer_Shows1900")]
    public void ClassSchedule_AStartInUtc_ShowsItInDanishTime(string utc, string shown)
    {
        // Arrange
        _booking.ClassSessions = [Session(DateTimeOffset.Parse(utc, CultureInfo.InvariantCulture))];

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert
        Assert.That(Rows(cut.Find("table")), Does.StartWith(shown + " |"));
    }

    [Test]
    public void ClassSchedule_AStartAfterDanishMidnight_IsOnTheDanishDay()
    {
        // Arrange: 23:30 UTC on 30 Nov is 00:30 on 1 Dec in Denmark
        _booking.ClassSessions = [Session(new DateTimeOffset(2026, 11, 30, 23, 30, 0, TimeSpan.Zero))];

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert
        Assert.That(Joined(cut.FindAll("h2")), Is.EqualTo("01-12-2026"));
    }
}
