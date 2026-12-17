using AngleSharp.Dom;
using Bunit;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages.Staff;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The period of the staff page <c>/personale/hold</c>: 62 days at a time, the longest window Booking answers, so staff
/// reach the class sessions scheduled up to a year ahead (#1205, #1206).
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class StaffClassSessionsPeriodTests : BunitContext
{
    private static readonly DateOnly Today = new(2026, 12, 3);
    private static readonly DateOnly LastDay = new(2027, 12, 3);
    private static readonly Guid Aarhus = new("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly Guid Spinning = new("bbbbbbbb-2222-4222-8222-222222222222");
    private static readonly ClassSessionResponse Session = new(
        new Guid("11111111-1111-4111-8111-111111111111"), Aarhus, "FitLife Aarhus", Spinning, "Spinning", "Louise",
        new DateTimeOffset(2027, 6, 2, 10, 0, 0, TimeSpan.FromHours(2)), 60, 20, 12, IsCancelled: false);

    private readonly FakeBookingClient _booking = new();

    public StaffClassSessionsPeriodTests()
    {
        Services.AddSingleton<IBookingClient>(_booking);
        Services.AddSingleton<IMembershipClient>(new FakeMembershipClient());
        Services.AddSingleton<TimeProvider>(new FixedClock(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.FromHours(1))));
        _booking.ClassSessions = [Session];
    }

    [Test]
    public void StaffClassSessions_WithoutAPeriod_AsksBookingForTodayAndTheLongestWindow()
    {
        // Act (#1205): 62 days, the longest window Booking answers, a longer one than a member can reserve
        Render<StaffClassSessions>();

        // Assert
        Assert.That((_booking.AskedFrom, _booking.AskedTo), Is.EqualTo(((DateOnly?)Today, (DateOnly?)new DateOnly(2027, 2, 2))));
    }

    [Test]
    public void StaffClassSessions_WithAPeriodInTheQuery_AsksBookingForThatPeriod()
    {
        // Arrange: staff paged forward
        Services.GetRequiredService<NavigationManager>().NavigateTo("/personale/hold?from=2027-01-01");

        // Act
        Render<StaffClassSessions>();

        // Assert: 62 days from the first
        Assert.That((_booking.AskedFrom, _booking.AskedTo), Is.EqualTo(((DateOnly?)new DateOnly(2027, 1, 1), (DateOnly?)new DateOnly(2027, 3, 3))));
    }

    [Test]
    public void StaffClassSessions_WithAPeriodPastTheYear_AsksForTheLastDay()
    {
        // Arrange (#1206): no class session starts over a year ahead, so the period stops at the last day one may
        Services.GetRequiredService<NavigationManager>().NavigateTo("/personale/hold?from=2030-01-01");

        // Act
        Render<StaffClassSessions>();

        // Assert
        Assert.That((_booking.AskedFrom, _booking.AskedTo), Is.EqualTo(((DateOnly?)LastDay, (DateOnly?)LastDay)));
    }

    [Test]
    public void StaffClassSessions_ShowsThePeriodItAsksFor()
    {
        // Act
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Assert
        Assert.That(Text(cut.Find(".staff-period")), Is.EqualTo("03-12-2026 – 02-02-2027"));
    }

    [Test]
    public void StaffClassSessions_OnTheFirstPeriod_HasNoPreviousPeriod()
    {
        // Act: there is nothing before today to change
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("a.staff-previous"), Is.Empty);
            Assert.That(cut.Find("a.staff-next").GetAttribute("href"), Is.EqualTo("/personale/hold?from=2027-02-03"));
        });
    }

    [Test]
    public void StaffClassSessions_ThePeriodLinks_Move62Days()
    {
        // Arrange
        Services.GetRequiredService<NavigationManager>().NavigateTo("/personale/hold?from=2027-03-06");

        // Act
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("a.staff-previous").GetAttribute("href"), Is.EqualTo("/personale/hold?from=2027-01-03"));
            Assert.That(cut.Find("a.staff-next").GetAttribute("href"), Is.EqualTo("/personale/hold?from=2027-05-07"));
        });
    }

    [Test]
    public void StaffClassSessions_AtTheEndOfTheYear_HasNoNextPeriod()
    {
        // Arrange: a period whose last day is the last day a class session may start on
        Services.GetRequiredService<NavigationManager>().NavigateTo("/personale/hold?from=2027-10-03");

        // Act
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(Text(cut.Find(".staff-period")), Is.EqualTo("03-10-2027 – 03-12-2027"));
            Assert.That(cut.FindAll("a.staff-next"), Is.Empty);
        });
    }

    [Test]
    public void StaffClassSessions_AClassSessionFurtherAheadThanAMemberCanReserve_IsListed()
    {
        // Arrange (#1206): a class session half a year ahead, which the default 28-day window never reaches
        Services.GetRequiredService<NavigationManager>().NavigateTo("/personale/hold?from=2027-06-01");

        // Act
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Assert: its row is on the page with its buttons, so staff can move or cancel it
        IElement row = cut.Find("tr.class-session");
        Assert.Multiple(() =>
        {
            Assert.That(_booking.AskedFrom, Is.EqualTo((DateOnly?)new DateOnly(2027, 6, 1)));
            Assert.That(row.TextContent, Does.Contain("02-06-2027 10:00").And.Contain("Spinning"));
            Assert.That(row.QuerySelector("form.move"), Is.Not.Null);
            Assert.That(row.QuerySelector("form.cancel"), Is.Not.Null);
        });
    }

    [Test]
    public void StaffClassSessions_TheParticipantsLink_KeepsThePeriod()
    {
        // Arrange: a moved period, so opening a row must not jump back to today
        Services.GetRequiredService<NavigationManager>().NavigateTo("/personale/hold?from=2027-06-01");

        // Act
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Assert
        Assert.That(
            cut.Find($"#hold-{Session.Id} a.show-participants").GetAttribute("href"),
            Is.EqualTo($"/personale/hold?from=2027-06-01&vis={Session.Id}#hold-{Session.Id}"));
    }

    [Test]
    public void StaffClassSessions_ClosingTheParticipants_KeepsThePeriod()
    {
        // Arrange: the open row's link closes it
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/personale/hold?from=2027-06-01&vis={Session.Id}");

        // Act
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Assert
        Assert.That(
            cut.Find($"#hold-{Session.Id} a.show-participants").GetAttribute("href"),
            Is.EqualTo($"/personale/hold?from=2027-06-01#hold-{Session.Id}"));
    }

    private static string Text(IElement element)
    {
        return element.TextContent.Trim();
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }
    }
}
