using AngleSharp.Dom;
using Bunit;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages.Staff;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>Who is on a class session, as staff see it on <c>/personale/hold</c> (#1024).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class ClassSessionParticipantsTests : BunitContext
{
    private static readonly Guid SessionId = new("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Anna = new("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly Guid Nameless = new("bbbbbbbb-2222-4222-8222-222222222222");
    private static readonly Guid Bo = new("cccccccc-3333-4333-8333-333333333333");

    private readonly FakeBookingClient _booking = new();
    private readonly FakeMembershipClient _membership = new();

    public ClassSessionParticipantsTests()
    {
        Services.AddSingleton<IBookingClient>(_booking);
        Services.AddSingleton<IMembershipClient>(_membership);
        _booking.Participants = new ParticipantsResponse(
            [new ParticipantReservationResponse(Anna), new ParticipantReservationResponse(Nameless)],
            [new ParticipantWaitlistEntryResponse(Bo, 1)]);
        _membership.Names[Anna] = "Anna Holm";
        _membership.Names[Bo] = "Bo Lund";
    }

    [Test]
    public void Participants_ShowsTheNamesWithAReservation_AndAMemberWithoutAName()
    {
        // Act
        IRenderedComponent<ClassSessionParticipants> cut = RenderParticipants();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find(".reservations h3").TextContent, Is.EqualTo("Tilmeldinger"));
            Assert.That(cut.Find(".reservations .chip").TextContent, Is.EqualTo("2"));
            Assert.That(Rows(cut, ".reservations li"), Is.EqualTo<string[]>(["Anna Holm", "Medlem uden navn"]));
            Assert.That(_booking.ParticipantsAskedFor, Is.EqualTo(new[] { SessionId }));
        });
    }

    [Test]
    public void Participants_ShowsTheWaitlistInOrder()
    {
        // Act
        IRenderedComponent<ClassSessionParticipants> cut = RenderParticipants();

        // Assert
        Assert.That(cut.Find(".waitlist h3").TextContent, Is.EqualTo("Venteliste"));
        Assert.That(Rows(cut, ".waitlist li"), Is.EqualTo<string[]>(["1 Bo Lund"]));
    }

    [Test]
    public void Participants_WithoutAWaitlist_ShowsNoWaitlist()
    {
        // Arrange
        _booking.Participants = _booking.Participants with { WaitlistEntries = [] };

        // Act
        IRenderedComponent<ClassSessionParticipants> cut = RenderParticipants();

        // Assert
        Assert.That(cut.FindAll(".waitlist"), Is.Empty);
    }

    [Test]
    public void Participants_WithoutReservations_ShowsTheEmptySentence()
    {
        // Arrange
        _booking.Participants = new ParticipantsResponse([], []);

        // Act
        IRenderedComponent<ClassSessionParticipants> cut = RenderParticipants();

        // Assert
        Assert.That(cut.Find(".reservations p.text-muted").TextContent, Is.EqualTo("Ingen er tilmeldt endnu."));
    }

    [Test]
    public void Participants_WhenBookingIsUnavailable_ShowsTheSentence()
    {
        // Arrange
        _booking.ParticipantsFailure = new BookingUnavailableException("down");

        // Act
        IRenderedComponent<ClassSessionParticipants> cut = RenderParticipants();

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo("Vi kan ikke hente tilmeldingerne lige nu. Prøv igen om lidt."));
    }

    [Test]
    public void Participants_WhenMembershipIsUnavailable_ShowsTheSentence()
    {
        // Arrange
        _membership.NamesFailure = new MembershipUnavailableException("down");

        // Act
        IRenderedComponent<ClassSessionParticipants> cut = RenderParticipants();

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo("Vi kan ikke hente tilmeldingerne lige nu. Prøv igen om lidt."));
    }

    private IRenderedComponent<ClassSessionParticipants> RenderParticipants()
    {
        return Render<ClassSessionParticipants>(parameters => parameters.Add(component => component.ClassSessionId, SessionId));
    }

    private static List<string> Rows(IRenderedComponent<IComponent> cut, string selector)
    {
        return [.. cut.FindAll(selector).Select(row => string.Join(' ', row.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))];
    }
}
