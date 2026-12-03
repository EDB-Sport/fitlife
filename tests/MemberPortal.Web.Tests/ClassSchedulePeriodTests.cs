using AngleSharp.Dom;
using Bunit;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Components.Pages.Booking;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>The period of the class schedule at <c>/hold</c>: 28 days, today and the next 27, one week at a time (#1205).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class ClassSchedulePeriodTests : BunitContext
{
    private static readonly DateOnly Today = new(2026, 12, 1);
    private static readonly Guid Aarhus = new("6a0c3f4e-1b2d-4c5e-8f90-1a2b3c4d5e01");
    private static readonly Guid Odense = new("6a0c3f4e-1b2d-4c5e-8f90-1a2b3c4d5e02");
    private static readonly Guid Spinning = new("7b1d4a5f-2c3e-4d6f-9a01-2b3c4d5e6f01");
    private static readonly Guid Yoga = new("7b1d4a5f-2c3e-4d6f-9a01-2b3c4d5e6f02");

    private readonly FakeBookingClient _booking = new();

    public ClassSchedulePeriodTests()
    {
        Services.AddSingleton<IBookingClient>(_booking);
        Services.AddSingleton<TimeProvider>(new FixedClock(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero)));
    }

    [Test]
    public void ClassSchedule_WithoutAPeriod_AsksBookingForTodayAndTheNext27Days()
    {
        // Act (#1205)
        Render<ClassSchedule>();

        // Assert: the 28 days a member can reserve ahead
        Assert.That((_booking.AskedFrom, _booking.AskedTo), Is.EqualTo(((DateOnly?)Today, (DateOnly?)Today.AddDays(27))));
    }

    [Test]
    public void ClassSchedule_WithAPeriodInTheQuery_AsksBookingForThatPeriod()
    {
        // Arrange
        Services.GetRequiredService<NavigationManager>().NavigateTo("hold?from=2026-12-08");

        // Act
        Render<ClassSchedule>();

        // Assert: 28 days from the first
        Assert.That((_booking.AskedFrom, _booking.AskedTo), Is.EqualTo(((DateOnly?)new DateOnly(2026, 12, 8), (DateOnly?)new DateOnly(2027, 1, 4))));
    }

    [Test]
    public void ClassSchedule_WithAPeriodBeforeToday_AsksFromToday()
    {
        // Arrange: nothing before today can be shown, so the period starts today
        Services.GetRequiredService<NavigationManager>().NavigateTo("hold?from=2026-11-01");

        // Act
        Render<ClassSchedule>();

        // Assert
        Assert.That((_booking.AskedFrom, _booking.AskedTo), Is.EqualTo(((DateOnly?)Today, (DateOnly?)Today.AddDays(27))));
    }

    [Test]
    public void ClassSchedule_ShowsThePeriodItAsksFor()
    {
        // Arrange
        _booking.ClassSessions = [];

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert
        Assert.That(Text(cut.Find(".schedule-period")), Is.EqualTo("01-12-2026 – 28-12-2026"));
    }

    [Test]
    public void ClassSchedule_OnTheDefaultPeriod_ShowsNoPreviousWeekLink()
    {
        // Act: there is nothing before today
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert
        Assert.That(cut.FindAll("a.schedule-previous"), Is.Empty);
        Assert.That(Text(cut.Find("a.schedule-next")), Is.EqualTo("Næste uge"));
    }

    [Test]
    public void ClassSchedule_NextWeekLink_MovesThePeriodAWeekForwardAndKeepsTheFilter()
    {
        // Arrange
        Services.GetRequiredService<NavigationManager>().NavigateTo($"hold?centerId={Odense}&classTypeId={Yoga}");

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert
        Assert.That(cut.Find("a.schedule-next").GetAttribute("href"), Is.EqualTo($"hold?from=2026-12-08&centerId={Odense}&classTypeId={Yoga}"));
    }

    [Test]
    public void ClassSchedule_WithAMovedPeriod_MovesItAWeekBackToToday()
    {
        // Arrange
        Services.GetRequiredService<NavigationManager>().NavigateTo("hold?from=2026-12-08");

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("a.schedule-previous").GetAttribute("href"), Is.EqualTo("hold?from=2026-12-01"));
            Assert.That(cut.Find("a.schedule-next").GetAttribute("href"), Is.EqualTo("hold?from=2026-12-15"));
        });
    }

    [Test]
    public void ClassSchedule_TheFilter_KeepsThePeriod()
    {
        // Arrange
        Services.GetRequiredService<NavigationManager>().NavigateTo("hold?from=2026-12-08");

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert
        Assert.That(cut.Find("form input[name=from]").GetAttribute("value"), Is.EqualTo("2026-12-08"));
    }

    [Test]
    public void ClassSchedule_TheDetailsLink_KeepsThePeriod()
    {
        // Arrange (#1105): a later period; opening a row must not jump back to today
        ClassSessionResponse session = Session();
        _booking.ClassSessions = [session];
        Services.GetRequiredService<NavigationManager>().NavigateTo("hold?from=2026-12-08");

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert
        Assert.That(
            cut.Find("a.show-details").GetAttribute("href"),
            Is.EqualTo($"/hold?from=2026-12-08&vis={session.Id}#hold-{session.Id}"));
    }

    private static ClassSessionResponse Session()
    {
        return new ClassSessionResponse(
            Guid.NewGuid(), Aarhus, "FitLife Aarhus", Spinning, "Spinning", "Louise",
            new DateTimeOffset(2026, 12, 8, 17, 30, 0, TimeSpan.Zero), 60, 20, 5, IsCancelled: false);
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
