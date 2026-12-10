using Bunit;
using FitLife.Authentication;
using MemberPortal.Web.Authentication;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Clients.Notification;
using MemberPortal.Web.Components.Pages;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The status page's delivery log (#722): "Opdater" reads what Notification sent to the logged-in demo Medlem, as the
/// demo Træner. That the status page shows the button is in <see cref="StatusPageTests"/>.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class StatusPageDeliveryLogTests : BunitContext
{
    private static readonly Guid MemberId = new("7c9e6679-7425-40de-944b-e07fc1f90ae7");
    private static readonly DateTimeOffset ExpiresAt = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly string[] TimeAndText = ["Tid", "Tekst"];

    private static readonly string[] CancelledRow = ["30-11-2026 09:05 | Din booking er afmeldt."];

    private static readonly string[] TwoRows =
    [
        "30-11-2026 09:05 | Du har fået en plads på Hold.",
        "29-11-2026 14:30 | Dit medlemskab er sat på pause.",
    ];

    private readonly FakeNotificationClient _notifications = new();
    private readonly FakeMembershipClient _membership = new() { MyMembership = Membership() };
    private readonly FakeCookie _cookie = new();
    private readonly string _traenerToken = Token(FitLifeRoles.Traener);
    private FakeIdentityClient _identity;

    public StatusPageDeliveryLogTests()
    {
        _identity = new FakeIdentityClient(new TokenResponse(_traenerToken, ExpiresAt));
        Services.AddSingleton<INotificationClient>(_notifications);
        Services.AddSingleton<IMembershipClient>(_membership);
        // Resolved at the first render, so a test can set its own answer from Identity first
        Services.AddSingleton<IIdentityClient>(_ => _identity);
        Services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { ["DevTools:DemoTraenerPassword"] = "the-traener-setting" })
            .Build());
    }

    [Test]
    public void StatusPage_ShowsTheDeliveryLogForTheMember()
    {
        // Arrange: Notification sends the newest first
        _notifications.Entries =
        [
            Entry("notification-1", "ReservationMade", "Du har fået en plads på Hold.", new DateTimeOffset(2026, 11, 30, 9, 5, 0, TimeSpan.FromHours(1))),
            Entry("notification-2", "MembershipPaused", "Dit medlemskab er sat på pause.", new DateTimeOffset(2026, 11, 29, 14, 30, 0, TimeSpan.FromHours(1))),
        ];
        IRenderedComponent<DeliveryLog> cut = RenderLoggedIn(FitLifeRoles.Medlem);

        // Act
        PressUpdate(cut);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_notifications.MemberId, Is.EqualTo(MemberId.ToString()));
            Assert.That(Rows(cut), Is.EqualTo(TwoRows));
        });
    }

    [Test]
    public void StatusPage_ARowOfAReservationCancelled_ShowsNoEnglishEventType()
    {
        // Arrange (#1019): as on the staff page since #894, the person sees the time and the Danish text, not a code name
        _notifications.Entries = [Entry("notification-1", "ReservationCancelled", "Din booking er afmeldt.", new DateTimeOffset(2026, 11, 30, 9, 5, 0, TimeSpan.FromHours(1)))];
        IRenderedComponent<DeliveryLog> cut = RenderLoggedIn(FitLifeRoles.Medlem);

        // Act
        PressUpdate(cut);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(cut.FindAll("#delivery-log thead th").Select(header => header.TextContent.Trim()), Is.EqualTo(TimeAndText));
            Assert.That(Rows(cut), Is.EqualTo(CancelledRow));
        });
    }

    [Test]
    public void StatusPage_Opdater_ReadsTheLogAsTheDemoTraenerAndKeepsTheMembersLogIn()
    {
        // Arrange
        IRenderedComponent<DeliveryLog> cut = RenderLoggedIn(FitLifeRoles.Medlem);
        string? medlemToken = _cookie.Ticket?.Properties.GetTokenValue(PortalAuthentication.AccessTokenName);

        // Act
        PressUpdate(cut);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_identity.Request, Is.EqualTo(new LogInRequest("traener@fitlife.example", "the-traener-setting")));
            Assert.That(_notifications.AccessToken, Is.EqualTo(_traenerToken));
            Assert.That(_cookie.Ticket?.Properties.GetTokenValue(PortalAuthentication.AccessTokenName), Is.EqualTo(medlemToken));
            Assert.That(cut.Markup, Does.Not.Contain(_traenerToken));
        });
    }

    [Test]
    public void StatusPage_WithAnEmptyDeliveryLog_SaysNoMessagesYet()
    {
        // Arrange: the member has got nothing
        IRenderedComponent<DeliveryLog> cut = RenderLoggedIn(FitLifeRoles.Medlem);

        // Act
        PressUpdate(cut);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(Answer(cut), Is.EqualTo("Ingen beskeder endnu."));
            Assert.That(cut.FindAll("#delivery-log table"), Is.Empty);
        });
    }

    [Test]
    public void StatusPage_Opdater_ReadsTheLogAgain()
    {
        // Arrange: nothing yet at the first press, then Notification has sent one
        IRenderedComponent<DeliveryLog> cut = RenderLoggedIn(FitLifeRoles.Medlem);
        PressUpdate(cut);
        _notifications.Entries = [Entry("notification-1", "ReservationMade", "Du har fået en plads på Hold.", new DateTimeOffset(2026, 11, 30, 9, 5, 0, TimeSpan.FromHours(1)))];

        // Act
        PressUpdate(cut);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(_notifications.Calls, Is.EqualTo(2));
            Assert.That(Rows(cut), Has.Length.EqualTo(1));
        });
    }

    [Test]
    public void StatusPage_BeforeOpdaterIsPressed_ReadsNothing()
    {
        // Act
        IRenderedComponent<DeliveryLog> cut = RenderLoggedIn(FitLifeRoles.Medlem);

        // Assert: nothing is polled, and loading the status page asks no service about the log
        Assert.Multiple(() =>
        {
            Assert.That(_membership.Calls + _notifications.Calls, Is.Zero);
            Assert.That(_identity.Request, Is.Null);
            Assert.That(cut.FindAll("#delivery-log .delivery-log-answer"), Is.Empty);
        });
    }

    [Test]
    public void StatusPage_Opdater_WithoutALogIn_AsksForAMedlemLogInAndCallsNothing()
    {
        // Arrange
        IRenderedComponent<DeliveryLog> cut = RenderRequest();

        // Act
        PressUpdate(cut);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(Answer(cut), Is.EqualTo(BookingFlow.LogInAsMedlemFirst));
            Assert.That(_membership.Calls + _notifications.Calls, Is.Zero);
            Assert.That(_identity.Request, Is.Null);
        });
    }

    [Test]
    public void StatusPage_Opdater_AsTraener_AsksForAMedlemLogInAndCallsNothing()
    {
        // Arrange: a log-in without the role Medlem has no log of its own
        IRenderedComponent<DeliveryLog> cut = RenderLoggedIn(FitLifeRoles.Traener);

        // Act
        PressUpdate(cut);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(Answer(cut), Is.EqualTo(BookingFlow.LogInAsMedlemFirst));
            Assert.That(_membership.Calls + _notifications.Calls, Is.Zero);
            Assert.That(_identity.Request, Is.Null);
        });
    }

    [Test]
    public void StatusPage_Opdater_WhenTheDemoMedlemHasNoMembership_SaysSoAndReadsNoLog()
    {
        // Arrange: the account has the role Medlem and has not joined
        _membership.MyMembership = null;
        IRenderedComponent<DeliveryLog> cut = RenderLoggedIn(FitLifeRoles.Medlem);

        // Act
        PressUpdate(cut);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(Answer(cut), Is.EqualTo(DeliveryLog.NoMembershipSentence));
            Assert.That(_notifications.Calls, Is.Zero);
            Assert.That(_identity.Request, Is.Null);
        });
    }

    [Test]
    public void StatusPage_Opdater_WhenMembershipGivesNoAnswer_ShowsTheSentence()
    {
        // Arrange
        _membership.Failure = new MembershipUnavailableException("Membership can't be reached.");
        IRenderedComponent<DeliveryLog> cut = RenderLoggedIn(FitLifeRoles.Medlem);

        // Act
        PressUpdate(cut);

        // Assert
        Assert.That(Alert(cut), Is.EqualTo(ErrorSentences.Generic));
        Assert.That(cut.FindAll("#delivery-log table"), Is.Empty);
    }

    [Test]
    public void StatusPage_Opdater_WhenIdentityGivesNoAnswer_ShowsTheSentence()
    {
        // Arrange
        _identity = new FakeIdentityClient(new IdentityUnavailableException("Identity can't be reached."));
        IRenderedComponent<DeliveryLog> cut = RenderLoggedIn(FitLifeRoles.Medlem);

        // Act
        PressUpdate(cut);

        // Assert
        Assert.That(Alert(cut), Is.EqualTo(ErrorSentences.Generic));
        Assert.That(cut.FindAll("#delivery-log table"), Is.Empty);
    }

    [Test]
    public void StatusPage_Opdater_WhenIdentitySaysNoToTheDemoTraener_ShowsTheSentence()
    {
        // Arrange
        _identity = new FakeIdentityClient(token: null);
        IRenderedComponent<DeliveryLog> cut = RenderLoggedIn(FitLifeRoles.Medlem);

        // Act
        PressUpdate(cut);

        // Assert
        Assert.That(Alert(cut), Is.EqualTo(ErrorSentences.Generic));
        Assert.That(cut.FindAll("#delivery-log table"), Is.Empty);
    }

    [Test]
    public void StatusPage_Opdater_WhenNotificationStopsAnswering_ShowsTheSentenceAndNoEarlierLog()
    {
        // Arrange: a log from the first press, which must not stay beside the error
        _notifications.Entries = [Entry("notification-1", "ReservationMade", "Du har fået en plads på Hold.", new DateTimeOffset(2026, 11, 30, 9, 5, 0, TimeSpan.FromHours(1)))];
        IRenderedComponent<DeliveryLog> cut = RenderLoggedIn(FitLifeRoles.Medlem);
        PressUpdate(cut);
        _notifications.Failure = new NotificationUnavailableException("Notification can't be reached.");

        // Act
        PressUpdate(cut);

        // Assert
        Assert.That(Alert(cut), Is.EqualTo(ErrorSentences.Generic));
        Assert.That(cut.FindAll("#delivery-log table"), Is.Empty);
    }

    // The cookie of an earlier demo log-in, then the request that carries it
    private IRenderedComponent<DeliveryLog> RenderLoggedIn(string role)
    {
        PortalAuthentication.SignInAsync(_cookie.Request(), "demo@fitlife.example", new TokenResponse(Token(role), ExpiresAt)).GetAwaiter().GetResult();
        return RenderRequest();
    }

    private IRenderedComponent<DeliveryLog> RenderRequest()
    {
        HttpContext request = _cookie.Request();
        return Render<DeliveryLog>(parameters => parameters.AddCascadingValue(request));
    }

    private static void PressUpdate(IRenderedComponent<DeliveryLog> cut)
    {
        cut.Find("#delivery-log form").Submit();
    }

    private static string Answer(IRenderedComponent<DeliveryLog> cut)
    {
        return cut.Find("#delivery-log .delivery-log-answer").TextContent.Trim();
    }

    private static string Alert(IRenderedComponent<DeliveryLog> cut)
    {
        return cut.Find("#delivery-log [role=alert]").TextContent.Trim();
    }

    private static string[] Rows(IRenderedComponent<DeliveryLog> cut)
    {
        return [.. cut.FindAll("#delivery-log tbody tr").Select(row => string.Join(" | ", row.Children.Select(cell => cell.TextContent.Trim())))];
    }

    private static NotificationResponse Entry(string id, string kind, string text, DateTimeOffset occurredAt)
    {
        return new NotificationResponse(id, MemberId.ToString(), kind, text, occurredAt);
    }

    private static MyMembershipResponse Membership()
    {
        return new MyMembershipResponse(MemberId, "Standard", "Active", IsActive: true, new DateOnly(2026, 1, 1));
    }

    // An unsigned token: the portal reads its claims and never checks the signature
    private static string Token(string role)
    {
        var claims = new Dictionary<string, object>(StringComparer.Ordinal) { [FitLifeJwt.AccountIdClaim] = Guid.NewGuid().ToString(), [FitLifeJwt.RoleClaim] = new[] { role } };
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor { Claims = claims });
    }
}
