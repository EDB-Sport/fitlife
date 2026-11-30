namespace MembershipService.Jobs;

/// <summary>Registers <see cref="MonthlyChargeJob"/> where the configuration asks for it (#753).</summary>
public static class MonthlyChargeServiceCollectionExtensions
{
    /// <summary>Adds the job when <c>MonthlyCharge:Enabled</c> is true (compose sets it); otherwise adds nothing.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The service's configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMonthlyCharge(this IServiceCollection services, IConfiguration configuration)
    {
        if (configuration.GetValue<bool>("MonthlyCharge:Enabled"))
        {
            services.AddHostedService<MonthlyChargeJob>();
        }

        return services;
    }
}
