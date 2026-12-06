using System.Net;
using Bunit;
using FitLife.Authentication;
using MemberPortal.Web.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Components.Pages;
using MemberPortal.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The status page's Membership flow buttons (#720, #721): join, pay the missing fee, pause, end the pause and cancel, as
/// the logged-in demo account. Each line shows Membership's HTTP status, its <c>code</c> and the sentence. That the status
/// page shows the buttons is in <see cref="StatusPageTests"/>.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class StatusPageMembershipFlowTests : BunitContext
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 1);

    private readonly FakeMembershipClient _membership = new();
    private readonly FakeCookie _cookie = new();

    public StatusPageMembershipFlowTests()
    {
        Services.AddSingleton<IMembershipClient>(_membership);
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
    }

    [TestCase(JoinMembershipAnswer.Joined, "201 · Det lykkedes.")]
    [TestCase(JoinMembershipAnswer.PaymentMissing, "201 · " + ErrorSentences.JoinedButPaymentMissing)]
    [TestCase(JoinMembershipAnswer.AlreadyAMember, "409 · AccountIsAlreadyAMember · " + ErrorSentences.AlreadyAMember)]
    [TestCase(JoinMembershipAnswer.EndedMembershipOwesFee, "409 · EndedMembershipOwesFee · " + ErrorSentences.EndedMembershipOwesFee)]
    public void StatusPage_BlivMedlem_ShowsTheStatusCodeTheCodeAndTheSentence(JoinMembershipAnswer answer, string line)
    {
        // Arrange
        _membership.Answer = answer;
        IRenderedComponent<MembershipFlow> cut = RenderLoggedIn();

        // Act
        Press(cut, "join");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(FlowResult(cut), Is.EqualTo(line));
            Assert.That(_membership.Calls, Is.EqualTo(1));
            Assert.That(_membership.AccessToken, Is.Null, "the cookie's token goes through the BearerTokenHandler");
        });
    }

    [Test]
    public void StatusPage_PayMissingFee_ShowsTheStatusCodeTheCodeAndTheSentence()
    {
        // Arrange: Membership accepted the payment and answered the membership, now Aktiv
        _membership.PaymentAnswer = ClientResult.Ok(Membership("Active"));
        IRenderedComponent<MembershipFlow> cut = RenderLoggedIn();

        // Act
        Press(cut, "pay");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_membership.PayCalls, Is.EqualTo(1));
            Assert.That(FlowResult(cut), Is.EqualTo("200 · Status: Aktiv"));
        });
    }

    [Test]
    public void StatusPage_PayMissingFee_WhenNothingIsOwed_ShowsTheStatusCodeTheCodeAndTheSentence()
    {
        // Arrange: Membership's 409 NothingIsOwed (contracts/openapi/membershipservice.json, #535)
        _membership.PaymentAnswer = ClientResult.Problem<MyMembershipResponse>(HttpStatusCode.Conflict, "NothingIsOwed");
        IRenderedComponent<MembershipFlow> cut = RenderLoggedIn();

        // Act
        Press(cut, "pay");

        // Assert
        Assert.That(FlowResult(cut), Is.EqualTo($"409 · NothingIsOwed · {ErrorSentences.NothingIsOwed}"));
    }

    [Test]
    public void StatusPage_MembershipFlow_SaysHowToGetAMemberInPaymentMissing()
    {
        // Act
        IRenderedComponent<MembershipFlow> cut = RenderRequest();

        // Assert: the sentence names /bliv-medlem and the payment mock's failing example (#901)
        Assert.Multiple(() =>
        {
            Assert.That(cut.Find("#membership-flow .payment-missing-hint").TextContent.Trim(), Is.EqualTo(MembershipFlow.PaymentMissingHint));
            Assert.That(MembershipFlow.PaymentMissingHint, Does.Contain("/bliv-medlem"));
            Assert.That(MembershipFlow.PaymentMissingHint, Does.Contain(AccountTexts.DeclineFirstPayment));
        });
    }

    [Test]
    public void StatusPage_Pause_PausesFromTodayForAWeekAndShowsTheNewStatus()
    {
        // Arrange
        _membership.PauseAnswer = ClientResult.Ok(Membership("Paused"));
        IRenderedComponent<MembershipFlow> cut = RenderLoggedIn();

        // Act
        Press(cut, "pause");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_membership.PauseRequest, Is.EqualTo(new PauseRequest(Today, Today.AddDays(6))));
            Assert.That(FlowResult(cut), Is.EqualTo("200 · Status: Pause"));
        });
    }

    [Test]
    public void StatusPage_AfslutPause_ShowsTheStatusCodeAndTheNewStatus()
    {
        // Arrange
        _membership.EndPauseAnswer = ClientResult.Ok(Membership("Active"));
        IRenderedComponent<MembershipFlow> cut = RenderLoggedIn();

        // Act
        Press(cut, "end-pause");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_membership.EndPauseCalls, Is.EqualTo(1));
            Assert.That(FlowResult(cut), Is.EqualTo("200 · Status: Aktiv"));
        });
    }

    [Test]
    public void StatusPage_AfslutPause_WithoutAPause_ShowsTheStatusCodeTheCodeAndTheSentence()
    {
        // Arrange
        _membership.EndPauseAnswer = ClientResult.Problem<MyMembershipResponse>(HttpStatusCode.Conflict, "NoPauseToEnd");
        IRenderedComponent<MembershipFlow> cut = RenderLoggedIn();

        // Act
        Press(cut, "end-pause");

        // Assert
        Assert.That(FlowResult(cut), Is.EqualTo($"409 · NoPauseToEnd · {ErrorSentences.NoPauseToEnd}"));
    }

    [Test]
    public void StatusPage_Opsig_ShowsTheStatusCodeAndTheLastTrainingDay()
    {
        // Arrange
        _membership.CancellationAnswer = ClientResult.Ok(new DateOnly(2027, 1, 31));
        IRenderedComponent<MembershipFlow> cut = RenderLoggedIn();

        // Act
        Press(cut, "cancel");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_membership.CancelCalls, Is.EqualTo(1));
            Assert.That(FlowResult(cut), Is.EqualTo("200 · Sidste træningsdag: 31-01-2027"));
        });
    }

    [Test]
    public void StatusPage_Opsig_WhenAlreadyCancelled_ShowsTheStatusCodeTheCodeAndTheSentence()
    {
        // Arrange
        _membership.CancellationAnswer = ClientResult.Problem<DateOnly>(HttpStatusCode.Conflict, "MembershipAlreadyCancelled");
        IRenderedComponent<MembershipFlow> cut = RenderLoggedIn();

        // Act
        Press(cut, "cancel");

        // Assert
        Assert.That(FlowResult(cut), Is.EqualTo($"409 · MembershipAlreadyCancelled · {ErrorSentences.MembershipAlreadyCancelled}"));
    }

    [Test]
    public void StatusPage_BlivMedlem_WhenMembershipIsUnreachable_ShowsNoAnswerAndTheSentence()
    {
        // Arrange
        _membership.Failure = new MembershipUnavailableException("Membership can't be reached.");
        IRenderedComponent<MembershipFlow> cut = RenderLoggedIn();

        // Act
        Press(cut, "join");

        // Assert
        Assert.That(FlowResult(cut), Is.EqualTo($"{BookingFlow.NoAnswer} · {ErrorSentences.Generic}"));
    }

    [TestCase("join")]
    [TestCase("pay")]
    [TestCase("pause")]
    [TestCase("end-pause")]
    [TestCase("cancel")]
    public void StatusPage_MembershipFlowButton_WithoutALogIn_AsksForALogInAndCallsNothing(string button)
    {
        // Arrange
        IRenderedComponent<MembershipFlow> cut = RenderRequest();

        // Act
        Press(cut, button);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(FlowResult(cut), Is.EqualTo(MembershipFlow.LogInFirst));
            Assert.That(_membership.Calls + _membership.PayCalls + _membership.EndPauseCalls + _membership.CancelCalls, Is.Zero);
            Assert.That(_membership.PauseRequest, Is.Null);
        });
    }

    // The cookie of an earlier demo log-in, then the request that carries it. Membership takes every role (ACCESS.md)
    private IRenderedComponent<MembershipFlow> RenderLoggedIn()
    {
        var token = new TokenResponse(Token(FitLifeRoles.Traener), Now.AddHours(1));
        PortalAuthentication.SignInAsync(_cookie.Request(), "traener@fitlife.example", token).GetAwaiter().GetResult();
        return RenderRequest();
    }

    private IRenderedComponent<MembershipFlow> RenderRequest()
    {
        HttpContext request = _cookie.Request();
        return Render<MembershipFlow>(parameters => parameters.AddCascadingValue(request));
    }

    private static void Press(IRenderedComponent<MembershipFlow> cut, string button)
    {
        cut.Find($"#membership-flow form[data-flow='{button}']").Submit();
    }

    private static string FlowResult(IRenderedComponent<MembershipFlow> cut)
    {
        return cut.Find("#membership-flow .flow-result").TextContent.Trim();
    }

    private static MyMembershipResponse Membership(string status)
    {
        return new MyMembershipResponse(Guid.NewGuid(), "Standard", status, IsActive: string.Equals(status, "Active", StringComparison.Ordinal), Today.AddMonths(-1));
    }

    // An unsigned token: the portal reads its claims and never checks the signature
    private static string Token(params string[] roles)
    {
        var claims = new Dictionary<string, object>(StringComparer.Ordinal) { [FitLifeJwt.AccountIdClaim] = Guid.NewGuid().ToString(), [FitLifeJwt.RoleClaim] = roles };
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor { Claims = claims });
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }
    }
}
