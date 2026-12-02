using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FitLife.Health;

/// <summary>Registers a <see cref="PeriodicJob"/> where the configuration asks for it (#1074).</summary>
public static class PeriodicJobServiceCollectionExtensions
{
    /// <summary>Adds the job when <c>&lt;section&gt;:Enabled</c> is true; otherwise adds nothing.</summary>
    /// <typeparam name="TJob">The job.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The service's configuration.</param>
    /// <param name="section">The job's configuration section, e.g. <c>MonthlyCharge</c>.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddPeriodicJob<TJob>(this IServiceCollection services, IConfiguration configuration, string section)
        where TJob : PeriodicJob
    {
        if (configuration.GetValue<bool>($"{section}:Enabled"))
        {
            services.AddHostedService<TJob>();
        }

        return services;
    }
}
