using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>The cookie scheme: a logged-in person's ticket with the token in its properties, or nobody.</summary>
internal sealed class FakeCookieAuthentication(string? accessToken) : IAuthenticationService
{
    /// <summary>A request whose cookie scheme is this one.</summary>
    /// <returns>The request.</returns>
    public DefaultHttpContext Context()
    {
        ServiceProvider services = new ServiceCollection().AddSingleton<IAuthenticationService>(this).BuildServiceProvider();
        return new DefaultHttpContext { RequestServices = services };
    }

    public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme)
    {
        if (accessToken is null || !string.Equals(scheme, CookieAuthenticationDefaults.AuthenticationScheme, StringComparison.Ordinal))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var properties = new AuthenticationProperties();
        properties.StoreTokens([new AuthenticationToken { Name = "access_token", Value = accessToken }]);
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "medlem@fitlife.test")], CookieAuthenticationDefaults.AuthenticationScheme));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, properties, CookieAuthenticationDefaults.AuthenticationScheme)));
    }

    public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
    {
        throw new NotSupportedException();
    }

    public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
    {
        throw new NotSupportedException();
    }

    public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
    {
        throw new NotSupportedException();
    }

    public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
    {
        throw new NotSupportedException();
    }
}
