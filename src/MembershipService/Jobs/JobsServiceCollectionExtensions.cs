using FitLife.Health;

namespace MembershipService.Jobs;

/// <summary>Registers the service's periodic jobs where the configuration asks for them (<see cref="PeriodicJobServiceCollectionExtensions"/>).</summary>
public static class JobsServiceCollectionExtensions
{
    /// <summary>Adds <see cref="MonthlyChargeJob"/> when <c>MonthlyCharge:Enabled</c> is true (compose sets it, #753).</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The service's configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMonthlyCharge(this IServiceCollection services, IConfiguration configuration)
    {
        return services.AddPeriodicJob<MonthlyChargeJob>(configuration, "MonthlyCharge");
    }

    /// <summary>Adds <see cref="PaymentDeadlineJob"/> when <c>PaymentDeadline:Enabled</c> is true (compose sets it, #863).</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The service's configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddPaymentDeadline(this IServiceCollection services, IConfiguration configuration)
    {
        return services.AddPeriodicJob<PaymentDeadlineJob>(configuration, "PaymentDeadline");
    }
}
