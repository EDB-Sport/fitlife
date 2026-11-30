using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FitLife.Health;

/// <summary>Writes <c>/health</c>'s answer: the overall status and the service's version (#716).</summary>
internal static class HealthCheckResponse
{
    /// <summary>Reads the informational version the SDK gives the assembly.</summary>
    /// <param name="assembly">The service's assembly.</param>
    /// <returns>The informational version, or an empty string when the assembly has none.</returns>
    internal static string InformationalVersionOf(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty;
    }

    /// <summary>Writes the report's status and the version as JSON.</summary>
    /// <param name="context">The request.</param>
    /// <param name="report">The health report.</param>
    /// <param name="version">The service's informational version.</param>
    /// <returns>A task that completes when the answer is written.</returns>
    internal static Task WriteAsync(HttpContext context, HealthReport report, string version)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(report);

        return context.Response.WriteAsJsonAsync(new Body(report.Status.ToString(), version), context.RequestAborted);
    }

    private sealed record Body(
        [property: JsonPropertyName("status")] string Status,
        [property: JsonPropertyName("version")] string Version);
}
