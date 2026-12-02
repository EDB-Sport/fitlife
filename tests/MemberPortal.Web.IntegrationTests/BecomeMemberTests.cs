using System.Net;
using FitLife.Authentication;
using MemberPortal.Web;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// Becoming a member at <c>/bliv-medlem</c> (#209): an account in Identity, a log-in, and joining in Membership, through
/// the real pipeline with fake clients that write down the calls in order.
/// </summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // a new portal and cookie jar per test
public sealed partial class BecomeMemberTests : IDisposable
{
    private const string Password = "hemmelig-adgangskode";
    private static readonly string[] TheThreeCallsInOrder = ["POST api/identity/accounts", "POST api/identity/tokens", "POST api/membership/members"];
    private static readonly string[] JoinThenMedlemRole = ["POST api/membership/members", "PUT api/identity/accounts/me/roles/medlem"];
    private static readonly DateTimeOffset ExpiresAt = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly PortalFactory _factory = new();
    private readonly HttpClient _client;

    public BecomeMemberTests()
    {
        // HTTPS, because the cookie is Secure; no auto-redirect, so the tests see the redirects
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Test]
    public async Task BecomeMember_WithANewEmail_CreatesTheAccountJoinsAndRedirectsToTheDashboardLoggedIn()
    {
        // Act
        using HttpResponseMessage response = await BecomeMemberAsync().ConfigureAwait(false);

        // Assert
        Assert.That(_factory.Calls, Is.EqualTo(TheThreeCallsInOrder));
        Assert.That(_factory.Membership.AccessToken, Is.EqualTo(FakeIdentity.AccessToken), "The join didn't get the fresh token.");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(PortalForms.RedirectPath(_client, response), Is.EqualTo(PortalRoutes.Dashboard));
        Assert.That(PortalForms.SetCookie(response, PortalForms.AuthenticationCookie), Is.Not.Null);
        string page = await _client.GetStringAsync(new Uri(PortalRoutes.Dashboard, UriKind.Relative)).ConfigureAwait(false);
        Assert.That(page, Does.Contain("medlem@fitlife.test"));
    }

    [Test]
    public async Task BecomeMember_WithTheStatusPageOnTheFrontPage_ShowsTheMembershipOnTheNextPage()
    {
        // Arrange: in compose the status page owns the front page (DevTools), so a redirect to "/" showed no membership (#1100)
        using var factory = new PortalFactory(devToolsEnabled: true);
        using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        // Act
        using HttpResponseMessage response = await BecomeMemberAsync(client).ConfigureAwait(false);
        string page = WebUtility.HtmlDecode(await client.GetStringAsync(new Uri(PortalForms.RedirectPath(client, response) ?? "/", UriKind.Relative)).ConfigureAwait(false));

        // Assert
        Assert.That(page, Does.Contain("Mit overblik"));
        // The span carries the scoped-CSS attribute, so the status is matched after the id
        Assert.That(page, Does.Match("id=\"dashboard-membership-status\"[^>]*>Aktiv<"), "The next page doesn't show the new membership.");
        Assert.That(page, Does.Contain("<a href=\"mit-medlemskab\""), "The next page doesn't show the member's menu.");
        Assert.That(page, Does.Not.Contain("Systemstatus"));
    }

    [Test]
    public async Task BecomeMember_WhenJoiningFails_LeavesThePersonLoggedInWithTheSentence()
    {
        // Arrange
        _factory.Membership.Failure = new MembershipUnavailableException("Membership is not reachable.");

        // Act
        using HttpResponseMessage response = await BecomeMemberAsync().ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(PortalForms.SetCookie(response, PortalForms.AuthenticationCookie), Is.Not.Null);
        // Razor encodes å and ø, so the test reads the page as a browser shows it
        string page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(page, Does.Contain("Din konto er oprettet, men vi kunne ikke melde dig ind. Prøv igen."));
        Assert.That(page, Does.Not.Contain("id=\"password\""), "The page still asks for the account it just made.");
    }

    [Test]
    public async Task BecomeMember_WhenTheFirstFeeIsNotPaid_StaysOnThePageLoggedInWithTheSentence()
    {
        // Arrange
        _factory.Membership.Answer = JoinMembershipAnswer.PaymentMissing;

        // Act
        using HttpResponseMessage response = await BecomeMemberAsync().ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(PortalForms.SetCookie(response, PortalForms.AuthenticationCookie), Is.Not.Null);
        // Razor encodes å and ø, so the test reads the page as a browser shows it
        string page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(page, Does.Contain("Du er meldt ind, men betalingen mangler. Du kan ikke booke, før den er betalt."));
        Assert.That(page, Does.Not.Contain("<form"));
    }

    [Test]
    public async Task BecomeMember_WhenItFails_NeverWritesThePasswordBackIntoThePage()
    {
        // Arrange
        _factory.Identity.CreateAccountAnswer = CreateAccountAnswer.Rejected;

        // Act
        using HttpResponseMessage response = await BecomeMemberAsync().ConfigureAwait(false);

        // Assert
        // Razor encodes å and ø, so the test reads the page as a browser shows it
        string page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(page, Does.Contain("Skriv en gyldig e-mail og en adgangskode på mindst 8 tegn."));
        Assert.That(page, Does.Not.Contain(Password));
    }

    [Test]
    public async Task BecomeMember_WithoutAName_ShowsTheSentenceAndNeverWritesThePasswordBackIntoThePage()
    {
        // Act
        using HttpResponseMessage response = await BecomeMemberAsync(name: string.Empty).ConfigureAwait(false);

        // Assert
        // Razor encodes å and ø, so the test reads the page as a browser shows it
        string page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(page, Does.Contain("Skriv dit navn."));
        Assert.That(page, Does.Not.Contain(Password));
    }

    [Test]
    public async Task BecomeMember_WithAnEmailThatIsTaken_NeverWritesThePasswordBackIntoThePage()
    {
        // Arrange
        _factory.Identity.CreateAccountAnswer = CreateAccountAnswer.EmailAlreadyTaken;

        // Act
        using HttpResponseMessage response = await BecomeMemberAsync().ConfigureAwait(false);

        // Assert
        string page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(page, Does.Contain(ErrorSentences.EmailAlreadyTaken));
        Assert.That(page, Does.Not.Contain(Password));
    }

    [TestCase(FitLifeRoles.Admin, "Konti")]
    [TestCase(FitLifeRoles.Traener, "Planlæg hold")]
    public async Task BecomeMember_AsStaffLoggedIn_GivesTheRoleMedlemAndShowsTheMembershipWithTheStaffPages(string staffRole, string staffLink)
    {
        // Arrange: the staff token has no Medlem, so Booking answered 403 and Overblik said "Du skal være medlem" (#1101)
        _factory.Identity.LogInToken = FakeIdentity.Jwt(staffRole);
        _factory.Identity.MedlemRoleToken = FakeIdentity.Jwt(staffRole, FitLifeRoles.Medlem);
        await LogInAsync().ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await BecomeMemberLoggedInAsync().ConfigureAwait(false);
        string[] callsOfTheJoin = [.. _factory.Calls];
        string page = WebUtility.HtmlDecode(await _client.GetStringAsync(new Uri(PortalForms.RedirectPath(_client, response) ?? "/", UriKind.Relative)).ConfigureAwait(false));

        // Assert
        Assert.That(callsOfTheJoin[^2..], Is.EqualTo(JoinThenMedlemRole));
        Assert.That(PortalForms.SetCookie(response, PortalForms.AuthenticationCookie), Is.Not.Null, "The cookie wasn't signed again with the fresh token.");
        Assert.That(page, Does.Match("id=\"dashboard-membership-status\"[^>]*>Aktiv<"), "The next page doesn't show the membership.");
        Assert.That(page, Does.Not.Contain("Du skal være medlem"));
        Assert.That(page, Does.Contain(staffLink), "The staff role was lost.");
    }

    [Test]
    public async Task BecomeMember_AsStaffWhoJoinedBefore_GivesTheRoleMedlemInsteadOfSayingAlreadyAMember()
    {
        // Arrange: joined once, but the role wasn't given (Identity was down); pressing again must give it
        _factory.Identity.LogInToken = FakeIdentity.Jwt(FitLifeRoles.Admin);
        _factory.Identity.MedlemRoleToken = FakeIdentity.Jwt(FitLifeRoles.Admin, FitLifeRoles.Medlem);
        _factory.Membership.Answer = JoinMembershipAnswer.AlreadyAMember;
        await LogInAsync().ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await BecomeMemberLoggedInAsync().ConfigureAwait(false);

        // Assert
        Assert.That(_factory.Calls[^1], Is.EqualTo("PUT api/identity/accounts/me/roles/medlem"));
        Assert.That(PortalForms.RedirectPath(_client, response), Is.EqualTo(PortalRoutes.Dashboard));
    }

    [Test]
    public async Task BecomeMember_AsStaffWhenIdentityCantGiveTheRole_ShowsTheSentence()
    {
        // Arrange
        _factory.Identity.LogInToken = FakeIdentity.Jwt(FitLifeRoles.Traener);
        _factory.Identity.MedlemRoleFailure = new IdentityUnavailableException("Identity answered 503.");
        await LogInAsync().ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await BecomeMemberLoggedInAsync().ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        string page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(page, Does.Contain(ErrorSentences.MedlemRoleNotGiven));
    }

    [Test]
    public async Task BecomeMember_AsAMedlemLoggedIn_AsksIdentityForNoRole()
    {
        // Arrange: a token with Medlem already, as every new account has
        await LogInAsync().ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await BecomeMemberLoggedInAsync().ConfigureAwait(false);

        // Assert
        Assert.That(_factory.Calls, Does.Not.Contain("PUT api/identity/accounts/me/roles/medlem"));
        Assert.That(PortalForms.RedirectPath(_client, response), Is.EqualTo(PortalRoutes.Dashboard));
    }

    private async Task LogInAsync()
    {
        string page = await _client.GetStringAsync(new Uri("/log-ind", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields["Fields.Email"] = "personale@fitlife.test";
        fields["Fields.Password"] = Password;
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await _client.PostAsync(new Uri("/log-ind", UriKind.Relative), form).ConfigureAwait(false);
        Assert.That(PortalForms.SetCookie(response, PortalForms.AuthenticationCookie), Is.Not.Null, "The log-in didn't set the cookie.");
    }

    // Logged in, the form asks only for the name
    private async Task<HttpResponseMessage> BecomeMemberLoggedInAsync()
    {
        string page = await _client.GetStringAsync(new Uri("/bliv-medlem", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields["Fields.Name"] = "Pia Personale";
        using var form = new FormUrlEncodedContent(fields);
        return await _client.PostAsync(new Uri("/bliv-medlem", UriKind.Relative), form).ConfigureAwait(false);
    }

    private Task<HttpResponseMessage> BecomeMemberAsync(string name = "Mette Medlem")
    {
        return BecomeMemberAsync(_client, name);
    }

    private static async Task<HttpResponseMessage> BecomeMemberAsync(HttpClient client, string name = "Mette Medlem")
    {
        string page = await client.GetStringAsync(new Uri("/bliv-medlem", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields["Fields.Name"] = name;
        fields["Fields.Email"] = "medlem@fitlife.test";
        fields["Fields.Password"] = Password;
        using var form = new FormUrlEncodedContent(fields);
        return await client.PostAsync(new Uri("/bliv-medlem", UriKind.Relative), form).ConfigureAwait(false);
    }
}
