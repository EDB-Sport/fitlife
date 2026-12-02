using System.Net;
using FitLife.Authentication;
using MemberPortal.Web.Clients.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MemberPortal.Web.IntegrationTests;

/// <summary>
/// The status page's demo log-in through the real pipeline, with a fake Identity (#718): the form post sets the same
/// cookie as <c>/log-ind</c>, so the next page works as that role, and no page carries the token.
/// </summary>
[TestFixture]
public sealed class StatusPageDemoLogInTests
{
    private const string AccountId = "3f2504e0-4f89-11d3-9a0c-0305e82c3301";

    [Test]
    public async Task DemoLogIn_AsAdmin_SetsTheCookieAndTheNextPageWorksAsThatRole()
    {
        // Arrange
        var claims = new Dictionary<string, object>(StringComparer.Ordinal) { [FitLifeJwt.AccountIdClaim] = AccountId, [FitLifeJwt.RoleClaim] = FitLifeRoles.Admin };
        string token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor { Claims = claims });
        using var factory = new DemoFactory(new FakeIdentity(token));
        // HTTPS, because the cookie is Secure; no auto-redirect, so the test sees the redirect
        using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        string frontPage = await client.GetStringAsync(new Uri("/", UriKind.Relative)).ConfigureAwait(false);
        Dictionary<string, string> fields = PortalForms.HiddenFields(frontPage);
        fields["_handler"] = $"demo-log-ind-{FitLifeRoles.Admin}";

        // Act
        using var form = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await client.PostAsync(new Uri("/", UriKind.Relative), form).ConfigureAwait(false);
        string next = WebUtility.HtmlDecode(await client.GetStringAsync(new Uri("/", UriKind.Relative)).ConfigureAwait(false));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(PortalForms.RedirectPath(client, response), Is.EqualTo("/"));
        Assert.That(PortalForms.SetCookie(response, PortalForms.AuthenticationCookie), Is.Not.Null);
        Assert.That(next, Does.Contain("admin@fitlife.example"));
        Assert.That(next, Does.Contain("href=\"personale/beskeder\""), "the staff link of the menu");
        Assert.That(next, Does.Contain(AccountId));
        Assert.That(next, Does.Not.Contain(token));
    }

    private sealed class FakeIdentity(string accessToken) : IIdentityClient
    {
        public Task<CreateAccountAnswer> CreateAccountAsync(CreateAccountRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("Logging in creates no account.");
        }

        public Task<TokenResponse?> LogInAsync(LogInRequest request, CancellationToken cancellationToken)
        {
            return Task.FromResult<TokenResponse?>(new TokenResponse(accessToken, DateTimeOffset.UtcNow.AddHours(1)));
        }

        public Task<IReadOnlyList<AccountResponse>> GetAccountsAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The demo log-in lists no accounts.");
        }

        public Task<TokenResponse?> GiveMyMedlemRoleAsync(CancellationToken cancellationToken)
        {
            throw new NotSupportedException("This test gives no role Medlem.");
        }

        public Task GiveTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The demo log-in gives no role.");
        }

        public Task<TakeTraenerAnswer> TakeTraenerAsync(Guid accountId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The demo log-in takes no role.");
        }
    }

    private sealed class DemoFactory(IIdentityClient identity) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("DevTools:Enabled", "true");
            builder.UseSetting("DevTools:DemoAdminPassword", "the-admin-setting");
            builder.ConfigureTestServices(services => services.AddSingleton(identity));
        }
    }
}
