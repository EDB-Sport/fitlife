namespace BookingService.Jobs;

/// <summary>Registers <see cref="MembershipEndJob"/> where the configuration asks for it (#913).</summary>
public static class MembershipEndServiceCollectionExtensions
{
    /// <summary>Adds the job when <c>MembershipEnd:Enabled</c> is true (compose and Azure set it); otherwise adds nothing.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The service's configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMembershipEnd(this IServiceCollection services, IConfiguration configuration)
    {
        if (configuration.GetValue<bool>("MembershipEnd:Enabled"))
        {
            services.AddHostedService<MembershipEndJob>();
        }

        return services;
    }
}
