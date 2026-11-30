using Bunit;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Components.Pages.Booking;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The member's reservations and waitlist entries at <c>/mine-bookinger</c> (#208): "Afmeld" cancels a reservation and
/// "Forlad ventelisten" leaves a waitlist. Booking decides; the page shows its answer as a sentence.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class MyReservationsTests : BunitContext
{
    private static readonly Guid Yoga = new("0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90");
    private static readonly Guid Spinning = new("1c7a6e8f-3a1d-4c9f-8b62-7e3a5d2f8b01");
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 17, 30, 0, TimeSpan.Zero);

    private readonly FakeBookingClient _booking = new();

    public MyReservationsTests()
    {
        Services.AddSingleton<IBookingClient>(_booking);
        AddAuthorization().SetAuthorized("medlem@fitlife.test");
    }

    [Test]
    public void MyReservations_WithReservations_ShowsThemWithAfmeld()
    {
        // Arrange
        _booking.MyReservations = new MyReservationsResponse([new MyReservationResponse(Yoga, "Yoga", "Odense", Start)], []);

        // Act
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Assert
        string row = cut.Find(".reservations li").TextContent;
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("h1").TextContent, Is.EqualTo("Mine bookinger"));
            Assert.That(row, Does.Contain("Yoga").And.Contain("Odense").And.Contain("01-12-2026 17:30"));
            Assert.That(cut.Find(".reservations button").TextContent.Trim(), Is.EqualTo("Afmeld"));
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
            Assert.That(cut.Find(".waitlist-entries button").TextContent.Trim(), Is.EqualTo("Forlad ventelisten"));
        });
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
    public void MyReservations_WhenAfmeldSucceeds_ShowsTheConfirmation()
    {
        // Arrange
        _booking.MyReservations = new MyReservationsResponse([new MyReservationResponse(Yoga, "Yoga", "Odense", Start)], []);
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Act
        cut.Find("form.cancel-reservation").Submit();

        // Assert: cancelled, and the list fetched again
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Cancelled, Is.EqualTo(new[] { Yoga }));
            Assert.That(cut.Find(".alert-success").TextContent, Is.EqualTo(MyReservations.CancelledSentence));
            Assert.That(_booking.MyReservationsCalls, Is.EqualTo(2));
        });
    }

    [Test]
    public void MyReservations_WhenAfmeldFindsNoReservation_ShowsTheSentence()
    {
        // Arrange
        _booking.MyReservations = new MyReservationsResponse([new MyReservationResponse(Yoga, "Yoga", "Odense", Start)], []);
        _booking.CancelAnswer = BookingAnswer.Rejected(BookingAnswer.NotFoundCode);
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Act
        cut.Find("form.cancel-reservation").Submit();

        // Assert
        Assert.That(cut.Find(".alert-danger").TextContent, Is.EqualTo(MyReservations.NoReservationSentence));
    }

    [Test]
    public void MyReservations_WhenForladVentelistenSucceeds_ShowsTheConfirmation()
    {
        // Arrange
        _booking.MyReservations = new MyReservationsResponse([], [new MyWaitlistEntryResponse(Spinning, "Spinning", "Vejle", Start, 1)]);
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Act
        cut.Find("form.leave-waitlist").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Left, Is.EqualTo(new[] { Spinning }));
            Assert.That(cut.Find(".alert-success").TextContent, Is.EqualTo(MyReservations.LeftWaitlistSentence));
            Assert.That(_booking.MyReservationsCalls, Is.EqualTo(2));
        });
    }

    [Test]
    public void MyReservations_WhenForladVentelistenFindsNoEntry_ShowsTheSentence()
    {
        // Arrange
        _booking.MyReservations = new MyReservationsResponse([], [new MyWaitlistEntryResponse(Spinning, "Spinning", "Vejle", Start, 1)]);
        _booking.LeaveAnswer = BookingAnswer.Rejected(BookingAnswer.NotFoundCode);
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Act
        cut.Find("form.leave-waitlist").Submit();

        // Assert
        Assert.That(cut.Find(".alert-danger").TextContent, Is.EqualTo(MyReservations.NoWaitlistEntrySentence));
    }

    [Test]
    public void MyReservations_WhenAfmeldIsRejectedWithACode_ShowsTheCodesSentence()
    {
        // Arrange
        _booking.MyReservations = new MyReservationsResponse([new MyReservationResponse(Yoga, "Yoga", "Odense", Start)], []);
        _booking.CancelAnswer = BookingAnswer.Rejected("MembershipUnavailable");
        IRenderedComponent<MyReservations> cut = Render<MyReservations>();

        // Act
        cut.Find("form.cancel-reservation").Submit();

        // Assert
        Assert.That(cut.Find(".alert-danger").TextContent, Is.EqualTo(ErrorSentences.ForCode("MembershipUnavailable")));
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
}
