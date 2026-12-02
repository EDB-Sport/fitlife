namespace BookingService.Jobs;

/// <summary>Registers <see cref="PendingEventsJob"/> (#980).</summary>
public static class PendingEventsServiceCollectionExtensions
{
    /// <summary>Adds the job, always: without it no event of Booking's is published. Its interval is <c>PendingEvents:Interval</c>.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The service's configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddPendingEvents(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<PendingEventsOptions>(configuration.GetSection(PendingEventsOptions.Section));
        services.AddSingleton<PendingEventsJob>(); // a singleton, so a test can run it once (BookingApiFactory)
        services.AddHostedService(provider => provider.GetRequiredService<PendingEventsJob>());
        return services;
    }
}
