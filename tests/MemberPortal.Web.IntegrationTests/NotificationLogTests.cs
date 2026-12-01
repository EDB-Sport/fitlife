using System.Net;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Notification;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// <c>/personale/beskeder</c> is staff only (#740): through the real pipeline, a member's cookie never reaches the page,
/// because only the real pipeline reads the page's <c>[Authorize(Policy = TraenerOrAdmin)]</c>.
/// </summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // a new portal and cookie jar per test
public sealed class NotificationLogTests : IDisposable
{
    private const string Password = "hemmelig-adgangskode";

    private readonly PortalFactory _factory = new();
    private readonly HttpClient _client;

    public NotificationLogTests()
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
    public async Task NotificationLog_AsAMember_IsNotShown()
    {
        // Arrange: a member's cookie, with no staff role
        using HttpResponseMessage logIn = await LogInAsync().ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await _client.GetAsync(new Uri("/personale/beskeder", UriKind.Relative)).ConfigureAwait(false);

        // Assert: the pipeline sends a member to the portal's own page (#896), and Notification is never asked
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(PortalForms.RedirectPath(_client, response), Is.EqualTo(PortalRoutes.AccessDenied));
        Assert.That(_factory.Notifications.Calls, Is.Zero);
    }

    private async Task<HttpResponseMessage> LogInAsync()
    {
        string page = await _client.GetStringAsync(new Uri("/log-ind", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(page);
        fields["Fields.Email"] = "medlem@fitlife.test";
        fields["Fields.Password"] = Password;
        using var form = new FormUrlEncodedContent(fields);
        return await _client.PostAsync(new Uri("/log-ind", UriKind.Relative), form).ConfigureAwait(false);
    }

    private sealed class FakeIdentity : IIdentityClient
    {
        public Task<IReadOnlyList<AccountResponse>> GetAccountsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This test lists no accounts.");
        }

        public Task GiveTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This test gives no role.");
        }

        public Task<TakeTraenerAnswer> TakeTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This test takes no role.");
        }

        private static readonly DateTimeOffset ExpiresAt = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

        // An unsigned token, so the cookie has the login and none of the roles
        public const string AccessToken = "header.payload.signature-for-the-test";

        public Task<CreateAccountAnswer> CreateAccountAsync(CreateAccountRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The staff page creates no account.");
        }

        public Task<TokenResponse?> LogInAsync(LogInRequest request, CancellationToken cancellationToken)
        {
            return Task.FromResult<TokenResponse?>(new TokenResponse(AccessToken, ExpiresAt));
        }
    }

    private sealed class FakeNotification : INotificationClient
    {
        public int Calls { get; private set; }

        public Task<IReadOnlyList<NotificationResponse>> GetForMemberAsync(string memberId, string? accessToken, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<IReadOnlyList<NotificationResponse>>([]);
        }
    }

    private sealed class PortalFactory : WebApplicationFactory<Program>
    {
        public FakeNotification Notifications { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IIdentityClient>(new FakeIdentity());
                services.AddSingleton<INotificationClient>(Notifications);
            });
        }
    }
}
