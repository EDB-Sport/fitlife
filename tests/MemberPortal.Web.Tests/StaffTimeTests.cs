using System.Globalization;
using MemberPortal.Web.Components.Pages.Staff;

namespace MemberPortal.Web.Tests;

/// <summary>
/// A time entered on a staff page is Danish time, and it is shown back as it was entered (#1336), also on the two days the
/// clocks change.
/// </summary>
public sealed class StaffTimeTests
{
    [TestCase("2026-12-01T17:00", "2026-12-01T16:00:00Z", TestName = "ToBooking_1700InWinter_Is1600Utc")]
    [TestCase("2027-06-01T17:00", "2027-06-01T15:00:00Z", TestName = "ToBooking_1700InSummer_Is1500Utc")]
    [TestCase("2026-03-29T17:00", "2026-03-29T15:00:00Z", TestName = "ToBooking_1700OnTheDayTheClocksGoForward_IsSummerTime")]
    [TestCase("2026-10-25T17:00", "2026-10-25T16:00:00Z", TestName = "ToBooking_1700OnTheDayTheClocksGoBack_IsWinterTime")]
    public void ToBooking_AnEnteredTime_IsThatTimeInDenmark(string entered, string utc)
    {
        // Act
        DateTimeOffset sent = StaffTime.ToBooking(DateTime.Parse(entered, CultureInfo.InvariantCulture));

        // Assert
        Assert.That(sent, Is.EqualTo(DateTimeOffset.Parse(utc, CultureInfo.InvariantCulture)));
    }

    [TestCase("2026-03-29T17:00", TestName = "ForInput_OnTheDayTheClocksGoForward_ShowsTheTimeAsEntered")]
    [TestCase("2026-10-25T17:00", TestName = "ForInput_OnTheDayTheClocksGoBack_ShowsTheTimeAsEntered")]
    public void ForInput_AnEnteredTimeSentAsUtc_ShowsItAsEntered(string entered)
    {
        // Arrange: Booking sends it back in UTC
        DateTimeOffset fromBooking = StaffTime.ToBooking(DateTime.Parse(entered, CultureInfo.InvariantCulture)).ToUniversalTime();

        // Act
        string shown = StaffTime.ForInput(fromBooking);

        // Assert
        Assert.That(shown, Is.EqualTo(entered));
    }

    [Test]
    public void Show_AStartAt1700Utc_IsItsDanishTime()
    {
        // Act
        string shown = StaffTime.Show(new DateTimeOffset(2026, 12, 1, 17, 0, 0, TimeSpan.Zero));

        // Assert
        Assert.That(shown, Is.EqualTo("01-12-2026 18:00"));
    }
}
