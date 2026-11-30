using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Routing;

namespace FitLife.Health;

/// <summary>Maps the services' <c>/health</c> with the running version in its answer (#716).</summary>
public static class HealthCheckExtensions
{
    /// <summary>
    /// Maps <c>/health</c>. The answer is JSON with the overall <c>status</c> and the service's <c>version</c>; the status
    /// code is the one the health checks give, so the compose health checks and the Azure probes are unchanged.
    /// </summary>
    /// <param name="endpoints">The app's endpoints.</param>
    /// <param name="serviceAssembly">The running service's assembly, e.g. <c>typeof(Program).Assembly</c>.</param>
    /// <returns>The endpoint's builder, so the endpoint can be marked anonymous.</returns>
    public static IEndpointConventionBuilder MapFitLifeHealthChecks(this IEndpointRouteBuilder endpoints, Assembly serviceAssembly)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(serviceAssembly);
        string version = HealthCheckResponse.InformationalVersionOf(serviceAssembly);

        return endpoints.MapHealthChecks("/health", new HealthCheckOptions
        {
            ResponseWriter = (context, report) => HealthCheckResponse.WriteAsync(context, report, version),
        });
    }
}
