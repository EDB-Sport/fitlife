using System.Security.Claims;
using FitLife.Authentication;
using MemberPortal.Web.Authentication;
using MemberPortal.Web.Clients.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// <see cref="PortalAuthentication.SignInAsync"/> signs the person in with the cookie (#206): the ticket ends when the
/// token does, and the token is in the ticket's properties.
/// </summary>
public sealed class PortalAuthenticationTests
{
    private static readonly DateTimeOffset ExpiresAt = new(2026, 11, 26, 15, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task SignInAsync_SignsInWithTheCookieTheEmailTheTokenAndItsExpiry()
    {
        // Arrange
        var authentication = new RecordingAuthentication();
        ServiceProvider services = new ServiceCollection().AddSingleton<IAuthenticationService>(authentication).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };

        // Act
        await PortalAuthentication.SignInAsync(context, "medlem@fitlife.test", new TokenResponse("header.payload.signature", ExpiresAt)).ConfigureAwait(false);

        // Assert
        Assert.That(authentication.Scheme, Is.EqualTo(CookieAuthenticationDefaults.AuthenticationScheme));
        Assert.That(authentication.Principal?.Identity?.Name, Is.EqualTo("medlem@fitlife.test"));
        Assert.That(authentication.Properties?.ExpiresUtc, Is.EqualTo(ExpiresAt));
        Assert.That(authentication.Properties?.GetTokenValue(PortalAuthentication.AccessTokenName), Is.EqualTo("header.payload.signature"));
    }

    [Test]
    public async Task SignInAsync_PutsEachRoleOfTheTokenInTheCookie()
    {
        // Arrange
        var authentication = new RecordingAuthentication();
        HttpContext context = Context(authentication);

        // Act
        await PortalAuthentication.SignInAsync(context, "traener@fitlife.test", new TokenResponse(TestTokens.WithRoles("Medlem", "Træner"), ExpiresAt)).ConfigureAwait(false);

        // Assert
        Assert.That(authentication.Principal?.IsInRole("Medlem"), Is.True);
        Assert.That(authentication.Principal?.IsInRole("Træner"), Is.True);
        Assert.That(authentication.Principal?.IsInRole("Admin"), Is.False);
    }

    [Test]
    public async Task SignInAsync_WithOneRole_PutsItInTheCookie()
    {
        // Arrange
        var authentication = new RecordingAuthentication();
        HttpContext context = Context(authentication);

        // Act
        await PortalAuthentication.SignInAsync(context, "admin@fitlife.test", new TokenResponse(TestTokens.WithRoles("Admin"), ExpiresAt)).ConfigureAwait(false);

        // Assert
        Assert.That(authentication.Principal?.IsInRole("Admin"), Is.True);
    }

    [Test]
    public async Task SignInAsync_WithATokenThatIsNoJwt_SignsInWithoutRoles()
    {
        // Arrange
        var authentication = new RecordingAuthentication();
        HttpContext context = Context(authentication);

        // Act
        await PortalAuthentication.SignInAsync(context, "medlem@fitlife.test", new TokenResponse("header.payload.signature", ExpiresAt)).ConfigureAwait(false);

        // Assert
        Assert.That(authentication.Principal?.Identity?.Name, Is.EqualTo("medlem@fitlife.test"));
        Assert.That(authentication.Principal?.Claims.Where(claim => string.Equals(claim.Type, ClaimTypes.Role, StringComparison.Ordinal)), Is.Empty);
    }

    [TestCase("Admin", true)]
    [TestCase("Træner", false)]
    [TestCase("Medlem", false)]
    public async Task AdminPolicy_NeedsTheRoleAdmin(string role, bool allowed)
    {
        // Arrange
        using ServiceProvider services = new ServiceCollection().AddLogging().AddPortalAuthentication().BuildServiceProvider();
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "konto@fitlife.test"), new Claim(ClaimTypes.Role, role)], CookieAuthenticationDefaults.AuthenticationScheme));

        // Act
        AuthorizationResult result = await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, FitLifePolicies.Admin).ConfigureAwait(false);

        // Assert
        Assert.That(result.Succeeded, Is.EqualTo(allowed));
    }

    private static DefaultHttpContext Context(RecordingAuthentication authentication)
    {
        ServiceProvider services = new ServiceCollection().AddSingleton<IAuthenticationService>(authentication).BuildServiceProvider();
        return new DefaultHttpContext { RequestServices = services };
    }

    /// <summary>The authentication service: remembers the sign-in.</summary>
    private sealed class RecordingAuthentication : IAuthenticationService
    {
        public string? Scheme { get; private set; }

        public ClaimsPrincipal? Principal { get; private set; }

        public AuthenticationProperties? Properties { get; private set; }

        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
        {
            Scheme = scheme;
            Principal = principal;
            Properties = properties;
            return Task.CompletedTask;
        }

        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme)
        {
            throw new NotSupportedException();
        }

        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
        {
            throw new NotSupportedException();
        }

        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
        {
            throw new NotSupportedException();
        }

        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
        {
            throw new NotSupportedException();
        }
    }
}
