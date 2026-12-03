using System.Net;
using Bunit;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages.Membership;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The page <c>/mit-medlemskab</c>, the status (#624). That it needs a log-in is in the integration tests, because only
/// the real pipeline reads <c>[Authorize]</c>.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class MyMembershipTests : BunitContext
{
    private readonly FakeMembershipClient _membership = new();

    public MyMembershipTests()
    {
        Services.AddSingleton<IMembershipClient>(_membership);
        Services.AddSingleton<INameVisibilityClient>(new FakeNameVisibilityClient());
        Services.AddSingleton(TimeProvider.System);
    }

    [TestCase("Active", "Aktiv")]
    [TestCase("Paused", "Pause")]
    [TestCase("PaymentMissing", "Betaling mangler")]
    [TestCase("Cancelled", "Opsagt")]
    [TestCase("Ended", "Afsluttet")]
    public void MyMembership_ForAMember_ShowsTheStatusInDanish(string status, string danish)
    {
        // Arrange
        _membership.MyMembership = Membership(status);

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(Text(cut, "#membership-status"), Is.EqualTo(danish));
    }

    [Test]
    public void MyMembership_WithAStatusThePortalDoesNotKnow_ShowsItAsItComes()
    {
        // Arrange
        _membership.MyMembership = Membership("Frozen");

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(Text(cut, "#membership-status"), Is.EqualTo("Frozen"));
    }

    [Test]
    public void MyMembership_ForAMember_ShowsTheHeadingTheTypeAndTheStartDate()
    {
        // Arrange
        _membership.MyMembership = Membership("Active");

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(cut.Find("h1").TextContent, Is.EqualTo("Mit medlemskab"));
        Assert.That(string.Join(" | ", cut.FindAll("dt").Select(term => term.TextContent.Trim())), Is.EqualTo("Medlemstype | Startdato | Status"));
        Assert.That(Text(cut, "#membership-type"), Is.EqualTo("Standard"));
        Assert.That(Text(cut, "#membership-start-date"), Is.EqualTo("03-11-2026"));
    }

    [Test]
    public void MyMembership_ForStaff_ShowsAFreeStaffMembership()
    {
        // Arrange: staff are always members, free of charge (#1140)
        _membership.MyMembership = new MyMembershipResponse(Guid.NewGuid(), "Staff", "Active", IsActive: true, new DateOnly(2026, 11, 3));

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(Text(cut, "#membership-type"), Is.EqualTo("Personalemedlemskab (gratis)"));
    }

    [Test]
    public void MyMembership_ForStaff_OffersNoCancellation()
    {
        // Arrange: staff always have a membership while they hold the role; Membership refuses to cancel it (#1140)
        _membership.MyMembership = new MyMembershipResponse(Guid.NewGuid(), "Staff", "Active", IsActive: true, new DateOnly(2026, 11, 3));

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(cut.FindAll("form.cancel-membership"), Is.Empty);
    }

    [Test]
    public void MyMembership_WhenTheAccountHasNotJoined_ShowsTheLinkToBlivMedlem()
    {
        // Arrange: Membership's 404, no member for the account
        _membership.MyMembership = null;

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert: the empty state's sentence and the link to /bliv-medlem
        Assert.That(Text(cut, "p.text-muted"), Is.EqualTo(MembershipTexts.NotAMember));
        Assert.That(cut.Find("a[href='/bliv-medlem']").TextContent, Is.EqualTo("Bliv medlem"));
        Assert.That(cut.FindAll("dl"), Is.Empty);
    }

    [Test]
    public void MyMembership_WhenEnded_ShowsTheLinkToBlivMedlem()
    {
        // Arrange (#1041): an account whose membership is Afsluttet joins again on /bliv-medlem
        _membership.MyMembership = Membership("Ended");

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(cut.Find("a[href='/bliv-medlem']").TextContent, Is.EqualTo(MembershipTexts.JoinAgain));
    }

    [TestCase("Active")]
    [TestCase("Cancelled")]
    public void MyMembership_WhenNotEnded_ShowsNoLinkToBlivMedlem(string status)
    {
        // Arrange
        _membership.MyMembership = Membership(status);

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(cut.FindAll("a[href='/bliv-medlem']"), Is.Empty);
    }

    [Test]
    public void MyMembership_WhenTheCallFails_ShowsTheGenericSentence()
    {
        // Arrange
        _membership.Failure = new MembershipUnavailableException("Membership answered 500: System.InvalidOperationException");

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert: the sentence, in the shared Alert, and nothing from the error
        Assert.That(Text(cut, "[role=alert]"), Is.EqualTo("Det lykkedes ikke. Prøv igen om lidt."));
        Assert.That(cut.Find("[role=alert]").GetAttribute("class"), Does.Contain("alert-danger"));
        Assert.That(VisibleText.Of(cut.Markup), Does.Not.Contain("500").And.Not.Contain("Exception"));
        Assert.That(cut.FindAll("dl"), Is.Empty);
        Assert.That(cut.FindAll("a[href='/bliv-medlem']"), Is.Empty);
    }

    [Test]
    public void MyMembership_WithPaymentMissing_ShowsTheBetalButton()
    {
        // Arrange
        _membership.MyMembership = Membership("PaymentMissing");

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(cut.Find("form.pay button[type=submit]").TextContent.Trim(), Is.EqualTo("Betal nu"));
        Assert.That(cut.Find("form.pay").GetAttribute("method"), Is.EqualTo("post"));
    }

    [TestCase("Active")]
    [TestCase("Paused")]
    [TestCase("Cancelled")]
    [TestCase("Ended")]
    public void MyMembership_WithAnyOtherStatus_ShowsNoBetalButton(string status)
    {
        // Arrange
        _membership.MyMembership = Membership(status);

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(cut.FindAll("form.pay"), Is.Empty);
    }

    [TestCase("Cancelled")]
    [TestCase("Ended")]
    public void MyMembership_ForACancelledMembershipThatOwesAFee_ShowsTheBetalButtonUntilItIsPaid(string status)
    {
        // Arrange: a declined charge in the notice period (#920)
        _membership.MyMembership = Membership(status) with { OwesFee = true };
        _membership.PaymentAnswer = ClientResult.Ok(Membership(status));
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();
        Assert.That(cut.Find("form.pay button[type=submit]").TextContent.Trim(), Is.EqualTo("Betal nu"));

        // Act
        cut.Find("form.pay").Submit();

        // Assert
        Assert.That(_membership.PayCalls, Is.EqualTo(1));
        Assert.That(Text(cut, "[role=status]"), Is.EqualTo("Din betaling er modtaget."));
        Assert.That(cut.FindAll("form.pay"), Is.Empty);
    }

    [Test]
    public void MyMembership_WhenThePaymentSucceeds_ShowsTheMembershipFromTheAnswer()
    {
        // Arrange
        _membership.MyMembership = Membership("PaymentMissing");
        _membership.PaymentAnswer = ClientResult.Ok(Membership("Active"));
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Act
        cut.Find("form.pay").Submit();

        // Assert
        Assert.That(_membership.PayCalls, Is.EqualTo(1));
        Assert.That(Text(cut, "[role=status]"), Is.EqualTo("Din betaling er modtaget."));
        Assert.That(Text(cut, "#membership-status"), Is.EqualTo("Aktiv"));
        Assert.That(cut.FindAll("form.pay"), Is.Empty);
    }

    [TestCase("ChargeDeclined", "Betalingen blev afvist. Prøv igen senere.")]
    [TestCase("NothingIsOwed", "Du skylder ikke noget.")]
    [TestCase("PaymentInProgress", "Din betaling er allerede i gang. Vent et øjeblik, og se så om den er gået igennem.")]
    [TestCase("SomethingElse", "Det lykkedes ikke. Prøv igen om lidt.")]
    public void MyMembership_WhenTheChargeIsDeclined_ShowsTheSentenceForTheCode(string code, string sentence)
    {
        // Arrange
        _membership.MyMembership = Membership("PaymentMissing");
        _membership.PaymentAnswer = ClientResult.Problem<MyMembershipResponse>(HttpStatusCode.Conflict, code);
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Act
        cut.Find("form.pay").Submit();

        // Assert: the sentence, and the membership as it was
        Assert.That(Text(cut, "[role=alert]"), Is.EqualTo(sentence));
        Assert.That(Text(cut, "#membership-status"), Is.EqualTo("Betaling mangler"));
        Assert.That(cut.Markup, Does.Not.Contain(code));
    }

    [Test]
    public void MyMembership_WhenThePaymentGetsNoAnswer_ShowsTheGenericSentence()
    {
        // Arrange
        _membership.MyMembership = Membership("PaymentMissing");
        _membership.PaymentFailure = new MembershipUnavailableException("Membership can't be reached.");
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Act
        cut.Find("form.pay").Submit();

        // Assert
        Assert.That(Text(cut, "[role=alert]"), Is.EqualTo("Det lykkedes ikke. Prøv igen om lidt."));
        Assert.That(Text(cut, "#membership-status"), Is.EqualTo("Betaling mangler"));
    }

    [Test]
    public void MyMembership_ForAnActiveMembership_ShowsThePauseForm()
    {
        // Arrange
        _membership.MyMembership = Membership("Active");

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(Text(cut, "h2.pause-heading"), Is.EqualTo("Pause"));
        Assert.That(Text(cut, "label[for=pause-from]"), Is.EqualTo("Pause fra"));
        Assert.That(Text(cut, "label[for=pause-to]"), Is.EqualTo("Pause til"));
        Assert.That(cut.Find("#pause-from").GetAttribute("type"), Is.EqualTo("date"));
        Assert.That(cut.Find("#pause-to").GetAttribute("type"), Is.EqualTo("date"));
        Assert.That(Text(cut, "form.pause button[type=submit]"), Is.EqualTo("Sæt på pause"));
    }

    [TestCase("Paused")]
    [TestCase("PaymentMissing")]
    [TestCase("Cancelled")]
    [TestCase("Ended")]
    public void MyMembership_WhenNotActive_ShowsNoPauseForm(string status)
    {
        // Arrange
        _membership.MyMembership = Membership(status);

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(cut.FindAll("form.pause"), Is.Empty);
        Assert.That(cut.FindAll("#pause-from"), Is.Empty);
    }

    [Test]
    public void MyMembership_WhenThePauseIsSet_ShowsTheMembershipFromTheAnswer()
    {
        // Arrange
        _membership.MyMembership = Membership("Active");
        _membership.PauseAnswer = ClientResult.Ok(PauseMembership("Paused", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)));
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Act
        SetPause(cut, "2026-12-01", "2026-12-31");

        // Assert
        Assert.That(_membership.PauseRequest, Is.EqualTo(new PauseRequest(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31))));
        Assert.That(Text(cut, "[role=status]"), Is.EqualTo("Dit medlemskab er sat på pause."));
        Assert.That(Text(cut, "#membership-status"), Is.EqualTo("Pause"));
    }

    [Test]
    public void MyMembership_WithAPausePeriod_ShowsThePeriodAndAfslutPause()
    {
        // Arrange: a pause that starts later, so the status is still Active
        _membership.MyMembership = Membership("Active");
        _membership.PauseAnswer = ClientResult.Ok(PauseMembership("Active", new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 17)));
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Act
        SetPause(cut, "2027-01-04", "2027-01-17");

        // Assert
        Assert.That(Text(cut, ".pause-period"), Is.EqualTo("Pause fra 04-01-2027 til 17-01-2027"));
        Assert.That(Text(cut, "form.end-pause button[type=submit]"), Is.EqualTo("Afslut pause"));
    }

    [Test]
    public void MyMembership_WhenMembershipSendsAPausePeriod_ShowsItWithoutPausingFirst()
    {
        // Arrange: GET /members/me sends the period of a pause still to come (#637), e.g. after a reload
        _membership.MyMembership = PauseMembership("Active", new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 17));

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(Text(cut, ".pause-period"), Is.EqualTo("Pause fra 04-01-2027 til 17-01-2027"));
        Assert.That(Text(cut, "form.end-pause button[type=submit]"), Is.EqualTo("Afslut pause"));
    }

    [Test]
    public void MyMembership_WhenPaused_ShowsAfslutPause()
    {
        // Arrange: GET /members/me has no pause period yet (#637), but the status says Pause
        _membership.MyMembership = Membership("Paused");

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(Text(cut, "form.end-pause button[type=submit]"), Is.EqualTo("Afslut pause"));
        Assert.That(cut.FindAll(".pause-period"), Is.Empty);
    }

    [Test]
    public void MyMembership_WithoutAPause_ShowsNoAfslutPause()
    {
        // Arrange
        _membership.MyMembership = Membership("Active");

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(cut.FindAll("form.end-pause"), Is.Empty);
    }

    [Test]
    public void MyMembership_WhenThePauseIsEnded_ShowsTheConfirmation()
    {
        // Arrange
        _membership.MyMembership = Membership("Paused");
        _membership.EndPauseAnswer = ClientResult.Ok(PauseMembership("Active", pausedFrom: null, pausedTo: null));
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Act
        cut.Find("form.end-pause").Submit();

        // Assert
        Assert.That(_membership.EndPauseCalls, Is.EqualTo(1));
        Assert.That(Text(cut, "[role=status]"), Is.EqualTo("Din pause er afsluttet."));
        Assert.That(Text(cut, "#membership-status"), Is.EqualTo("Aktiv"));
        Assert.That(cut.FindAll("form.end-pause"), Is.Empty);
    }

    [TestCase("PauseStartsInThePast", "Pausen kan ikke starte før i dag.")]
    [TestCase("PauseEndsBeforeItStarts", "Pausen skal slutte efter den dag, den starter.")]
    [TestCase("MembershipNotActive", "Dit medlemskab er ikke aktivt.")]
    public void MyMembership_WhenThePauseIsRejected_ShowsTheSentenceForTheCode(string code, string sentence)
    {
        // Arrange
        _membership.MyMembership = Membership("Active");
        _membership.PauseAnswer = ClientResult.Problem<MyMembershipResponse>(HttpStatusCode.Conflict, code);
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Act
        SetPause(cut, "2026-12-01", "2026-12-31");

        // Assert: the sentence, and the membership as it was
        Assert.That(Text(cut, "[role=alert]"), Is.EqualTo(sentence));
        Assert.That(Text(cut, "#membership-status"), Is.EqualTo("Aktiv"));
    }

    [Test]
    public void MyMembership_WhenThereIsNoPauseToEnd_ShowsTheSentence()
    {
        // Arrange
        _membership.MyMembership = Membership("Paused");
        _membership.EndPauseAnswer = ClientResult.Problem<MyMembershipResponse>(HttpStatusCode.Conflict, "NoPauseToEnd");
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Act
        cut.Find("form.end-pause").Submit();

        // Assert
        Assert.That(Text(cut, "[role=alert]"), Is.EqualTo("Du har ingen pause at afslutte."));
    }

    [Test]
    public void MyMembership_WhenTheCodeIsUnknown_ShowsTheGenericSentence()
    {
        // Arrange
        _membership.MyMembership = Membership("Active");
        _membership.PauseAnswer = ClientResult.Problem<MyMembershipResponse>(HttpStatusCode.Conflict, "SomethingNew");
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Act
        SetPause(cut, "2026-12-01", "2026-12-31");

        // Assert
        Assert.That(Text(cut, "[role=alert]"), Is.EqualTo("Det lykkedes ikke. Prøv igen om lidt."));
    }

    [Test]
    public void MyMembership_WithoutBothDates_DoesNotAskMembership()
    {
        // Arrange
        _membership.MyMembership = Membership("Active");
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();
        cut.Find("#pause-from").Change("2026-12-01");

        // Act
        cut.Find("form.pause").Submit();

        // Assert
        Assert.That(_membership.PauseRequest, Is.Null);
        Assert.That(cut.FindAll("[role=alert]"), Is.Empty);
    }

    [TestCase(true, "Skjul mit fornavn")]
    [TestCase(false, "Vis mit fornavn")]
    public void MyMembership_ForAMember_OffersTheFirstNameChoice(bool showsFirstName, string button)
    {
        // Arrange
        _membership.MyMembership = Membership("Active") with { ShowsFirstName = showsFirstName };

        // Act
        IRenderedComponent<MyMembership> cut = Render<MyMembership>();

        // Assert
        Assert.That(Text(cut, ".first-name-choice form:not([hidden]) button"), Is.EqualTo(button));
    }

    private static void SetPause(IRenderedComponent<MyMembership> cut, string from, string to)
    {
        cut.Find("#pause-from").Change(from);
        cut.Find("#pause-to").Change(to);
        cut.Find("form.pause").Submit();
    }

    private static MyMembershipResponse PauseMembership(string status, DateOnly? pausedFrom, DateOnly? pausedTo)
    {
        return new MyMembershipResponse(Guid.NewGuid(), "Standard", status, IsActive: true, new DateOnly(2026, 11, 3), pausedFrom, pausedTo);
    }

    private static MyMembershipResponse Membership(string status)
    {
        return new MyMembershipResponse(Guid.NewGuid(), "Standard", status, IsActive: true, new DateOnly(2026, 11, 3));
    }

    private static string Text(IRenderedComponent<MyMembership> cut, string selector)
    {
        return cut.Find(selector).TextContent.Trim();
    }
}
