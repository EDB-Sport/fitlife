using Bunit;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages;
using MemberPortal.Web.Components.Pages.Dashboard;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The front page for a logged-in member is a dashboard (#735): the membership's status, the first three reservations and
/// links to <c>/hold</c>, <c>/mine-hold</c> and <c>/mit-medlemskab</c>.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed partial class MemberDashboardTests : BunitContext
{
    private static readonly string[] PageLinks = ["/hold", "/mine-hold", "/mit-medlemskab"];
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 17, 30, 0, TimeSpan.FromHours(1)); // 17:30 Danish time (#1336)

    private readonly FakeBookingClient _booking = new();
    private readonly FakeMembershipClient _membership = new();

    public MemberDashboardTests()
    {
        Services.AddSingleton<IBookingClient>(_booking);
        Services.AddSingleton<IMembershipClient>(_membership);
        _membership.MyMembership = new MyMembershipResponse(Guid.NewGuid(), "Standard", "Active", IsActive: true, new DateOnly(2026, 1, 15));
    }

    [Test]
    public void Dashboard_ForALoggedInMember_ShowsMembershipStatusAndNextReservations()
    {
        // Arrange: four reservations, so only the first three show
        _booking.MyReservations = new MyReservationsResponse(
            [
                Reservation("Yoga", Start),
                Reservation("Spinning", Start.AddDays(1)),
                Reservation("Pilates", Start.AddDays(2)),
                Reservation("Crossfit", Start.AddDays(3)),
            ],
            []);

        // Act
        IRenderedComponent<MemberDashboard> cut = Render<MemberDashboard>();

        // Assert
        var rows = cut.FindAll(".dashboard-reservations li").Select(row => row.TextContent).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("#dashboard-membership-status").TextContent, Is.EqualTo("Aktiv"));
            Assert.That(rows, Has.Count.EqualTo(3));
            Assert.That(rows[0], Does.Contain("Yoga").And.Contain("Odense").And.Contain("01-12-2026 17:30"));
            Assert.That(cut.Markup, Does.Not.Contain("Crossfit"));
            Assert.That(Links(cut), Is.SupersetOf(PageLinks));
        });
    }

    [Test]
    public void Dashboard_WhenNothingIsBooked_ShowsTheEmptySentence()
    {
        // Act
        IRenderedComponent<MemberDashboard> cut = Render<MemberDashboard>();

        // Assert
        Assert.That(cut.Find(".dashboard-reservations").TextContent, Does.Contain(MemberDashboard.NoReservationsSentence));
    }

    [Test]
    public void Dashboard_ForAStaffOnlyAccount_ShowsOnlyTheMemberSentence()
    {
        // Arrange: a staff-only account has no membership, and Booking answers 403 (decision O14)
        _membership.MyMembership = null;
        _booking.MyReservationsFailure = new BookingForbiddenException("Booking answered 403.");

        // Act
        IRenderedComponent<MemberDashboard> cut = Render<MemberDashboard>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find(".alert").TextContent, Is.EqualTo(MemberDashboard.NotAMemberSentence));
            Assert.That(cut.FindAll(".dashboard-reservations, #dashboard-membership-status"), Is.Empty);
        });
    }

    [Test]
    public void Dashboard_WhenBookingFails_ShowsItsSentenceAndStillTheMembership()
    {
        // Arrange
        _booking.MyReservationsFailure = new BookingUnavailableException("Booking can't be reached.");

        // Act
        IRenderedComponent<MemberDashboard> cut = Render<MemberDashboard>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find(".dashboard-reservations .alert").TextContent, Is.EqualTo(MemberDashboard.ReservationsUnavailableSentence));
            Assert.That(cut.Find("#dashboard-membership-status").TextContent, Is.EqualTo("Aktiv"));
        });
    }

    [Test]
    public void Dashboard_WhenMembershipFails_ShowsItsSentenceAndStillTheReservations()
    {
        // Arrange
        _membership.Failure = new MembershipUnavailableException("Membership can't be reached.");
        _booking.MyReservations = new MyReservationsResponse([Reservation("Yoga", Start)], []);

        // Act
        IRenderedComponent<MemberDashboard> cut = Render<MemberDashboard>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find(".dashboard-membership .alert").TextContent, Is.EqualTo(MemberDashboard.MembershipUnavailableSentence));
            Assert.That(cut.Find(".dashboard-reservations li").TextContent, Does.Contain("Yoga"));
        });
    }

    [Test]
    public void Home_ForALoggedInMember_ShowsTheDashboard()
    {
        // Arrange
        AddAuthorization().SetAuthorized("medlem@fitlife.test");

        // Act
        IRenderedComponent<Home> cut = Render<Home>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll(".member-dashboard"), Has.Count.EqualTo(1));
            Assert.That(cut.Markup, Does.Not.Contain("Velkommen til FitLife Digital"));
        });
    }

    [Test]
    public void Home_WhenLoggedOut_ShowsTheHomePage()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<Home> cut = Render<Home>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("h1").TextContent, Is.EqualTo("Velkommen til FitLife Digital"));
            Assert.That(cut.FindAll(".member-dashboard"), Is.Empty);
        });
    }

    [Test]
    public void Dashboard_ShowsTheNextReservationOnItsOwnCard()
    {
        // Arrange: Booking sends the reservations by start time, so the first is the next one (#972)
        _booking.MyReservations = new MyReservationsResponse([Reservation("Yoga", Start), Reservation("Spinning", Start.AddDays(1))], []);

        // Act
        IRenderedComponent<MemberDashboard> cut = Render<MemberDashboard>();

        // Assert
        string card = cut.Find(".next-class").TextContent;
        Assert.Multiple(() =>
        {
            Assert.That(card, Does.Contain("Yoga").And.Contain("Odense").And.Contain("01-12-2026 17:30"));
            Assert.That(card, Does.Not.Contain("Spinning"));
            Assert.That(cut.Find(".dashboard-membership .chip").TextContent, Is.EqualTo("Aktiv"));
        });
    }

    [Test]
    public void Dashboard_WithNoReservations_HasNoNextClassCard()
    {
        // Arrange
        _booking.MyReservations = new MyReservationsResponse([], []);

        // Act
        IRenderedComponent<MemberDashboard> cut = Render<MemberDashboard>();

        // Assert: no empty card, the list's empty sentence says it
        Assert.That(cut.FindAll(".next-class"), Is.Empty);
    }

    private static MyReservationResponse Reservation(string classTypeName, DateTimeOffset startsAt)
    {
        return new MyReservationResponse(Guid.NewGuid(), classTypeName, "Odense", startsAt);
    }

    private static IEnumerable<string> Links(IRenderedComponent<MemberDashboard> cut)
    {
        return cut.FindAll("a").Select(link => link.GetAttribute("href") ?? string.Empty);
    }
}
