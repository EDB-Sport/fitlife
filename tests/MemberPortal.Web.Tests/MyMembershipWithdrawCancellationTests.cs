using System.Net;
using Bunit;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages.Membership;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The page <c>/mit-medlemskab</c> takes a cancellation back (#1292): the button shows only while the membership is
/// Opsagt, it opens a confirmation, and the page shows Membership's answer. Cancelling is in
/// <see cref="MyMembershipCancellationTests"/>.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class MyMembershipWithdrawCancellationTests : BunitContext
{
    private static readonly DateOnly LastTrainingDay = new(2027, 1, 31);

    private readonly FakeMembershipClient _membership = new();

    public MyMembershipWithdrawCancellationTests()
    {
        Services.AddSingleton<IMembershipClient>(_membership);
        Services.AddSingleton<INameVisibilityClient>(new FakeNameVisibilityClient());
        Services.AddSingleton(TimeProvider.System);
    }

    [Test]
    public void MyMembership_WhileOpsagt_OffersToTakeTheCancellationBack()
    {
        // Arrange
        _membership.MyMembership = CancelledMembership();

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(Text(cut, "form.withdraw-cancellation button[type=submit]"), Is.EqualTo("Træk opsigelsen tilbage"));
        Assert.That(cut.Find("form.withdraw-cancellation").HasAttribute("hidden"), Is.False);
        Assert.That(cut.Find(".withdraw-confirmation").HasAttribute("hidden"), Is.True);
    }

    [TestCase("Active", false)]
    [TestCase("Paused", false)]
    [TestCase("PaymentMissing", false)]
    [TestCase("Ended", true)]
    public void MyMembership_WhenNotOpsagt_HasNoWayToTakeACancellationBack(string status, bool hasLastTrainingDay)
    {
        // Arrange: Afsluttet keeps its last training day, but the cancellation can't be taken back any more
        DateOnly? lastTrainingDay = null;
        if (hasLastTrainingDay)
        {
            lastTrainingDay = LastTrainingDay;
        }

        _membership.MyMembership = new MyMembershipResponse(Guid.NewGuid(), "Standard", status, IsActive: false, new DateOnly(2026, 11, 3), LastTrainingDay: lastTrainingDay);

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(cut.FindAll("form.withdraw-cancellation"), Is.Empty);
        Assert.That(cut.FindAll("form.confirm-withdraw-cancellation"), Is.Empty);
    }

    [Test]
    public void MyMembership_TheButton_OnlyOpensTheConfirmation()
    {
        // Arrange
        _membership.MyMembership = CancelledMembership();
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Act
        cut.Find("form.withdraw-cancellation").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(Text(cut, ".withdraw-confirmation p"), Is.EqualTo("Vil du trække din opsigelse tilbage? Dit medlemskab fortsætter, og der er ingen sidste træningsdag."));
            Assert.That(Text(cut, "form.confirm-withdraw-cancellation button[type=submit]"), Is.EqualTo("Bekræft"));
            Assert.That(cut.Find(".withdraw-confirmation a").GetAttribute("href"), Is.EqualTo("/mit-medlemskab"));
            Assert.That(cut.Find(".withdraw-confirmation").HasAttribute("hidden"), Is.False);
            Assert.That(cut.Find("form.withdraw-cancellation").HasAttribute("hidden"), Is.True);
            Assert.That(_membership.WithdrawCancellationCalls, Is.Zero);
        });
    }

    [Test]
    public void MyMembership_WhenTakingBackIsConfirmed_ShowsTheMembershipWithoutALastTrainingDay()
    {
        // Arrange: Membership answers with the membership as it is now, Aktiv again (#1289)
        _membership.MyMembership = CancelledMembership();
        _membership.WithdrawCancellationAnswer = ClientResult.Ok(new MyMembershipResponse(Guid.NewGuid(), "Standard", "Active", IsActive: true, new DateOnly(2026, 11, 3)));
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();
        cut.Find("form.withdraw-cancellation").Submit();

        // Act
        cut.Find("form.confirm-withdraw-cancellation").Submit();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_membership.WithdrawCancellationCalls, Is.EqualTo(1));
            Assert.That(Text(cut, "[role=status]"), Is.EqualTo("Din opsigelse er trukket tilbage."));
            Assert.That(Text(cut, "#membership-status"), Is.EqualTo("Aktiv"));
            Assert.That(cut.FindAll(".last-training-day"), Is.Empty);
            Assert.That(cut.FindAll("form.withdraw-cancellation"), Is.Empty);
            Assert.That(Text(cut, "form.cancel-membership button[type=submit]"), Is.EqualTo("Opsig medlemskab"));
        });
    }

    [TestCase("LastTrainingDayPassed", "Din sidste træningsdag er passeret, så opsigelsen kan ikke trækkes tilbage.")]
    [TestCase("NoCancellationToWithdraw", "Dit medlemskab er ikke opsagt, så der er ingen opsigelse at trække tilbage.")]
    public void MyMembership_WhenMembershipRefuses_ShowsTheSentenceAndTheMembershipAsItWas(string code, string sentence)
    {
        // Arrange
        _membership.MyMembership = CancelledMembership();
        _membership.WithdrawCancellationAnswer = ClientResult.Problem<MyMembershipResponse>(HttpStatusCode.Conflict, code);
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();
        cut.Find("form.withdraw-cancellation").Submit();

        // Act
        cut.Find("form.confirm-withdraw-cancellation").Submit();

        // Assert
        Assert.That(Text(cut, "[role=alert]"), Is.EqualTo(sentence));
        Assert.That(Text(cut, "#membership-status"), Is.EqualTo("Opsagt"));
    }

    [Test]
    public void MyMembership_WhenMembershipCannotBeReached_ShowsTheGenericSentence()
    {
        // Arrange
        _membership.MyMembership = CancelledMembership();
        _membership.WithdrawCancellationFailure = new MembershipUnavailableException("Membership can't be reached.");
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();
        cut.Find("form.withdraw-cancellation").Submit();

        // Act
        cut.Find("form.confirm-withdraw-cancellation").Submit();

        // Assert
        Assert.That(Text(cut, "[role=alert]"), Is.EqualTo("Det lykkedes ikke. Prøv igen om lidt."));
    }

    private static MyMembershipResponse CancelledMembership()
    {
        return new MyMembershipResponse(Guid.NewGuid(), "Standard", "Cancelled", IsActive: true, new DateOnly(2026, 11, 3), LastTrainingDay: LastTrainingDay);
    }

    private static string Text(IRenderedComponent<MyMembership> cut, string selector)
    {
        return cut.Find(selector).TextContent.Trim();
    }
}
