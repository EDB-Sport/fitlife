using Bunit;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages;
using MemberPortal.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The front page for a visitor who isn't logged in (#1096): what FitLife is, the six centres, the classes, and the
/// two ways in, Log ind and Bliv medlem. The page is static text: it makes no client call.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class HomeTests : BunitContext
{
    private static readonly string[] Centres =
    [
        "FitLife Center 1",
        "FitLife Center 2",
        "FitLife Center 3",
        "FitLife Center 4",
        "FitLife Center 5",
        "FitLife Center 6",
    ];

    private static readonly string[] Holdtypes = ["Spinning", "Yoga", "Crossfit", "Personlig træning"];

    private readonly FakeBookingClient _booking = new();
    private readonly FakeMembershipClient _membership = new();

    public HomeTests()
    {
        Services.AddSingleton<IBookingClient>(_booking);
        Services.AddSingleton<IMembershipClient>(_membership);
    }

    [Test]
    public void Home_WhenLoggedOut_UsesThePageHeadingForItsOneH1()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<Home> cut = Render<Home>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("h1"), Has.Count.EqualTo(1));
            Assert.That(cut.FindComponent<PageHeading>().Instance.Text, Is.EqualTo("Velkommen til FitLife Digital"));
        });
    }

    [Test]
    public void Home_WhenLoggedOut_SaysWhatFitLifeIs()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<Home> cut = Render<Home>();

        // Assert
        Assert.That(cut.Find(".lead").TextContent, Does.Contain("Et imødekommende fitnessfællesskab"));
    }

    [Test]
    public void Home_WhenLoggedOut_NamesTheSixCentres()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<Home> cut = Render<Home>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(Headings(cut), Does.Contain("Seks centre"));
            Assert.That(cut.FindAll(".centre-list li").Select(item => item.TextContent.Trim()), Is.EqualTo(Centres));
        });
    }

    [Test]
    public void Home_WhenLoggedOut_NamesTheHoldtypes()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<Home> cut = Render<Home>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(Headings(cut), Does.Contain("Hold for enhver"));
            Assert.That(cut.FindAll(".holdtype-list li").Select(item => item.TextContent.Trim()), Is.EqualTo(Holdtypes));
        });
    }

    [Test]
    public void Home_WhenLoggedOut_OffersLogInAndBecomeMemberAsTheTwoWaysIn()
    {
        // Arrange
        AddAuthorization();

        // Act
        IRenderedComponent<Home> cut = Render<Home>();

        // Assert
        AngleSharp.Dom.IElement logIn = cut.Find("a[href='/log-ind'].btn");
        AngleSharp.Dom.IElement becomeMember = cut.Find("a[href='/bliv-medlem'].btn");
        Assert.Multiple(() =>
        {
            Assert.That(logIn.TextContent.Trim(), Is.EqualTo("Log ind"));
            Assert.That(becomeMember.TextContent.Trim(), Is.EqualTo("Bliv medlem"));
            Assert.That(becomeMember.ClassList, Does.Contain("btn-primary"), "the page's one main action is the black primary button");
            Assert.That(logIn.ClassList, Does.Contain("btn-secondary"));
        });
    }

    [Test]
    public void Home_WhenLoggedOut_MakesNoClientCall()
    {
        // Arrange
        AddAuthorization();

        // Act
        Render<Home>();

        // Assert: the page is static text, so a visitor costs no call to a service
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Calls, Is.Zero);
            Assert.That(_booking.MyReservationsCalls, Is.Zero);
            Assert.That(_membership.Calls, Is.Zero);
        });
    }

    private static List<string> Headings(IRenderedComponent<Home> cut)
    {
        return [.. cut.FindAll("h2").Select(heading => heading.TextContent.Trim())];
    }
}
