using System.Globalization;
using Bunit;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Components.Pages.Dashboard;

namespace MemberPortal.Web.Tests;

/// <summary>The dashboard shows a class session's start in Danish time, whatever offset Booking sends (#1336).</summary>
public sealed partial class MemberDashboardTests
{
    [TestCase("2026-12-01T17:00:00Z", "01-12-2026 18:00", TestName = "Dashboard_AStartAt1700UtcInWinter_Shows1800")]
    [TestCase("2027-06-01T17:00:00Z", "01-06-2027 19:00", TestName = "Dashboard_AStartAt1700UtcInSummer_Shows1900")]
    public void Dashboard_AStartInUtc_ShowsItInDanishTime(string utc, string shown)
    {
        // Arrange
        _booking.MyReservations = new MyReservationsResponse([Reservation("Yoga", DateTimeOffset.Parse(utc, CultureInfo.InvariantCulture))], []);

        // Act
        IRenderedComponent<MemberDashboard> cut = Render<MemberDashboard>();

        // Assert
        Assert.That(cut.Find(".dashboard-reservations li").TextContent, Does.Contain(shown));
    }
}
