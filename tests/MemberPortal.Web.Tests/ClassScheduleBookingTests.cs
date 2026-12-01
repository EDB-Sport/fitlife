using System.Net;
using AngleSharp.Dom;
using Bunit;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Components.Pages.Booking;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// A logged-in member reserves a seat or joins the waitlist from <c>/hold</c> (#207). Booking decides; the page shows the
/// answer as a sentence, never the service's text or <c>code</c>.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class ClassScheduleBookingTests : BunitContext
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 17, 30, 0, TimeSpan.FromHours(1));

    private readonly FakeBookingClient _booking = new();

    public ClassScheduleBookingTests()
    {
        Services.AddSingleton<IBookingClient>(_booking);
    }

    [Test]
    public void ClassSchedule_WhenLoggedInWithFreeSeats_ShowsBook()
    {
        // Arrange
        LoggedIn();
        _booking.ClassSessions = [Session(freeSeats: 3)];

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert
        Assert.That(Buttons(cut), Is.EqualTo("Book"));
    }

    [Test]
    public void ClassSchedule_WhenLoggedInOnAFullClassSession_ShowsSkrivPaaVentelisteAndNoBook()
    {
        // Arrange
        LoggedIn();
        _booking.ClassSessions = [Session(freeSeats: 0)];

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert
        Assert.That(Buttons(cut), Is.EqualTo("Skriv på venteliste"));
    }

    [Test]
    public void ClassSchedule_WhenLoggedInOnACancelledClassSession_ShowsNoButton()
    {
        // Arrange
        LoggedIn();
        _booking.ClassSessions = [Session(freeSeats: 0) with { IsCancelled = true }];

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert
        Assert.That(cut.FindAll("table button"), Is.Empty);
    }

    [Test]
    public void ClassSchedule_WhenNotLoggedIn_ShowsTheLogInLinkAndNoButtons()
    {
        // Arrange
        AddAuthorization();
        _booking.ClassSessions = [Session(freeSeats: 3), Session(freeSeats: 0)];

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert
        IElement link = cut.Find("a.log-in-to-book");
        Assert.Multiple(() =>
        {
            Assert.That((link.TextContent.Trim(), link.GetAttribute("href")), Is.EqualTo(("Log ind for at booke", "/log-ind")));
            Assert.That(cut.FindAll("table button"), Is.Empty);
        });
    }

    [Test]
    public void ClassSchedule_WhenLoggedIn_ShowsNoLogInLink()
    {
        // Arrange
        LoggedIn();
        _booking.ClassSessions = [Session(freeSeats: 3)];

        // Act
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Assert
        Assert.That(cut.FindAll("a.log-in-to-book"), Is.Empty);
    }

    [Test]
    public void ClassSchedule_WhenBookIsAccepted_ReservesThatClassSessionAndFetchesTheScheduleAgain()
    {
        // Arrange: two class sessions, so the test sees that the second one's button books the second one
        LoggedIn();
        ClassSessionResponse second = Session(freeSeats: 2);
        _booking.ClassSessions = [Session(freeSeats: 3), second];
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Act
        cut.FindAll("form.book")[1].Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Reserved, Is.EqualTo(new[] { second.Id }));
            Assert.That(Text(cut, "[role=status]"), Is.EqualTo("Du har en plads på holdet."));
            Assert.That(_booking.Calls, Is.EqualTo(2), "the schedule is fetched again, so the free seats are today's");
        });
    }

    [Test]
    public void ClassSchedule_WhenJoiningTheWaitlistIsAccepted_ShowsThePosition()
    {
        // Arrange
        LoggedIn();
        ClassSessionResponse full = Session(freeSeats: 0);
        _booking.ClassSessions = [full];
        _booking.JoinAnswer = ClientResult.Ok<int?>(3);
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Act
        cut.Find("form.join-waitlist").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Joined, Is.EqualTo(new[] { full.Id }));
            Assert.That(Text(cut, "[role=status]"), Is.EqualTo("Du står på ventelisten som nummer 3."));
        });
    }

    [Test]
    public void ClassSchedule_WhenJoiningTheWaitlistIsAcceptedWithoutAPosition_SaysSoWithoutANumber()
    {
        // Arrange: Booking's 201 has no position until #263 adds it
        LoggedIn();
        _booking.ClassSessions = [Session(freeSeats: 0)];
        _booking.JoinAnswer = ClientResult.Ok<int?>(null);
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Act
        cut.Find("form.join-waitlist").Submit();

        // Assert
        Assert.That(Text(cut, "[role=status]"), Is.EqualTo("Du står på ventelisten."));
    }

    [TestCase("ClassSessionFull", "Holdet er fuldt. Du kan skrive dig på ventelisten.")]
    [TestCase("MemberAlreadyHasReservation", "Du har allerede en plads på holdet.")]
    [TestCase("MembershipNotActive", "Dit medlemskab er ikke aktivt.")]
    [TestCase("MembershipUnavailable", "Vi kan ikke tjekke dit medlemskab lige nu. Prøv igen om lidt.")]
    [TestCase("ClassSessionNotFound", "Holdet findes ikke længere.")]
    [TestCase("TooFarAhead", "Du kan tidligst booke 4 uger før holdet starter.")]
    [TestCase("NoSuchCode", "Det lykkedes ikke. Prøv igen om lidt.")]
    public void ClassSchedule_WhenBookIsRejected_ShowsTheSentenceForTheCode(string code, string sentence)
    {
        // Arrange
        LoggedIn();
        _booking.ClassSessions = [Session(freeSeats: 3)];
        _booking.ReserveAnswer = ClientResult.Problem<int?>(HttpStatusCode.Conflict, code);
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Act
        cut.Find("form.book").Submit();

        // Assert: the sentence, never the code, and the schedule still there
        Assert.Multiple(() =>
        {
            Assert.That(Text(cut, "[role=alert]"), Is.EqualTo(sentence));
            Assert.That(cut.Markup, Does.Not.Contain(code));
            Assert.That(cut.FindAll("table"), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void ClassSchedule_WhenJoiningTheWaitlistIsRejected_ShowsTheSentenceForTheCode()
    {
        // Arrange
        LoggedIn();
        _booking.ClassSessions = [Session(freeSeats: 0)];
        _booking.JoinAnswer = ClientResult.Problem<int?>(HttpStatusCode.Forbidden, "MembershipNotActive");
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Act
        cut.Find("form.join-waitlist").Submit();

        // Assert
        Assert.That(Text(cut, "[role=alert]"), Is.EqualTo("Dit medlemskab er ikke aktivt."));
    }

    [Test]
    public void ClassSchedule_WhenBookGetsNoAnswer_ShowsTheGenericSentence()
    {
        // Arrange
        LoggedIn();
        _booking.ClassSessions = [Session(freeSeats: 3)];
        _booking.PostFailure = new BookingUnavailableException("Booking answered 500: System.InvalidOperationException at BookingService");
        IRenderedComponent<ClassSchedule> cut = Render<ClassSchedule>();

        // Act
        cut.Find("form.book").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(Text(cut, "[role=alert]"), Is.EqualTo("Det lykkedes ikke. Prøv igen om lidt."));
            Assert.That(cut.Markup, Does.Not.Contain("InvalidOperationException"));
        });
    }

    private void LoggedIn()
    {
        AddAuthorization().SetAuthorized("medlem@fitlife.test");
    }

    private static ClassSessionResponse Session(int freeSeats)
    {
        return new ClassSessionResponse(
            Guid.NewGuid(), Guid.NewGuid(), "FitLife Aarhus", Guid.NewGuid(), "Spinning", "Louise", Start, 60, 20, freeSeats, IsCancelled: false);
    }

    // The buttons in the schedule's rows, " | " between them
    private static string Buttons(IRenderedComponent<ClassSchedule> cut)
    {
        return string.Join(" | ", cut.FindAll("table button").Select(button => button.TextContent.Trim()));
    }

    private static string Text(IRenderedComponent<ClassSchedule> cut, string selector)
    {
        return cut.Find(selector).TextContent.Trim();
    }
}
