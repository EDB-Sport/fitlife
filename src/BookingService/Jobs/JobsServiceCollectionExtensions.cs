using FitLife.Health;

namespace BookingService.Jobs;

/// <summary>Registers the service's periodic jobs where the configuration asks for them (<see cref="PeriodicJobServiceCollectionExtensions"/>).</summary>
public static class JobsServiceCollectionExtensions
{
    /// <summary>Adds <see cref="WaitlistClosingJob"/> when <c>WaitlistClosing:Enabled</c> is true (compose sets it, #314).</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The service's configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddWaitlistClosing(this IServiceCollection services, IConfiguration configuration)
    {
        return services.AddPeriodicJob<WaitlistClosingJob>(configuration, "WaitlistClosing");
    }

    /// <summary>Adds <see cref="MembershipEndJob"/> when <c>MembershipEnd:Enabled</c> is true (compose and Azure set it, #913).</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The service's configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMembershipEnd(this IServiceCollection services, IConfiguration configuration)
    {
        return services.AddPeriodicJob<MembershipEndJob>(configuration, "MembershipEnd");
    }
}
