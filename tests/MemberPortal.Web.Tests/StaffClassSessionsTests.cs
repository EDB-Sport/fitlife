using System.Net;
using AngleSharp.Dom;
using Bunit;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Components.Pages.Staff;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The staff page <c>/personale/hold</c> (#739): a Træner or Admin schedules a class session, moves its start and cancels it.
/// Booking decides; the page shows the answer as a sentence. That only staff get in is in the integration tests, because only
/// the real pipeline reads <c>[Authorize]</c>.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class StaffClassSessionsTests : BunitContext
{
    private static readonly DateTimeOffset Start = new(2026, 12, 3, 17, 30, 0, TimeSpan.FromHours(1));
    private static readonly DateTimeOffset ClockNow = new(2026, 12, 3, 12, 0, 0, TimeSpan.FromHours(1));
    private static readonly Guid AarhusId = new("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly Guid SpinningId = new("bbbbbbbb-2222-4222-8222-222222222222");
    private static readonly ClassSessionResponse Spinning = new(
        new Guid("11111111-1111-4111-8111-111111111111"), AarhusId, "FitLife Aarhus", SpinningId, "Spinning", "Louise", Start, 60, 20, 12, IsCancelled: false);

    private readonly FakeBookingClient _booking = new();

    public StaffClassSessionsTests()
    {
        Services.AddSingleton<IBookingClient>(_booking);
        Services.AddSingleton<TimeProvider>(new FixedClock(ClockNow));
        _booking.ClassSessions = [Spinning];
    }

    [Test]
    public void StaffClassSessions_ShowsTheFormWithTheCentresAndClassTypesOfTheSchedule()
    {
        // Act
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("h1").TextContent, Is.EqualTo("Planlæg hold"));
            Assert.That(Options(cut, "#center"), Is.EqualTo("FitLife Aarhus"));
            Assert.That(Options(cut, "#class-type"), Is.EqualTo("Spinning"));
            Assert.That(cut.FindAll("#instructor, #starts-at, #duration, #capacity"), Has.Count.EqualTo(4));
            Assert.That(cut.Find("form.schedule button[type=submit]").TextContent.Trim(), Is.EqualTo("Planlæg hold"));
        });
    }

    [Test]
    public void StaffClassSessions_TheInputsCarryTheUpperLimits()
    {
        // Act (#1206): the browser refuses a value over the limit before a request
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();
        IElement row = cut.Find("tr.class-session");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("#instructor").GetAttribute("maxlength"), Is.EqualTo("100"));
            Assert.That(cut.Find("#starts-at").GetAttribute("max"), Is.EqualTo("2027-12-03T12:00"));
            Assert.That(cut.Find("#duration").GetAttribute("max"), Is.EqualTo("240"));
            Assert.That(cut.Find("#capacity").GetAttribute("max"), Is.EqualTo("200"));
            Assert.That(row.QuerySelector("form.move input[name=NewStart]")?.GetAttribute("max"), Is.EqualTo("2027-12-03T12:00"));
            Assert.That(row.QuerySelector("form.capacity input[name=NewCapacity]")?.GetAttribute("max"), Is.EqualTo("200"));
        });
    }

    [Test]
    public void StaffClassSessions_ListsTheClassSessionsWithFlytAndAflys()
    {
        // Act
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Assert
        IElement row = cut.Find("tr.class-session");
        Assert.Multiple(() =>
        {
            Assert.That(row.TextContent, Does.Contain("03-12-2026 17:30").And.Contain("Spinning").And.Contain("FitLife Aarhus").And.Contain("Louise"));
            Assert.That(row.QuerySelector("form.move input[name=NewStart]")?.GetAttribute("value"), Is.EqualTo("2026-12-03T17:30"));
            Assert.That(AccessibleName.VisibleOf(Button(row, "form.move")), Is.EqualTo("Flyt"));
            Assert.That(AccessibleName.VisibleOf(Button(row, "form.cancel")), Is.EqualTo("Aflys"));
        });
    }

    [Test]
    public void StaffClassSessions_TwoRows_EveryButtonAndInputLabel_NamesItsRow()
    {
        // Arrange: two class sessions, so each row's buttons read differently
        ClassSessionResponse yoga = Spinning with
        {
            Id = new Guid("22222222-2222-4222-8222-222222222222"),
            ClassTypeName = "Yoga",
            StartTime = Start.AddHours(2),
        };
        _booking.ClassSessions = [Spinning, yoga];

        // Act
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Assert: a screen reader reads the row's class type and start after the button's visible text (WCAG 2.5.3)
        IReadOnlyList<IElement> rows = cut.FindAll("tr.class-session");
        Assert.Multiple(() =>
        {
            Assert.That(AccessibleName.Of(Button(rows[0], "form.move")), Is.EqualTo("Flyt Spinning 03-12-2026 17:30"));
            Assert.That(AccessibleName.Of(Button(rows[0], "form.capacity")), Is.EqualTo("Ret pladser Spinning 03-12-2026 17:30"));
            Assert.That(AccessibleName.Of(Button(rows[0], "form.cancel")), Is.EqualTo("Aflys Spinning 03-12-2026 17:30"));
            Assert.That(AccessibleName.Of(Button(rows[1], "form.move")), Is.EqualTo("Flyt Yoga 03-12-2026 19:30"));
            Assert.That(AccessibleName.Of(Button(rows[1], "form.capacity")), Is.EqualTo("Ret pladser Yoga 03-12-2026 19:30"));
            Assert.That(AccessibleName.Of(Button(rows[1], "form.cancel")), Is.EqualTo("Aflys Yoga 03-12-2026 19:30"));
            Assert.That(rows[0].QuerySelector("form.move label")?.TextContent.Trim(), Is.EqualTo("Ny starttid Spinning 03-12-2026 17:30"));
            Assert.That(rows[0].QuerySelector("form.capacity label")?.TextContent.Trim(), Is.EqualTo("Nye pladser Spinning 03-12-2026 17:30"));
            Assert.That(Button(rows[0], "form.move").FirstChild?.TextContent, Is.EqualTo("Flyt"), "the visible text comes first");
        });
    }

    [Test]
    public void StaffClassSessions_ACancelledClassSession_ShowsAflystAndNoButtons()
    {
        // Arrange
        _booking.ClassSessions = [Spinning with { IsCancelled = true }];

        // Act
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Assert
        IElement row = cut.Find("tr.class-session");
        Assert.Multiple(() =>
        {
            Assert.That(row.TextContent, Does.Contain("Aflyst"));
            Assert.That(row.QuerySelectorAll("form"), Is.Empty);
        });
    }

    [Test]
    public void StaffClassSessions_WhenBookingIsUnavailable_ShowsTheSentence()
    {
        // Arrange
        _booking.Failure = new BookingUnavailableException("down");

        // Act
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo(StaffTexts.Unavailable));
    }

    [Test]
    public void Create_WithAValidForm_ShowsTheConfirmation()
    {
        // Arrange
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();
        FillIn(cut);

        // Act
        cut.Find("form.schedule").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Scheduled, Is.EqualTo(new[] { new ScheduleClassSessionRequest(AarhusId, SpinningId, "Mikkel", new DateTimeOffset(2026, 12, 10, 18, 0, 0, TimeSpan.FromHours(1)), 45, 16) }));
            Assert.That(cut.Find("[role=status]").TextContent, Is.EqualTo(StaffTexts.Scheduled));
        });
    }

    [Test]
    public void Create_WhenBookingRejects_ShowsTheSentence()
    {
        // Arrange
        _booking.StaffAnswer = ClientResult.Problem<int?>(HttpStatusCode.BadRequest, string.Empty);
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();
        FillIn(cut);

        // Act
        cut.Find("form.schedule").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo(StaffTexts.ScheduleRejected));
            Assert.That(cut.FindAll("[role=status]"), Is.Empty);
        });
    }

    [TestCase("CapacityOverLimit", "Der kan højst være 200 pladser på et hold.")]
    [TestCase("DurationOverLimit", "Et hold kan højst vare 240 minutter.")]
    [TestCase("StartTooFarAhead", "Starttiden kan højst være et år frem.")]
    [TestCase("InstructorNameTooLong", "Instruktørens navn kan højst være 100 tegn.")]
    public void Create_WhenBookingRejectsWithALimitCode_ShowsTheCodesSentence(string code, string sentence)
    {
        // Arrange
        _booking.StaffAnswer = ClientResult.Problem<int?>(HttpStatusCode.BadRequest, code);
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();
        FillIn(cut);

        // Act
        cut.Find("form.schedule").Submit();

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo(sentence));
    }

    [Test]
    public void Create_WithoutAnInstructor_DoesNotCallBooking()
    {
        // Arrange
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();
        FillIn(cut);
        cut.Find("#instructor").Change(string.Empty);

        // Act
        cut.Find("form.schedule").Submit();

        // Assert
        Assert.That(_booking.Scheduled, Is.Empty);
    }

    [Test]
    public void Cancel_ShowsTheConfirmation()
    {
        // Arrange
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Act
        cut.Find("tr.class-session form.cancel").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_booking.CancelledClassSessions, Is.EqualTo(new[] { Spinning.Id }));
            Assert.That(cut.Find("[role=status]").TextContent, Is.EqualTo(StaffTexts.Cancelled));
        });
    }

    [TestCase("ClassSessionAlreadyCancelled", "Holdet er allerede aflyst.")]
    [TestCase("ClassSessionStarted", "Holdet er gået i gang og kan ikke ændres.")]
    [TestCase("ClassSessionNotFound", "Holdet findes ikke længere.")]
    [TestCase("ConcurrentChange", "Holdet blev ændret samtidig. Prøv igen.")]
    [TestCase("SomethingNew", "Det lykkedes ikke. Prøv igen om lidt.")]
    public void Cancel_WhenBookingRejects_ShowsTheCodesSentence(string code, string sentence)
    {
        // Arrange
        _booking.StaffAnswer = ClientResult.Problem<int?>(HttpStatusCode.Conflict, code);
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Act
        cut.Find("tr.class-session form.cancel").Submit();

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo(sentence));
    }

    [Test]
    public void Cancel_WhenBookingIsUnavailable_ShowsTheGenericSentence()
    {
        // Arrange
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();
        _booking.PostFailure = new BookingUnavailableException("down");

        // Act
        cut.Find("tr.class-session form.cancel").Submit();

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo(ErrorSentences.Generic));
    }

    [Test]
    public void StaffClassSessions_ShowsAPladserFormWithTheCapacityOnEachClassSession()
    {
        // Act
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Assert
        IElement row = cut.Find("tr.class-session");
        IElement? input = row.QuerySelector("form.capacity input[name=NewCapacity]");
        Assert.Multiple(() =>
        {
            Assert.That(input?.GetAttribute("value"), Is.EqualTo("20"));
            Assert.That(input?.GetAttribute("min"), Is.EqualTo("1"));
            Assert.That(input?.GetAttribute("max"), Is.EqualTo("200"));
            Assert.That(row.QuerySelector($"form.capacity label[for='{input?.Id}']")?.TextContent, Is.EqualTo("Nye pladser Spinning 03-12-2026 17:30"));
            Assert.That(AccessibleName.VisibleOf(Button(row, "form.capacity")), Is.EqualTo("Ret pladser"));
        });
    }

    [Test]
    public void ChangeCapacity_WithoutANumber_ShowsTheSentenceAndDoesNotCallBooking()
    {
        // Arrange
        IRenderedComponent<StaffClassSessions> cut = Render<StaffClassSessions>();

        // Act
        cut.Find("tr.class-session form.capacity").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_booking.CapacityChanges, Is.Empty);
            Assert.That(cut.Find("[role=alert]").TextContent, Is.EqualTo("Pladser skal være mindst 1."));
        });
    }

    [TestCase("CapacityUnderReservations", "Der er flere tilmeldinger end pladser. Vælg mindst lige så mange pladser, som der er tilmeldinger.")]
    [TestCase("CapacityUnderOne", "Pladser skal være mindst 1.")]
    [TestCase("CapacityOverLimit", "Der kan højst være 200 pladser på et hold.")]
    [TestCase("StartTooFarAhead", "Starttiden kan højst være et år frem.")]
    [TestCase("ClassSessionCancelled", "Holdet er allerede aflyst.")]
    [TestCase("ClassSessionStarted", "Holdet er gået i gang og kan ikke ændres.")]
    public void ForCode_OfAChangedCapacity_IsTheCodesSentence(string code, string sentence)
    {
        // Act
        string shown = StaffTexts.ForCode(code);

        // Assert
        Assert.That(shown, Is.EqualTo(sentence));
    }

    // One form's button in a row
    private static IElement Button(IElement row, string form)
    {
        return row.QuerySelector($"{form} button") ?? throw new InvalidOperationException($"Found no button in {form}.");
    }

    // The choices of a select, without its empty first option, joined with " | "
    private static string Options(IRenderedComponent<StaffClassSessions> cut, string select)
    {
        return string.Join(" | ", cut.FindAll($"{select} option").Where(option => !string.IsNullOrEmpty(option.GetAttribute("value"))).Select(option => option.TextContent.Trim()));
    }

    private static void FillIn(IRenderedComponent<StaffClassSessions> cut)
    {
        cut.Find("#center").Change(AarhusId.ToString());
        cut.Find("#class-type").Change(SpinningId.ToString());
        cut.Find("#instructor").Change("Mikkel");
        cut.Find("#starts-at").Change("2026-12-10T18:00");
        cut.Find("#duration").Change("45");
        cut.Find("#capacity").Change("16");
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }
    }
}
