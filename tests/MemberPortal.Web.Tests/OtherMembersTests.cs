using Bunit;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages.Booking;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>Who else is on a class session, as a member sees it on <c>/mine-bookinger</c> (#1145).</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class OtherMembersTests : BunitContext
{
    private static readonly Guid SessionId = new("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Anna = new("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly Guid Bo = new("bbbbbbbb-2222-4222-8222-222222222222");
    private static readonly Guid Carl = new("cccccccc-3333-4333-8333-333333333333");

    private readonly FakeOtherMembersClient _booking = new();
    private readonly FakeNameVisibilityClient _membership = new();

    public OtherMembersTests()
    {
        Services.AddSingleton<IOtherMembersClient>(_booking);
        Services.AddSingleton<INameVisibilityClient>(_membership);
    }

    [Test]
    public void OtherMembers_ShowsTheFirstNames()
    {
        // Arrange
        _booking.Answer = [Anna, Bo];
        _membership.FirstNames = ["Anna", "Bo"];

        // Act
        IRenderedComponent<OtherMembers> cut = RenderOthers();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(string.Join(" | ", cut.FindAll("li").Select(row => row.TextContent)), Is.EqualTo("Anna | Bo"));
            Assert.That(cut.FindAll("p"), Is.Empty);
            Assert.That(_booking.AskedFor, Is.EqualTo(new[] { SessionId }));
            Assert.That(_membership.AskedFor, Is.EqualTo(new[] { Anna, Bo }));
        });
    }

    [TestCase(2, "og 1 anden")]
    [TestCase(3, "og 2 andre")]
    public void OtherMembers_WhenSomeHideTheirName_ShowsHowManyMore(int others, string expected)
    {
        // Arrange
        _booking.Answer = [.. Enumerable.Range(0, others).Select(_ => Guid.NewGuid())];
        _membership.FirstNames = ["Anna"];

        // Act
        IRenderedComponent<OtherMembers> cut = RenderOthers();

        // Assert
        Assert.That(string.Join(" | ", cut.FindAll("li").Select(row => row.TextContent)), Is.EqualTo($"Anna | {expected}"));
    }

    [TestCase(1, "1 anden på holdet")]
    [TestCase(2, "2 andre på holdet")]
    public void OtherMembers_WhenAllHideTheirName_ShowsHowMany(int others, string expected)
    {
        // Arrange
        _booking.Answer = [.. Enumerable.Range(0, others).Select(_ => Guid.NewGuid())];

        // Act
        IRenderedComponent<OtherMembers> cut = RenderOthers();

        // Assert
        Assert.That(cut.Find("p").TextContent, Is.EqualTo(expected));
    }

    [Test]
    public void OtherMembers_WhenAlone_SaysSoWithoutAskingForNames()
    {
        // Act
        IRenderedComponent<OtherMembers> cut = RenderOthers();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("p").TextContent, Is.EqualTo("Du er den eneste på holdet indtil videre."));
            Assert.That(_membership.AskedFor, Is.Empty);
        });
    }

    [Test]
    public void OtherMembers_WhenBookingIsUnavailable_ShowsTheSentence()
    {
        // Arrange
        _booking.Failure = new BookingUnavailableException("down");

        // Act
        IRenderedComponent<OtherMembers> cut = RenderOthers();

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo(OtherMembers.UnavailableSentence));
    }

    [Test]
    public void OtherMembers_WhenMembershipIsUnavailable_ShowsTheSentence()
    {
        // Arrange
        _booking.Answer = [Carl];
        _membership.Failure = new MembershipUnavailableException("down");

        // Act
        IRenderedComponent<OtherMembers> cut = RenderOthers();

        // Assert
        Assert.That(cut.Find("[role=alert]").TextContent.Trim(), Is.EqualTo(OtherMembers.UnavailableSentence));
    }

    [Test]
    public void OtherMembers_WhenNotOpen_AsksForNobodyAndShowsNothing()
    {
        // Act
        IRenderedComponent<OtherMembers> cut = RenderOthers(isOpen: false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_booking.AskedFor, Is.Empty);
            Assert.That(cut.Markup.Trim(), Is.Empty);
        });
    }

    private IRenderedComponent<OtherMembers> RenderOthers(bool isOpen = true)
    {
        return Render<OtherMembers>(parameters => parameters
            .Add(component => component.ClassSessionId, SessionId)
            .Add(component => component.IsOpen, isOpen));
    }
}
