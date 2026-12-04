using AngleSharp.Dom;
using Bunit;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Components.Pages.Booking;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// A Hold on <c>/hold</c> opens to its Holdoplysninger (#1105): a link in the row opens and closes a details row with a
/// picture of the Instruktør, and the row's buttons keep working. The details come from the schedule's own answer.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class ClassScheduleDetailsTests : BunitContext
{
    private static readonly Guid Aarhus = new("6a0c3f4e-1b2d-4c5e-8f90-1a2b3c4d5e01");
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 17, 30, 0, TimeSpan.FromHours(1));

    private readonly FakeBookingClient _booking = new();

    public ClassScheduleDetailsTests()
    {
        Services.AddSingleton<IBookingClient>(_booking);
        Services.AddSingleton(TimeProvider.System);
    }

    [Test]
    public void ClassSchedule_AClosedHold_LinksToItsHoldoplysningerAndSaysItIsClosed()
    {
        // Arrange
        ClassSessionResponse session = Session();
        _booking.ClassSessions = [session];

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert (#1105): a link, so a click or Enter opens the row; aria-expanded says it is closed; the row carries
        // the anchor the link returns to, and no details are on the page
        IElement link = cut.Find("a.show-details");
        Assert.Multiple(() =>
        {
            Assert.That(link.GetAttribute("href"), Is.EqualTo($"/hold?vis={session.Id}#hold-{session.Id}"));
            Assert.That(link.GetAttribute("aria-expanded"), Is.EqualTo("false"));
            Assert.That(AccessibleName.Of(link), Is.EqualTo("Vis holdoplysninger Spinning 01-12-2026 17:30"));
            Assert.That(cut.Find($"tr#hold-{session.Id}").LocalName, Is.EqualTo("tr"));
            Assert.That(cut.FindAll("tr.holdoplysninger"), Is.Empty);
        });
    }

    [Test]
    public void ClassSchedule_AHoldThatIsOpen_ShowsTheHoldoplysningerAndTheInstructorPicture()
    {
        // Arrange: the row the link opens
        ClassSessionResponse session = Session();
        _booking.ClassSessions = [session];
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/hold?vis={session.Id}");

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert (#1105): the holdoplysninger, the picture as the name's initials, and no call the page didn't already make
        IElement details = cut.Find("tr.holdoplysninger");
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("a.show-details").GetAttribute("aria-expanded"), Is.EqualTo("true"));
            Assert.That(AccessibleName.Of(cut.Find("a.show-details")), Is.EqualTo("Skjul holdoplysninger Spinning 01-12-2026 17:30"));
            Assert.That(cut.Find("tr.holdoplysninger td").GetAttribute("colspan"), Is.EqualTo("6"));
            Assert.That(Joined(details.QuerySelectorAll("dt")), Is.EqualTo("Center | Holdtype | Instruktør | Starttid | Varighed | Ledige pladser"));
            Assert.That(Joined(details.QuerySelectorAll("dd")), Is.EqualTo("FitLife Aarhus | Spinning | Louise | 01-12-2026 17:30 | 60 minutter | 5"));
            Assert.That(Text(cut.Find("tr.holdoplysninger .instructor-picture")), Is.EqualTo("L"));
            Assert.That(cut.Find("tr.holdoplysninger .instructor-picture").GetAttribute("aria-hidden"), Is.EqualTo("true"));
            Assert.That(cut.Find("a.show-details").GetAttribute("aria-controls"), Is.EqualTo(details.Id));
            Assert.That(_booking.Calls, Is.EqualTo(1), "the details show the answer the page already fetched");
        });
    }

    [Test]
    public void ClassSchedule_TheOpenHold_ClosesAgainWhenItsLinkIsFollowed()
    {
        // Arrange: the open row's link is the same page without vis
        ClassSessionResponse session = Session();
        _booking.ClassSessions = [session];
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/hold?vis={session.Id}");

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert
        Assert.That(cut.Find("a.show-details").GetAttribute("href"), Is.EqualTo($"/hold#hold-{session.Id}"));
    }

    [Test]
    public void ClassSchedule_OnlyTheHoldThatWasOpened_ShowsItsDetails()
    {
        // Arrange: two holds, the second one's link followed
        ClassSessionResponse first = Session();
        ClassSessionResponse second = Session() with
        {
            ClassTypeName = "Yoga",
            InstructorName = "Henrik",
            StartTime = Start.AddHours(2),
        };
        _booking.ClassSessions = [first, second];
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/hold?vis={second.Id}");

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("tr.holdoplysninger"), Has.Count.EqualTo(1));
            Assert.That(cut.Find($"tr.holdoplysninger#holdoplysninger-{second.Id}"), Is.Not.Null);
            Assert.That(cut.Find($"tr#hold-{second.Id} a.show-details").GetAttribute("aria-expanded"), Is.EqualTo("true"));
            Assert.That(cut.Find($"tr#hold-{first.Id} a.show-details").GetAttribute("aria-expanded"), Is.EqualTo("false"));
        });
    }

    [Test]
    public void ClassSchedule_TheDetailsLink_KeepsTheFilterChosen()
    {
        // Arrange: a filtered page; following the link must not drop the filter
        ClassSessionResponse session = Session();
        _booking.ClassSessions = [session];
        Guid centerId = session.CenterId;
        Guid classTypeId = session.ClassTypeId;
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/hold?centerId={centerId}&classTypeId={classTypeId}");

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert
        Assert.That(
            cut.Find("a.show-details").GetAttribute("href"),
            Is.EqualTo($"/hold?centerId={centerId}&classTypeId={classTypeId}&vis={session.Id}#hold-{session.Id}"));
    }

    [Test]
    public void ClassSchedule_WithAHoldOpen_BookStillWorks()
    {
        // Arrange (#1105, #207)
        LoggedIn();
        ClassSessionResponse session = Session();
        _booking.ClassSessions = [session];
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/hold?vis={session.Id}");
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Act: the open row's own "Book"
        cut.Find("form.book").Submit();

        // Assert: the details row spans the logged-in row's seven cells too, and the booking went through
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Reserved, Is.EqualTo(new[] { session.Id }));
            Assert.That(Text(cut, "[role=status]"), Is.EqualTo("Du har en plads på holdet."));
            Assert.That(cut.Find("tr.holdoplysninger td").GetAttribute("colspan"), Is.EqualTo("7"));
        });
    }

    [Test]
    public void ClassSchedule_WithAHoldOpen_SkrivPaaVentelisteStillWorks()
    {
        // Arrange (#1105, #207)
        LoggedIn();
        ClassSessionResponse session = Session() with { FreeSeats = 0 };
        _booking.ClassSessions = [session];
        _booking.JoinAnswer = ClientResult.Ok<int?>(2);
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/hold?vis={session.Id}");
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Act: the open row's own "Skriv på venteliste"
        cut.Find("form.join-waitlist").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Joined, Is.EqualTo(new[] { session.Id }));
            Assert.That(Text(cut, "[role=status]"), Is.EqualTo("Du står på ventelisten som nummer 2."));
        });
    }

    [TestCase("Louise", "L")]
    [TestCase("Anne Marie", "AM")]
    [TestCase("Bo", "B")]
    public void ClassSchedule_TheInstructorPicture_ShowsTheInitialsOfTheName(string instructor, string initials)
    {
        // Arrange (#1105): Booking knows only the Instruktør's name, so the picture is its initials
        ClassSessionResponse session = Session() with { InstructorName = instructor };
        _booking.ClassSessions = [session];
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/hold?vis={session.Id}");

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert
        Assert.That(Text(cut.Find(".instructor-picture")), Is.EqualTo(initials));
    }

    private void LoggedIn()
    {
        AddAuthorization().SetAuthorized("medlem@fitlife.test");
    }

    private static ClassSessionResponse Session()
    {
        return new ClassSessionResponse(
            Guid.NewGuid(), Aarhus, "FitLife Aarhus", Guid.NewGuid(), "Spinning", "Louise", Start, 60, 20, FreeSeats: 5, IsCancelled: false);
    }

    private static string Joined(IEnumerable<IElement> elements)
    {
        return string.Join(" | ", elements.Select(Text));
    }

    private static string Text(IElement element)
    {
        return element.TextContent.Trim();
    }

    private static string Text(IRenderedComponent<ClassSchedule> cut, string selector)
    {
        return cut.Find(selector).TextContent.Trim();
    }
}
