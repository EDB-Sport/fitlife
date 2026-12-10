using System.Net;
using Bunit;
using FitLife.Authentication;
using MemberPortal.Web.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Components.Pages;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The status page's Booking flow buttons (#719): list the class schedule, reserve, join the waitlist and cancel, as the
/// logged-in demo Medlem, on the first class session. Each line shows Booking's HTTP status, its <c>code</c> and the sentence.
/// That the status page shows the buttons is in <see cref="StatusPageTests"/>.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class StatusPageBookingFlowTests : BunitContext
{
    private static readonly Guid FirstClassSession = new("0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90");

    private readonly FakeBookingClient _booking = new();
    private readonly FakeCookie _cookie = new();

    public StatusPageBookingFlowTests()
    {
        Services.AddSingleton<IBookingClient>(_booking);
    }

    [Test]
    public void StatusPage_Reserve_LeavesOutPersonalTraining()
    {
        // Arrange: the flow also joins a waitlist, and personal training has none (#1144)
        _booking.ClassSessions = [ClassSession(Guid.NewGuid()) with { IsPersonalTraining = true }, ClassSession(FirstClassSession)];
        IRenderedComponent<BookingFlow> cut = RenderLoggedIn(FitLifeRoles.Medlem);

        // Act
        Press(cut, "reserve");

        // Assert
        Assert.That(_booking.Reserved, Is.EqualTo<Guid[]>([FirstClassSession]));
    }

    [Test]
    public void StatusPage_ListHold_ShowsTheStatusCodeAndHowManyClassSessions()
    {
        // Arrange
        _booking.ClassSessions = [ClassSession(FirstClassSession), ClassSession(Guid.NewGuid())];
        IRenderedComponent<BookingFlow> cut = RenderLoggedIn(FitLifeRoles.Medlem);

        // Act
        Press(cut, "list");

        // Assert
        Assert.That(FlowResult(cut), Is.EqualTo("200 · 2 hold"));
    }

    [Test]
    public void StatusPage_Reserve_ShowsTheStatusCodeTheCodeAndTheSentence()
    {
        // Arrange
        _booking.ClassSessions = [ClassSession(FirstClassSession)];
        _booking.ReserveAnswer = ClientResult.Problem<int?>(HttpStatusCode.Conflict, "ClassSessionFull");
        IRenderedComponent<BookingFlow> cut = RenderLoggedIn(FitLifeRoles.Medlem);

        // Act
        Press(cut, "reserve");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Reserved, Is.EqualTo(new[] { FirstClassSession }));
            Assert.That(FlowResult(cut), Is.EqualTo($"409 · ClassSessionFull · {ErrorSentences.ClassSessionFull}"));
        });
    }

    [Test]
    public void StatusPage_Reserve_WhenAccepted_ShowsTheStatusCodeAndThatItWorked()
    {
        // Arrange
        _booking.ClassSessions = [ClassSession(FirstClassSession)];
        _booking.ReserveAnswer = ClientResult.Ok<int?>(null, HttpStatusCode.Created);
        IRenderedComponent<BookingFlow> cut = RenderLoggedIn(FitLifeRoles.Medlem);

        // Act
        Press(cut, "reserve");

        // Assert
        Assert.That(FlowResult(cut), Is.EqualTo($"201 · {BookingFlow.AcceptedSentence}"));
    }

    [Test]
    public void StatusPage_JoinWaitlist_ShowsTheStatusCodeTheCodeAndTheSentence()
    {
        // Arrange
        _booking.ClassSessions = [ClassSession(FirstClassSession)];
        _booking.JoinAnswer = ClientResult.Problem<int?>(HttpStatusCode.Conflict, "ClassSessionNotFull");
        IRenderedComponent<BookingFlow> cut = RenderLoggedIn(FitLifeRoles.Medlem);

        // Act
        Press(cut, "join");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Joined, Is.EqualTo(new[] { FirstClassSession }));
            Assert.That(FlowResult(cut), Is.EqualTo($"409 · ClassSessionNotFull · {ErrorSentences.ClassSessionNotFull}"));
        });
    }

    [Test]
    public void StatusPage_Cancel_CancelsTheReservationAndShowsTheStatusCode()
    {
        // Arrange
        _booking.ClassSessions = [ClassSession(FirstClassSession)];
        _booking.CancelAnswer = ClientResult.Ok<int?>(null, HttpStatusCode.NoContent);
        IRenderedComponent<BookingFlow> cut = RenderLoggedIn(FitLifeRoles.Medlem);

        // Act
        Press(cut, "cancel");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Cancelled, Is.EqualTo(new[] { FirstClassSession }));
            Assert.That(FlowResult(cut), Is.EqualTo($"204 · {BookingFlow.AcceptedSentence}"));
        });
    }

    [TestCase("list")]
    [TestCase("reserve")]
    public void StatusPage_FlowButton_WhenBookingIsUnreachable_ShowsNoAnswerAndTheSentence(string button)
    {
        // Arrange
        _booking.Failure = new BookingUnavailableException("Booking can't be reached.");
        IRenderedComponent<BookingFlow> cut = RenderLoggedIn(FitLifeRoles.Medlem);

        // Act
        Press(cut, button);

        // Assert
        Assert.That(FlowResult(cut), Is.EqualTo($"{BookingFlow.NoAnswer} · {ErrorSentences.Generic}"));
    }

    [Test]
    public void StatusPage_Reserve_WithoutAClassSession_SaysSoAndReservesNothing()
    {
        // Arrange: an empty class schedule
        IRenderedComponent<BookingFlow> cut = RenderLoggedIn(FitLifeRoles.Medlem);

        // Act
        Press(cut, "reserve");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_booking.Reserved, Is.Empty);
            Assert.That(FlowResult(cut), Is.EqualTo(BookingFlow.NoClassSession));
        });
    }

    [TestCase("list")]
    [TestCase("reserve")]
    [TestCase("join")]
    [TestCase("cancel")]
    public void StatusPage_FlowButton_WithoutALogIn_AsksForAMedlemLogInAndCallsNothing(string button)
    {
        // Arrange
        IRenderedComponent<BookingFlow> cut = RenderRequest();

        // Act
        Press(cut, button);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(FlowResult(cut), Is.EqualTo(BookingFlow.LogInAsMedlemFirst));
            Assert.That(_booking.Calls + _booking.Reserved.Count + _booking.Joined.Count + _booking.Cancelled.Count, Is.Zero);
        });
    }

    [Test]
    public void StatusPage_FlowButton_AsTraenerAndAdmin_AsksForAMedlemLogInAndCallsNothing()
    {
        // Arrange: roles add up, and this token has every role but Medlem
        IRenderedComponent<BookingFlow> cut = RenderLoggedIn(FitLifeRoles.Traener, FitLifeRoles.Admin);

        // Act
        Press(cut, "reserve");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(FlowResult(cut), Is.EqualTo(BookingFlow.LogInAsMedlemFirst));
            Assert.That(_booking.Calls + _booking.Reserved.Count, Is.Zero);
        });
    }

    // The cookie of an earlier demo log-in, then the request that carries it
    private IRenderedComponent<BookingFlow> RenderLoggedIn(params string[] roles)
    {
        var token = new TokenResponse(Token(roles), new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero));
        PortalAuthentication.SignInAsync(_cookie.Request(), "medlem@fitlife.example", token).GetAwaiter().GetResult();
        return RenderRequest();
    }

    private IRenderedComponent<BookingFlow> RenderRequest()
    {
        HttpContext request = _cookie.Request();
        return Render<BookingFlow>(parameters => parameters.AddCascadingValue(request));
    }

    private static void Press(IRenderedComponent<BookingFlow> cut, string button)
    {
        cut.Find($"#booking-flow form[data-flow='{button}']").Submit();
    }

    private static string FlowResult(IRenderedComponent<BookingFlow> cut)
    {
        return cut.Find("#booking-flow .flow-result").TextContent.Trim();
    }

    // An unsigned token: the portal reads its claims and never checks the signature
    private static string Token(params string[] roles)
    {
        var claims = new Dictionary<string, object>(StringComparer.Ordinal) { [FitLifeJwt.AccountIdClaim] = Guid.NewGuid().ToString(), [FitLifeJwt.RoleClaim] = roles };
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor { Claims = claims });
    }

    private static ClassSessionResponse ClassSession(Guid id)
    {
        return new ClassSessionResponse(
            id, Guid.NewGuid(), "FitLife Aarhus", Guid.NewGuid(), "Spinning", "Louise", new DateTimeOffset(2030, 1, 1, 17, 30, 0, TimeSpan.Zero), 60, 20, 1, IsCancelled: false);
    }
}
