using System.Net;
using System.Reflection;
using System.Text.Json;

namespace TrainingService.IntegrationTests;

/// <summary>The /health endpoint that docker compose --wait and the Azure readiness probe use, with the service's version (#716).</summary>
public sealed class HealthEndpointTests
{
    [Test]
    public async Task GetHealth_ReturnsOkAndHealthyWithTheServiceVersion()
    {
        // Arrange
        using var factory = new TrainingServiceFactory();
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
    public async Task GetAPathWithNoEndpoint_ReturnsNotFound()
    {
        // Arrange: a path with no endpoint answers 404, not 401 (#440)
        using var factory = new TrainingServiceFactory();
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(new Uri("/no-such-path", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    private static string? InformationalVersion()
    {
        return typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
    }
}
