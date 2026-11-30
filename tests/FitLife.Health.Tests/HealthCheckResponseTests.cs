using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FitLife.Health.Tests;

/// <summary>The /health answer carries the service's version, so the status page can show it (#716).</summary>
public sealed class HealthCheckResponseTests
{
    [Test]
    public async Task WriteAsync_WritesTheStatusAndTheVersionAsJson()
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var report = new HealthReport(new Dictionary<string, HealthReportEntry>(StringComparer.Ordinal), HealthStatus.Healthy, TimeSpan.Zero);

        // Act
        await HealthCheckResponse.WriteAsync(context, report, "0.4.2").ConfigureAwait(false);

        // Assert
        Assert.That(context.Response.ContentType, Does.StartWith("application/json"));
        context.Response.Body.Position = 0;
        using JsonDocument body = await JsonDocument.ParseAsync(context.Response.Body).ConfigureAwait(false);
        Assert.That(body.RootElement.GetProperty("status").GetString(), Is.EqualTo("Healthy"));
        Assert.That(body.RootElement.GetProperty("version").GetString(), Is.EqualTo("0.4.2"));
    }

    [Test]
    public void InformationalVersionOf_ReadsTheAssemblysInformationalVersion()
    {
        // Arrange
        Assembly assembly = typeof(HealthCheckResponseTests).Assembly;

        // Act
        string version = HealthCheckResponse.InformationalVersionOf(assembly);

        // Assert
        Assert.That(
            version,
            Is.EqualTo(assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion));
    }
}
