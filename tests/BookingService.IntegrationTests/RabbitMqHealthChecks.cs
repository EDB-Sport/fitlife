using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace BookingService.IntegrationTests;

/// <summary>No RabbitMQ in these tests: the consumers' health checks (#258) are left out, so /health speaks for the rest (#243).</summary>
internal static class RabbitMqHealthChecks
{
    /// <summary>Removes every <c>rabbitmq-*</c> health check; the consumers keep trying to connect in the background.</summary>
    /// <param name="services">The app's services.</param>
    /// <returns>The same services.</returns>
    public static IServiceCollection WithoutRabbitMqHealthChecks(this IServiceCollection services)
    {
        return services.Configure<HealthCheckServiceOptions>(options =>
        {
            foreach (HealthCheckRegistration registration in options.Registrations.Where(check => check.Name.StartsWith("rabbitmq-", StringComparison.Ordinal)).ToList())
            {
                options.Registrations.Remove(registration);
            }
        });
    }
}
