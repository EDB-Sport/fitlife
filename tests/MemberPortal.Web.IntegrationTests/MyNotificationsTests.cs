using System.Net;
using FitLife.Authentication;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Notification;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// <c>/mine-beskeder</c> needs a log-in and the role Medlem (#1028): through the real pipeline, a staff-only account is
/// sent to the portal's access-denied page, and a member sees their own notifications.
/// </summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // a new portal and cookie jar per test
public sealed class MyNotificationsTests : IDisposable
{
    private const string Password = "hemmelig-adgangskode";

    private readonly PortalFactory _factory = new();
    private readonly HttpClient _client;

    public MyNotificationsTests()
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
    public async Task MyNotifications_WithoutLogIn_RedirectsToLogInd()
    {
        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri("/mine-beskeder", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(PortalForms.RedirectPath(_client, response), Is.EqualTo("/log-ind"));
    }

    [Test]
    public async Task MyNotifications_AsAMember_ShowsTheirNotifications()
    {
        // Arrange: the member's own token is what the page's client sends
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Medlem).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri("/mine-beskeder", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        string page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.Multiple(() =>
        {
            Assert.That(logIn.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(_factory.Notifications.MineCalls, Is.EqualTo(1));
            Assert.That(page, Does.Contain("Dit medlemskab er sat på pause."));
            Assert.That(page, Does.Contain("02-12-2026 08:00"));
        });
    }

    [Test]
    public async Task MyNotifications_AsStaffWithoutMedlem_IsNotShown()
    {
        // Arrange: a staff-only cookie lacks the page's Medlem policy
        using HttpResponseMessage logIn = await LogInAsync(FitLifeRoles.Traener).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri("/mine-beskeder", UriKind.Relative)).ConfigureAwait(false);

        // Assert: the pipeline sends them to the portal's own page, and Notification is never asked
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(PortalForms.RedirectPath(_client, response), Is.EqualTo(PortalRoutes.AccessDenied));
        Assert.That(_factory.Notifications.MineCalls, Is.Zero);
    }

    private async Task<HttpResponseMessage> LogInAsync(string role)
    {
        _factory.Identity.Role = role;
        string page = await _client.GetStringAsync(new Uri("/log-ind", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields["Fields.Email"] = "medlem@fitlife.test";
        fields["Fields.Password"] = Password;
        using var form = new FormUrlEncodedContent(fields);
        return await _client.PostAsync(new Uri("/log-ind", UriKind.Relative), form).ConfigureAwait(false);
    }

    private sealed class FakeIdentity : IIdentityClient
    {
        public string Role { get; set; } = FitLifeRoles.Medlem;

        public Task<IReadOnlyList<AccountResponse>> GetAccountsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This page lists no accounts.");
        }

        public Task GiveTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This page gives no role.");
        }

        public Task<TakeTraenerAnswer> TakeTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This page takes no role.");
        }

        public Task<CreateAccountAnswer> CreateAccountAsync(CreateAccountRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This page creates no account.");
        }

        private static readonly DateTimeOffset ExpiresAt = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public Task<TokenResponse?> LogInAsync(LogInRequest request, CancellationToken cancellationToken)
        {
            // An unsigned token with the role, as the cookie reads it (#774)
            var claims = new Dictionary<string, object>(StringComparer.Ordinal) { [FitLifeJwt.AccountIdClaim] = Guid.NewGuid().ToString(), [FitLifeJwt.RoleClaim] = new[] { Role } };
            string token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor { Claims = claims });
            return Task.FromResult<TokenResponse?>(new TokenResponse(token, ExpiresAt));
        }
    }

    private sealed class FakeNotification : INotificationClient
    {
        public int MineCalls { get; private set; }

        public Task<IReadOnlyList<NotificationResponse>> GetForMemberAsync(string memberId, string? accessToken, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The member's own page reads only /notifications/mine.");
        }

        public Task<IReadOnlyList<NotificationResponse>> GetMineAsync(CancellationToken cancellationToken)
        {
            MineCalls++;
            IReadOnlyList<NotificationResponse> entries =
            [
                new NotificationResponse(
                    "notification-1", "member-1", "MembershipPaused", "Dit medlemskab er sat på pause.", new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.FromHours(1))),
            ];
            return Task.FromResult(entries);
        }

        public Task<ClientResult<int>> SendFromTrainerAsync(Guid? memberId, string text, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The member's own page sends nothing.");
        }
    }

    private sealed class PortalFactory : WebApplicationFactory<Program>
    {
        public FakeIdentity Identity { get; } = new();

        public FakeNotification Notifications { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IIdentityClient>(Identity);
                services.AddSingleton<INotificationClient>(Notifications);
            });
        }
    }
}
