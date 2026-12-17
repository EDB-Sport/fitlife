using AngleSharp.Dom;
using Bunit;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages.Staff;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary><c>/personale/mine-tider</c>: a Træner sees the class sessions they lead, and who is on each (#1143).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class MyClassSessionsTests : BunitContext
{
    private static readonly Guid Anna = new("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly DateTimeOffset Morning = new(2026, 12, 3, 9, 0, 0, TimeSpan.FromHours(1));
    private static readonly ClassSessionResponse Spinning = new(
        new Guid("11111111-1111-4111-8111-111111111111"), Guid.NewGuid(), "FitLife Aarhus", Guid.NewGuid(), "Spinning", "Louise", Morning, 60, 20, 19,
        IsCancelled: false);

    private readonly FakeMyClassSessionsClient _mine = new();
    private readonly FakeMembershipClient _membership = new();

    public MyClassSessionsTests()
    {
        Services.AddSingleton<IBookingClient>(new FakeBookingClient());
        Services.AddSingleton<IMyClassSessionsClient>(_mine);
        Services.AddSingleton<IMembershipClient>(_membership);
        _membership.Names[Anna] = "Anna Holm";
        _mine.Answer =
        [
            new MyClassSessionResponse(Spinning, new ParticipantsResponse([new ParticipantReservationResponse(Anna)], [])),
            new MyClassSessionResponse(Spinning with { Id = Guid.NewGuid(), ClassTypeName = "Yoga", StartTime = Morning.AddDays(1) }, new ParticipantsResponse([], [])),
        ];
    }

    [Test]
    public void MyClassSessions_ShowsOneSectionPerDay()
    {
        // Act
        IRenderedComponent<MyClassSessions> cut = Render<MyClassSessions>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("h1").TextContent, Is.EqualTo("Mine tider"));
            Assert.That(cut.FindAll("section.day h2").Select(day => day.TextContent), Is.EqualTo<string[]>(["03-12-2026", "04-12-2026"]));
        });
    }

    [Test]
    public void MyClassSessions_ShowsTheTimeTheSeatsAndTheNames()
    {
        // Act
        IElement first = Render<MyClassSessions>().FindAll(".my-class-session")[0];

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(first.QuerySelector("time")?.TextContent, Is.EqualTo("09:00"));
            Assert.That(first.TextContent, Does.Contain("Spinning").And.Contain("FitLife Aarhus").And.Contain("1 af 20"));
            Assert.That(first.QuerySelector(".reservations li")?.TextContent, Is.EqualTo("Anna Holm"));
        });
    }

    [Test]
    public void MyClassSessions_WhenNobodyHasBooked_SaysSo()
    {
        // Act
        IElement second = Render<MyClassSessions>().FindAll(".my-class-session")[1];

        // Assert
        Assert.That(second.TextContent, Does.Contain("Ingen er tilmeldt endnu."));
    }

    [Test]
    public void MyClassSessions_WithoutAny_SaysSo()
    {
        // Arrange
        _mine.Answer = [];

        // Act
        IRenderedComponent<MyClassSessions> cut = Render<MyClassSessions>();

        // Assert
        Assert.That(cut.Markup, Does.Contain("Du har ingen kommende hold."));
    }

    [Test]
    public void MyClassSessions_WhenBookingIsUnavailable_ShowsTheSentence()
    {
        // Arrange
        _mine.Failure = new BookingUnavailableException("down");

        // Act
        IRenderedComponent<MyClassSessions> cut = Render<MyClassSessions>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo("Vi kan ikke hente holdene lige nu. Prøv igen om lidt."));
            Assert.That(cut.Markup, Does.Not.Contain("Du har ingen kommende hold."));
        });
    }

    [Test]
    public void MyClassSessions_WhenMembershipIsUnavailable_StillShowsTheTimes()
    {
        // Arrange
        _membership.NamesFailure = new MembershipUnavailableException("down");

        // Act
        IRenderedComponent<MyClassSessions> cut = Render<MyClassSessions>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo("Vi kan ikke hente navnene lige nu. Prøv igen om lidt."));
            Assert.That(cut.FindAll(".my-class-session"), Has.Count.EqualTo(2));
        });
    }
}
