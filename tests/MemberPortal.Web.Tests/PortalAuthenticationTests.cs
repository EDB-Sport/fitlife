using System.Security.Claims;
using FitLife.Authentication;
using MemberPortal.Web.Authentication;
using MemberPortal.Web.Clients.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;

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
    public async Task SignInAsync_PutsTheTokensRolesInTheCookie()
    {
        // Arrange
        var authentication = new RecordingAuthentication();
        ServiceProvider services = new ServiceCollection().AddSingleton<IAuthenticationService>(authentication).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        string token = TokenWithRoles(FitLifeRoles.Medlem, FitLifeRoles.Traener);

        // Act
        await PortalAuthentication.SignInAsync(context, "traener@fitlife.test", new TokenResponse(token, ExpiresAt)).ConfigureAwait(false);

        // Assert
        Assert.That(authentication.Principal?.IsInRole(FitLifeRoles.Medlem), Is.True);
        Assert.That(authentication.Principal?.IsInRole(FitLifeRoles.Traener), Is.True);
        Assert.That(authentication.Principal?.IsInRole(FitLifeRoles.Admin), Is.False);
    }

    [Test]
    public async Task SignInAsync_PutsTheTokensAccountIdInTheCookie()
    {
        // Arrange
        var authentication = new RecordingAuthentication();
        ServiceProvider services = new ServiceCollection().AddSingleton<IAuthenticationService>(authentication).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };

        // Act
        await PortalAuthentication.SignInAsync(context, "traener@fitlife.test", new TokenResponse(TokenWithRoles(FitLifeRoles.Traener), ExpiresAt)).ConfigureAwait(false);

        // Assert: /personale/hold shows a Træner the buttons of their own class sessions (#1143)
        Assert.That(authentication.Principal?.GetAccountId(), Is.EqualTo("3f2504e0-4f89-11d3-9a0c-0305e82c3301"));
    }

    [TestCase(FitLifeRoles.Traener, true)]
    [TestCase(FitLifeRoles.Admin, true)]
    [TestCase(FitLifeRoles.Medlem, false)]
    public async Task TraenerOrAdmin_ForACookieWithTheRole_PassesOnlyForStaff(string role, bool passes)
    {
        // Arrange
        ServiceProvider services = new ServiceCollection().AddLogging().AddPortalAuthentication().BuildServiceProvider();
        IAuthorizationService authorization = services.GetRequiredService<IAuthorizationService>();
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], CookieAuthenticationDefaults.AuthenticationScheme));

        // Act
        AuthorizationResult result = await authorization.AuthorizeAsync(user, FitLifePolicies.TraenerOrAdmin).ConfigureAwait(false);

        // Assert
        Assert.That(result.Succeeded, Is.EqualTo(passes));
    }

    [TestCase(FitLifeRoles.Admin, true)]
    [TestCase(FitLifeRoles.Traener, false)]
    [TestCase(FitLifeRoles.Medlem, false)]
    public async Task Admin_ForACookieWithTheRole_PassesOnlyForAdmin(string role, bool passes)
    {
        // Arrange: the policy of /admin/konti (#741)
        ServiceProvider services = new ServiceCollection().AddLogging().AddPortalAuthentication().BuildServiceProvider();
        IAuthorizationService authorization = services.GetRequiredService<IAuthorizationService>();
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], CookieAuthenticationDefaults.AuthenticationScheme));

        // Act
        AuthorizationResult result = await authorization.AuthorizeAsync(user, FitLifePolicies.Admin).ConfigureAwait(false);

        // Assert
        Assert.That(result.Succeeded, Is.EqualTo(passes));
    }

    // An unsigned token: the portal reads the claims of the token Identity just gave it, and never checks the signature
    private static string TokenWithRoles(params string[] roles)
    {
        var claims = new Dictionary<string, object>(StringComparer.Ordinal) { [FitLifeJwt.AccountIdClaim] = "3f2504e0-4f89-11d3-9a0c-0305e82c3301", [FitLifeJwt.RoleClaim] = roles };
        return new JsonWebTokenHandler().CreateToken(new Microsoft.IdentityModel.Tokens.SecurityTokenDescriptor { Claims = claims });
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
