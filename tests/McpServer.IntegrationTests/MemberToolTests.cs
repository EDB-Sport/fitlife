using System.Net;
using System.Net.Http.Headers;
using System.Text;
using McpServer.Booking;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace McpServer.IntegrationTests;

/// <summary>
/// A member tool called through a real MCP client over HTTP (#704): the <c>Authorization</c> header of the request to <c>/mcp</c>
/// reaches Booking unchanged, through the real <see cref="BookingClient"/> with a stub handler in place of the gateway.
/// </summary>
public sealed class MemberToolTests
{
    private static readonly string Token = new JsonWebTokenHandler().CreateToken(
        new SecurityTokenDescriptor { Claims = new Dictionary<string, object>(StringComparer.Ordinal) { ["scope"] = "reservations:read" } });

    [Test]
    public async Task MemberTool_WithABearerToken_ForwardsItToBooking()
    {
        // Arrange
        using var gateway = new StubGateway();
        using var factory = new GatewayFactory(gateway);
        using HttpClient http = factory.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        await using HttpClientTransport transport = McpFactory.TransportFor(http);
        await using McpClient client = await McpClient.CreateAsync(transport).ConfigureAwait(false);

        // Act
        CallToolResult result = await client.CallToolAsync("list_my_reservations").ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsError, Is.Not.True);
            Assert.That(gateway.Uri?.AbsolutePath, Is.EqualTo("/api/booking/reservations/mine"));
            Assert.That(gateway.SentAuthorization, Is.EqualTo($"Bearer {Token}"));
        });
    }

    /// <summary>The server with the real Booking client, whose requests go to <see cref="StubGateway"/>.</summary>
    private sealed class GatewayFactory(StubGateway gateway) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting(BookingClient.BaseUrlConfigurationKey, "https://gateway.test");
            builder.ConfigureServices(services => services.ConfigureHttpClientDefaults(SendToTheStub));
        }

        private void SendToTheStub(IHttpClientBuilder client)
        {
            client.ConfigurePrimaryHttpMessageHandler(() => gateway);
        }
    }

    /// <summary>The gateway in front of Booking: answers two empty lists and remembers the request.</summary>
    private sealed class StubGateway : HttpMessageHandler
    {
        public Uri? Uri { get; private set; }

        public string? SentAuthorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uri = request.RequestUri;
            SentAuthorization = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"reservations":[],"waitlistEntries":[]}""", Encoding.UTF8, "application/json"),
            });
        }
    }
}
