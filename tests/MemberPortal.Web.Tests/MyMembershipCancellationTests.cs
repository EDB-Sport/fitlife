using System.Net;
using Bunit;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages.Membership;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The page <c>/mit-medlemskab</c>'s cancellation step (#210): the confirmation, the last training day and the
/// sentences for Membership's answers. The status and the other actions are in <see cref="MyMembershipTests"/>.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class MyMembershipCancellationTests : BunitContext
{
    private readonly FakeMembershipClient _membership = new();

    public MyMembershipCancellationTests()
    {
        Services.AddSingleton<IMembershipClient>(_membership);
        Services.AddSingleton<INameVisibilityClient>(new FakeNameVisibilityClient());
        Services.AddSingleton(TimeProvider.System);
    }

    [Test]
    public void MyMembership_WithALastTrainingDay_ShowsIt()
    {
        // Arrange: GET /members/me of a membership cancelled earlier (#249)
        _membership.MyMembership = CancelledMembership(new DateOnly(2027, 1, 31));

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(Text(cut, ".last-training-day"), Is.EqualTo("Sidste træningsdag: 31-01-2027"));
        Assert.That(cut.Markup, Does.Not.Contain("Opsig medlemskab"));
        Assert.That(cut.FindAll("form.cancel-membership"), Is.Empty);
    }

    [Test]
    public void MyMembership_TheCancellationStep_HasNoFieldToFillIn()
    {
        // Arrange
        _membership.MyMembership = Membership("Active");
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Act: the button opens the confirmation, and only that
        OpenCancellation(cut);

        // Assert
        Assert.That(Text(cut, ".cancel-confirmation p"), Is.EqualTo("Vil du opsige dit medlemskab? Der er en måneds opsigelse fra den første i næste måned."));
        Assert.That(cut.FindAll(".cancel-confirmation input:not([type=hidden])"), Is.Empty);
        Assert.That(cut.FindAll(".cancel-confirmation select"), Is.Empty);
        Assert.That(cut.FindAll(".cancel-confirmation textarea"), Is.Empty);
        Assert.That(Text(cut, "form.confirm-cancellation button[type=submit]"), Is.EqualTo("Bekræft opsigelse"));
        Assert.That(cut.Find(".cancel-confirmation a").TextContent.Trim(), Is.EqualTo("Fortryd"));
        Assert.That(cut.Find(".cancel-confirmation a").GetAttribute("href"), Is.EqualTo("/mit-medlemskab"));
        Assert.That(_membership.CancelCalls, Is.Zero);
    }

    [Test]
    public void MyMembership_WhenCancellationIsConfirmed_ShowsTheLastTrainingDay()
    {
        // Arrange
        _membership.MyMembership = Membership("Active");
        _membership.CancellationAnswer = ClientResult.Ok(new DateOnly(2027, 1, 31));
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();
        OpenCancellation(cut);
        _membership.MyMembership = CancelledMembership(new DateOnly(2027, 1, 31));

        // Act
        cut.Find("form.confirm-cancellation").Submit();

        // Assert
        Assert.That(_membership.CancelCalls, Is.EqualTo(1));
        Assert.That(Text(cut, "[role=status]"), Is.EqualTo("Dit medlemskab er opsagt. Sidste træningsdag er 31-01-2027."));
        Assert.That(Text(cut, ".last-training-day"), Is.EqualTo("Sidste træningsdag: 31-01-2027"));
        Assert.That(cut.FindAll("form.cancel-membership"), Is.Empty);
    }

    [Test]
    public void MyMembership_WhenCancellationIsConfirmed_ShowsOpsagtAndOnlyItsActions()
    {
        // Arrange: after the cancellation, GET /members/me answers Cancelled (#895)
        _membership.MyMembership = Membership("Active");
        _membership.CancellationAnswer = ClientResult.Ok(new DateOnly(2027, 1, 31));
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();
        OpenCancellation(cut);
        _membership.MyMembership = CancelledMembership(new DateOnly(2027, 1, 31));

        // Act
        cut.Find("form.confirm-cancellation").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(Text(cut, "#membership-status"), Is.EqualTo("Opsagt"));
            Assert.That(cut.FindAll("form.pause"), Is.Empty);
            Assert.That(cut.FindAll("form.cancel-membership"), Is.Empty);
            Assert.That(cut.FindAll("form.confirm-cancellation"), Is.Empty);
        });
    }

    [Test]
    public void MyMembership_WhenTheMembershipCannotBeReadAfterTheCancellation_ShowsOnlyTheConfirmation()
    {
        // Arrange: the cancellation succeeds, and then Membership can't be reached
        _membership.MyMembership = Membership("Active");
        _membership.CancellationAnswer = ClientResult.Ok(new DateOnly(2027, 1, 31));
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();
        OpenCancellation(cut);
        _membership.Failure = new MembershipUnavailableException("Membership can't be reached.");

        // Act
        cut.Find("form.confirm-cancellation").Submit();

        // Assert: no old status, and nothing that says the cancellation failed
        Assert.Multiple(() =>
        {
            Assert.That(Text(cut, "[role=status]"), Is.EqualTo("Dit medlemskab er opsagt. Sidste træningsdag er 31-01-2027."));
            Assert.That(cut.FindAll("#membership-status"), Is.Empty);
            Assert.That(cut.FindAll("[role=alert]"), Is.Empty);
        });
    }

    [Test]
    public void MyMembership_WhenAlreadyCancelled_ShowsTheSentence()
    {
        // Arrange: Membership's 409 with code MembershipAlreadyCancelled
        _membership.MyMembership = Membership("Active");
        _membership.CancellationAnswer = ClientResult.Problem<DateOnly>(HttpStatusCode.Conflict, "MembershipAlreadyCancelled");
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();
        OpenCancellation(cut);

        // Act
        cut.Find("form.confirm-cancellation").Submit();

        // Assert
        Assert.That(Text(cut, "[role=alert]"), Is.EqualTo("Dit medlemskab er allerede opsagt."));
        Assert.That(Text(cut, "#membership-status"), Is.EqualTo("Aktiv"));
    }

    [Test]
    public void MyMembership_WhenTheCancellationFails_ShowsTheGenericSentence()
    {
        // Arrange
        _membership.MyMembership = Membership("Active");
        _membership.CancellationFailure = new MembershipUnavailableException("Membership can't be reached.");
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();
        OpenCancellation(cut);

        // Act
        cut.Find("form.confirm-cancellation").Submit();

        // Assert
        Assert.That(Text(cut, "[role=alert]"), Is.EqualTo("Det lykkedes ikke. Prøv igen om lidt."));
    }

    private static void OpenCancellation(IRenderedComponent<MyMembership> cut)
    {
        cut.Find("form.cancel-membership").Submit();
    }

    private static MyMembershipResponse Membership(string status)
    {
        return new MyMembershipResponse(Guid.NewGuid(), "Standard", status, IsActive: true, new DateOnly(2026, 11, 3));
    }

    private static MyMembershipResponse CancelledMembership(DateOnly lastTrainingDay)
    {
        return new MyMembershipResponse(Guid.NewGuid(), "Standard", "Cancelled", IsActive: false, new DateOnly(2026, 11, 3), LastTrainingDay: lastTrainingDay);
    }

    private static string Text(IRenderedComponent<MyMembership> cut, string selector)
    {
        return cut.Find(selector).TextContent.Trim();
    }
}
