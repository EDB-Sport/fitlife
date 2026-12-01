namespace MembershipService.Jobs;

/// <summary>Registers <see cref="PaymentDeadlineJob"/> where the configuration asks for it (#863).</summary>
public static class PaymentDeadlineServiceCollectionExtensions
{
    /// <summary>Adds the job when <c>PaymentDeadline:Enabled</c> is true (compose sets it); otherwise adds nothing.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The service's configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddPaymentDeadline(this IServiceCollection services, IConfiguration configuration)
    {
        if (configuration.GetValue<bool>("PaymentDeadline:Enabled"))
        {
            services.AddHostedService<PaymentDeadlineJob>();
        }

        return services;
    }
}
