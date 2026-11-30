using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The authentication cookie behind a component: keeps the ticket of the last sign-in and answers it on the next read,
/// as the cookie does on the browser's next request.
/// </summary>
internal sealed class FakeCookie : IAuthenticationService
{
    public AuthenticationTicket? Ticket { get; private set; }

    /// <summary>A request that carries this cookie.</summary>
    public HttpContext Request()
    {
        ServiceProvider services = new ServiceCollection().AddSingleton<IAuthenticationService>(this).BuildServiceProvider();
        return new DefaultHttpContext { RequestServices = services };
    }

    public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
    {
        Ticket = new AuthenticationTicket(principal, properties, scheme ?? string.Empty);
        return Task.CompletedTask;
    }

    public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme)
    {
        if (Ticket is null)
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        return Task.FromResult(AuthenticateResult.Success(Ticket));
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
