using System.Net;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace NotificationService.IntegrationTests;

/// <summary>The /health endpoint that docker compose --wait and the Azure readiness probe use: healthy only once events are consumed (#258), with the service's version (#716), and /health/live for the liveness probe (#303).</summary>
public sealed class HealthEndpointTests
{
    [Test]
    public async Task GetHealth_OnceConsuming_ReturnsOkAndHealthyWithTheServiceVersion()
    {
        // Arrange
        using var factory = new NotificationServiceFactory();
        using HttpClient client = factory.CreateClient();
        await factory.WaitUntilConsumingAsync().ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/health", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.That(body.RootElement.GetProperty("status").GetString(), Is.EqualTo("Healthy"));
        Assert.That(body.RootElement.GetProperty("version").GetString(), Is.EqualTo(InformationalVersion()));
    }

    [Test]
    public async Task GetHealth_RabbitMqNotReachable_ReturnsServiceUnavailable()
    {
        // Arrange: nothing listens on port 1, so the consumer never binds its queue
        using var app = new NotificationServiceFactory();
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
        // Arrange: nothing listens on port 1, so the consumer never binds its queue
        using var app = new NotificationServiceFactory();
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
