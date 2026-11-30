using System.Net;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace BookingService.IntegrationTests;

/// <summary>The /health endpoint that docker compose --wait and the Azure probes use, with the service's version (#716).</summary>
public sealed class HealthEndpointTests
{
    [Test]
    public async Task GetHealth_ReturnsOkAndHealthyWithTheServiceVersion()
    {
        // Arrange
        using var factory = new WebApplicationFactory<Program>();
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/health", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(body.RootElement.GetProperty("status").GetString(), Is.EqualTo("Healthy"));
        Assert.That(body.RootElement.GetProperty("version").GetString(), Is.EqualTo(InformationalVersion()));
    }

    private static string? InformationalVersion()
    {
        return typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
    }
}
