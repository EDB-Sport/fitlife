using FitLife.Correlation;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MemberPortal.Web.DevTools;

/// <summary>Registers the status page's readers. <c>Program.cs</c> calls them only when <c>DevTools:Enabled</c> is on.</summary>
public static class ServiceStatusRegistration
{
    // One slow service must not keep the page waiting (#714)
    private static readonly TimeSpan TimeoutPerService = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Adds <see cref="ServiceStatusReader"/> as the <see cref="IServiceStatusReader"/>: a typed client with a timeout of
    /// 2 seconds per service and the correlation ID handler.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddServiceStatusReader(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.AddTransient<CorrelationIdHandler>();
        services.AddHttpClient<IServiceStatusReader, ServiceStatusReader>(http => http.Timeout = TimeoutPerService)
            .AddHttpMessageHandler<CorrelationIdHandler>();

        return services;
    }

    /// <summary>
    /// Adds <see cref="QueueStatusReader"/> as the <see cref="IQueueStatusReader"/>: a typed client with the same
    /// 2-second timeout and the correlation ID handler.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddQueueStatusReader(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddTransient<CorrelationIdHandler>();
        services.AddHttpClient<IQueueStatusReader, QueueStatusReader>(http => http.Timeout = TimeoutPerService)
            .AddHttpMessageHandler<CorrelationIdHandler>();

        return services;
    }
}
