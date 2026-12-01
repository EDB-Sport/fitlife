using System.Net;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

namespace BookingService.IntegrationTests;

/// <summary>The /health endpoint that docker compose --wait and the Azure probes use, with the service's version (#716).</summary>
public sealed class HealthEndpointTests
{
    [Test]
    public async Task GetHealth_ReturnsOkAndHealthyWithTheServiceVersion()
    {
        // Arrange
        using var app = new WebApplicationFactory<Program>();
        using WebApplicationFactory<Program> factory = app.WithWebHostBuilder(host => host.ConfigureTestServices(services => services.WithoutRabbitMqHealthChecks()));
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/health", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(body.RootElement.GetProperty("status").GetString(), Is.EqualTo("Healthy"));
        Assert.That(body.RootElement.GetProperty("version").GetString(), Is.EqualTo(InformationalVersion()));
    }

    [Test]
    public async Task GetHealth_RabbitMqNotReachable_ReturnsServiceUnavailable()
    {
        // Arrange: nothing listens on port 1, so the MembershipPaused consumer never binds its queue (#243, #258)
        using var app = new WebApplicationFactory<Program>();
        using WebApplicationFactory<Program> factory = app.WithWebHostBuilder(host => host.UseSetting("RabbitMq:Port", "1"));
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/health", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
    }

    [Test]
    public async Task GetHealthLive_RabbitMqNotReachable_ReturnsOkAndHealthy()
    {
        // Arrange: the liveness probe runs no dependency check, so a RabbitMQ outage never restarts the container (#303, #243)
        using var app = new WebApplicationFactory<Program>();
        using WebApplicationFactory<Program> factory = app.WithWebHostBuilder(host => host.UseSetting("RabbitMq:Port", "1"));
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/health/live", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync().ConfigureAwait(false), Is.EqualTo("Healthy"));
    }

    private static string? InformationalVersion()
    {
        return typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
    }
}
