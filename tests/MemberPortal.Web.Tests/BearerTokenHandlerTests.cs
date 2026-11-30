using System.Net;
using System.Security.Claims;
using MemberPortal.Web.Clients;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// <see cref="BearerTokenHandler"/> sends the logged-in person's token to the services (#206). The token comes from the
/// authentication cookie of the request that is being served.
/// </summary>
public sealed class BearerTokenHandlerTests
{
    [Test]
    public async Task BearerTokenHandler_WhenLoggedIn_AddsTheBearerHeader()
    {
        // Arrange
        DefaultHttpContext context = Context(new FakeCookieAuthentication("header.payload.signature"));

        // Act
        HttpRequestMessage sent = await Send(context).ConfigureAwait(false);

        // Assert
        Assert.That(sent.Headers.Authorization?.ToString(), Is.EqualTo("Bearer header.payload.signature"));
    }

    [Test]
    public async Task BearerTokenHandler_WhenNotLoggedIn_AddsNoHeader()
    {
        // Arrange
        DefaultHttpContext context = Context(new FakeCookieAuthentication(accessToken: null));

        // Act
        HttpRequestMessage sent = await Send(context).ConfigureAwait(false);

        // Assert
        Assert.That(sent.Headers.Authorization, Is.Null);
    }

    [Test]
    public async Task BearerTokenHandler_OutsideARequest_AddsNoHeader()
    {
        // Arrange & Act
        HttpRequestMessage sent = await Send(context: null).ConfigureAwait(false);

        // Assert
        Assert.That(sent.Headers.Authorization, Is.Null);
    }

    private static DefaultHttpContext Context(FakeCookieAuthentication authentication)
    {
        return authentication.Context();
    }

    private static async Task<HttpRequestMessage> Send(HttpContext? context)
    {
        using var service = new RecordingService();
        using var handler = new BearerTokenHandler(new HttpContextAccessor { HttpContext = context }) { InnerHandler = service };
        using var invoker = new HttpMessageInvoker(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("https://gateway.test/api/booking/class-sessions"));

        using HttpResponseMessage response = await invoker.SendAsync(request, CancellationToken.None).ConfigureAwait(false);

        Assert.That(service.Request, Is.Not.Null, "The handler passed no request on.");
        return service.Request ?? throw new InvalidOperationException("Unreachable after the assertion.");
    }

    /// <summary>The service behind the gateway: remembers the request and answers 200.</summary>
    private sealed class RecordingService : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
