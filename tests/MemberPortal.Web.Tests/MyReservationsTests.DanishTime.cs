using System.Globalization;
using Bunit;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Components.Pages.Booking;

namespace MemberPortal.Web.Tests;

/// <summary><c>/mine-hold</c> shows a class session's start in Danish time, whatever offset Booking sends (#1336).</summary>
public sealed partial class MyReservationsTests
{
    [TestCase("2026-12-01T17:00:00Z", "18:00", TestName = "MyReservations_AStartAt1700UtcInWinter_Shows1800")]
    [TestCase("2027-06-01T17:00:00Z", "19:00", TestName = "MyReservations_AStartAt1700UtcInSummer_Shows1900")]
    public void MyReservations_AStartInUtc_ShowsItInDanishTime(string utc, string shown)
    {
        // Arrange
        _booking.MyReservations = new MyReservationsResponse(
            [new MyReservationResponse(Yoga, "Yoga", "Odense", DateTimeOffset.Parse(utc, CultureInfo.InvariantCulture))], []);

        // Act
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Assert
        Assert.That(cut.Find(".reservations li time").TextContent, Is.EqualTo(shown));
    }
}
