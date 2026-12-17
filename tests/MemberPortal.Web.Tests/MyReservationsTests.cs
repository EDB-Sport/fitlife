using AngleSharp.Dom;
using Bunit;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages.Booking;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The member's reservations and waitlist entries at <c>/mine-hold</c> (#208, #1104): "Afmeld" and "Forlad ventelisten" are
/// buttons of two always-rendered forms; their posts are tested through the real pipeline in the integration tests.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed partial class MyReservationsTests : BunitContext
{
    private static readonly Guid Yoga = new("0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90");
    private static readonly Guid Spinning = new("1c7a6e8f-3a1d-4c9f-8b62-7e3a5d2f8b01");
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 17, 30, 0, TimeSpan.FromHours(1)); // 17:30 Danish time (#1336)

    private readonly FakeBookingClient _booking = new();
    private readonly FakeOtherMembersClient _others = new();
    private readonly FakeNameVisibilityClient _names = new();

    public MyReservationsTests()
    {
        Services.AddSingleton<IBookingClient>(_booking);
        Services.AddSingleton<IOtherMembersClient>(_others);
        Services.AddSingleton<INameVisibilityClient>(_names);
        AddAuthorization().SetAuthorized("medlem@fitlife.test");
    }

    [Test]
    public void MyReservations_WithReservations_ShowsThemWithAfmeld()
    {
        // Arrange
        _booking.MyReservations = new MyReservationsResponse([new MyReservationResponse(Yoga, "Yoga", "Odense", Start)], []);

        // Act
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Assert: the day is the group's heading (#972), the row has the time
        string row = cut.Find(".reservations li").TextContent;
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("h1").TextContent, Is.EqualTo("Mine hold"));
            Assert.That(cut.Find(".reservation-day h3").TextContent, Is.EqualTo("01-12-2026"));
            Assert.That(row, Does.Contain("Yoga").And.Contain("Odense").And.Contain("17:30"));
            Assert.That(AccessibleName.VisibleOf(cut.Find(".reservations button")), Is.EqualTo("Afmeld"));
        });
    }

    [Test]
    public void MyReservations_EachButton_NamesItsRowInVisuallyHiddenText()
    {
        // Arrange: two reservations and a waitlist entry, so each button's row differs
        _booking.MyReservations = new MyReservationsResponse(
            [
                new MyReservationResponse(Yoga, "Yoga", "Odense", Start),
                new MyReservationResponse(Spinning, "Spinning", "Vejle", Start.AddHours(2)),
            ],
            [new MyWaitlistEntryResponse(Spinning, "Spinning", "Vejle", Start, 1)]);

        // Act
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Assert: a screen reader reads the row's class type and start after the button's visible text (WCAG 2.5.3)
        IReadOnlyList<IElement> afmeld = cut.FindAll(".reservations button");
        IElement forlad = cut.Find(".waitlist-entries button");
        Assert.Multiple(() =>
        {
            Assert.That(AccessibleName.Of(afmeld[0]), Is.EqualTo("Afmeld Yoga 01-12-2026 17:30"));
            Assert.That(AccessibleName.Of(afmeld[1]), Is.EqualTo("Afmeld Spinning 01-12-2026 19:30"));
            Assert.That(AccessibleName.Of(forlad), Is.EqualTo("Forlad ventelisten Spinning 01-12-2026 17:30"));
            Assert.That(afmeld[0].FirstChild?.TextContent, Is.EqualTo("Afmeld"), "the visible text comes first");
        });
    }

    [Test]
    public void MyReservations_GroupsTheReservationsByDay()
    {
        // Arrange: two class sessions on the first day and one on the next, as Booking sends them, by start time
        _booking.MyReservations = new MyReservationsResponse(
            [
                new MyReservationResponse(Yoga, "Yoga", "Odense", Start),
                new MyReservationResponse(Guid.NewGuid(), "Pilates", "Odense", Start.AddHours(2)),
                new MyReservationResponse(Spinning, "Spinning", "Vejle", Start.AddDays(1)),
            ],
            []);

        // Act
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Assert
        string days = string.Join(" | ", cut.FindAll(".reservation-day").Select(day => $"{day.QuerySelector("h3")?.TextContent} ({day.QuerySelectorAll("li").Length})"));
        Assert.Multiple(() =>
        {
            Assert.That(days, Is.EqualTo("01-12-2026 (2) | 02-12-2026 (1)"));
            Assert.That(string.Join(" | ", cut.FindAll(".reservations li time").Select(time => time.TextContent)), Is.EqualTo("17:30 | 19:30 | 17:30"));
            Assert.That(cut.FindAll(".reservations .chip-booked").Select(chip => chip.TextContent), Is.All.EqualTo("Tilmeldt"));
        });
    }

    [Test]
    public void MyReservations_WithWaitlistEntries_ShowsThePosition()
    {
        // Arrange
        _booking.MyReservations = new MyReservationsResponse([], [new MyWaitlistEntryResponse(Spinning, "Spinning", "Vejle", Start, 2)]);

        // Act
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find(".waitlist-entries li").TextContent, Does.Contain("Spinning").And.Contain("Nummer 2 på ventelisten"));
            Assert.That(AccessibleName.VisibleOf(cut.Find(".waitlist-entries button")), Is.EqualTo("Forlad ventelisten"));
        });
    }

    [Test]
    public void MyReservations_AWaitlistEntry_ShowsItsNumberAsAChip()
    {
        // Arrange
        _booking.MyReservations = new MyReservationsResponse([], [new MyWaitlistEntryResponse(Spinning, "Spinning", "Vejle", Start, 2)]);

        // Act
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Assert: the status is a word in a chip, never colour alone
        Assert.That(cut.Find(".waitlist-entries .chip-waitlist").TextContent, Is.EqualTo("Nummer 2 på ventelisten"));
    }

    [Test]
    public void MyReservations_WithNothing_ShowsTheEmptySentences()
    {
        // Act
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Assert
        Assert.That(cut.Markup, Does.Contain(MyReservations.NoReservationsSentence).And.Contain(MyReservations.NoWaitlistEntriesSentence));
    }

    [Test]
    public void MyReservations_WhenTheCallFails_ShowsTheSentence()
    {
        // Arrange
        _booking.MyReservationsFailure = new BookingUnavailableException("Booking can't be reached.");

        // Act
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Assert
        Assert.That(cut.Find(".alert-danger").TextContent, Is.EqualTo(MyReservations.UnavailableSentence));
    }

    [Test]
    public void MyReservations_WhenBookingAnswers403_ShowsTheNotAMemberSentence()
    {
        // Arrange: a staff-only account, without the role Medlem
        _booking.MyReservationsFailure = new BookingForbiddenException("Booking answered 403.");

        // Act
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Assert
        Assert.That(cut.Find(".alert-danger").TextContent, Is.EqualTo(MyReservations.NotAMemberSentence));
    }

    [Test]
    public void MyReservations_EachButton_PostsItsClassSessionIdToTheAlwaysRenderedForm()
    {
        // Arrange: the forms are on every page, so a POST for an item that is gone still finds its form (#208)
        _booking.MyReservations = new MyReservationsResponse(
            [new MyReservationResponse(Yoga, "Yoga", "Odense", Start)],
            [new MyWaitlistEntryResponse(Spinning, "Spinning", "Vejle", Start, 1)]);

        // Act
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Assert
        AngleSharp.Dom.IElement afmeld = cut.Find(".reservations button");
        AngleSharp.Dom.IElement forlad = cut.Find(".waitlist-entries button");
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("form.cancel-reservation").Id, Is.EqualTo(MyReservations.CancelFormName));
            Assert.That(cut.Find("form.leave-waitlist").Id, Is.EqualTo(MyReservations.LeaveFormName));
            Assert.That(afmeld.GetAttribute("form"), Is.EqualTo(MyReservations.CancelFormName));
            Assert.That(afmeld.GetAttribute("value"), Is.EqualTo(Yoga.ToString()));
            Assert.That(forlad.GetAttribute("form"), Is.EqualTo(MyReservations.LeaveFormName));
            Assert.That(forlad.GetAttribute("value"), Is.EqualTo(Spinning.ToString()));
        });
    }

    [Test]
    public void MyReservations_WhenTheListFails_StillHasBothForms()
    {
        // Arrange
        _booking.MyReservationsFailure = new BookingUnavailableException("Booking can't be reached.");

        // Act
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Assert
        Assert.That(cut.FindAll("form.cancel-reservation, form.leave-waitlist"), Has.Count.EqualTo(2));
    }

    [Test]
    public void MyReservations_EachReservation_LinksToWhoElseIsOnTheClassSession()
    {
        // Arrange
        _booking.MyReservations = new MyReservationsResponse([new MyReservationResponse(Yoga, "Yoga", "Odense", Start)], []);

        // Act
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Assert: nobody is looked up before the link is followed
        IElement link = cut.Find(".reservations a.show-others");
        Assert.Multiple(() =>
        {
            Assert.That(AccessibleName.Of(link), Is.EqualTo("Vis andre på holdet Yoga 01-12-2026 17:30"));
            Assert.That(link.GetAttribute("href"), Is.EqualTo($"/mine-hold?vis={Yoga}#hold-{Yoga}"));
            Assert.That(cut.Find($"#hold-{Yoga}").LocalName, Is.EqualTo("li"));
            Assert.That(_others.AskedFor, Is.Empty);
        });
    }

    [Test]
    public void MyReservations_WithTheLinkFollowed_ShowsTheOthersOnThatClassSessionOnly()
    {
        // Arrange
        _booking.MyReservations = new MyReservationsResponse(
            [
                new MyReservationResponse(Yoga, "Yoga", "Odense", Start),
                new MyReservationResponse(Spinning, "Spinning", "Vejle", Start.AddHours(2)),
            ],
            []);
        _others.Answer = [Guid.NewGuid()];
        _names.FirstNames = ["Anna"];
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/mine-hold?vis={Spinning}");

        // Act
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_others.AskedFor, Is.EqualTo(new[] { Spinning }));
            Assert.That(cut.FindAll(".other-members"), Has.Count.EqualTo(1));
            Assert.That(cut.Find($"#hold-{Spinning} .other-members li").TextContent, Is.EqualTo("Anna"));
            Assert.That(AccessibleName.VisibleOf(cut.Find($"#hold-{Spinning} a.show-others")), Is.EqualTo("Skjul andre på holdet"));
            Assert.That(cut.Find($"#hold-{Spinning} a.show-others").GetAttribute("href"), Is.EqualTo($"/mine-hold#hold-{Spinning}"));
        });
    }
}
