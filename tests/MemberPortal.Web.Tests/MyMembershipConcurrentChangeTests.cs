using System.Net;
using Bunit;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages.Membership;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// Membership's 409 <c>ConcurrentChange</c> (#945) on <c>/mit-medlemskab</c> is a sentence about the membership, not Booking's
/// sentence about the class session (#1095). Booking's own answer keeps its sentence in <c>ClassScheduleBookingTests</c>.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class MyMembershipConcurrentChangeTests : BunitContext
{
    private const string MembershipSentence = "Dit medlemskab blev ændret imens. Prøv igen.";

    private readonly FakeMembershipClient _membership = new();

    public MyMembershipConcurrentChangeTests()
    {
        Services.AddSingleton<IMembershipClient>(_membership);
        Services.AddSingleton<INameVisibilityClient>(new FakeNameVisibilityClient());
        Services.AddSingleton(TimeProvider.System);
    }

    [Test]
    public void MyMembership_WhenThePaymentLosesAConcurrentSave_ShowsASentenceAboutTheMembership()
    {
        // Arrange
        _membership.MyMembership = Membership("PaymentMissing");
        _membership.PaymentAnswer = ConcurrentChange<MyMembershipResponse>();
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Act
        cut.Find("form.pay").Submit();

        // Assert
        Assert.That(AlertText(cut), Is.EqualTo(MembershipSentence));
    }

    [Test]
    public void MyMembership_WhenThePauseLosesAConcurrentSave_ShowsASentenceAboutTheMembership()
    {
        // Arrange
        _membership.MyMembership = Membership("Active");
        _membership.PauseAnswer = ConcurrentChange<MyMembershipResponse>();
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Act
        cut.Find("#pause-from-month").Change("2026-12-01");
        cut.Find("#pause-months").Change("1");
        cut.Find("form.pause").Submit();

        // Assert
        Assert.That(AlertText(cut), Is.EqualTo(MembershipSentence));
    }

    [Test]
    public void MyMembership_WhenEndingThePauseLosesAConcurrentSave_ShowsASentenceAboutTheMembership()
    {
        // Arrange
        _membership.MyMembership = Membership("Paused");
        _membership.EndPauseAnswer = ConcurrentChange<MyMembershipResponse>();
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Act
        cut.Find("form.end-pause").Submit();

        // Assert
        Assert.That(AlertText(cut), Is.EqualTo(MembershipSentence));
    }

    [Test]
    public void MyMembership_WhenTheCancellationLosesAConcurrentSave_ShowsASentenceAboutTheMembership()
    {
        // Arrange
        _membership.MyMembership = Membership("Active");
        _membership.CancellationAnswer = ConcurrentChange<DateOnly>();
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();
        cut.Find("form.cancel-membership").Submit();

        // Act
        cut.Find("form.confirm-cancellation").Submit();

        // Assert
        Assert.That(AlertText(cut), Is.EqualTo(MembershipSentence));
    }

    private static string AlertText(IRenderedComponent<MyMembership> cut)
    {
        return cut.Find("[role=alert]").TextContent.Trim();
    }

    private static ClientResult<T> ConcurrentChange<T>()
    {
        return ClientResult.Problem<T>(HttpStatusCode.Conflict, "ConcurrentChange");
    }

    private static MyMembershipResponse Membership(string status)
    {
        return new MyMembershipResponse(Guid.NewGuid(), "Standard", status, IsActive: true, new DateOnly(2026, 11, 3));
    }
}
