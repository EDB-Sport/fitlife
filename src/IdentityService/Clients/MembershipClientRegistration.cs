using FitLife.Correlation;
using IdentityService.Application;
using Microsoft.Extensions.Http.Resilience;

namespace IdentityService.Clients;

/// <summary>Registers the client Identity asks Membership with (#1101).</summary>
public static class MembershipClientRegistration
{
    /// <summary>
    /// Adds <see cref="MembershipClient"/> as the <see cref="IMembershipClient"/>: a typed client with the address from
    /// <see cref="MembershipClient.BaseUrlConfigurationKey"/>, the correlation ID handler and the standard resilience handler
    /// (time-out, retry, circuit breaker) with its defaults.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddMembershipClient(this IServiceCollection services)
    {
        services.AddTransient<CorrelationIdHandler>();
        services.AddHttpClient<IMembershipClient, MembershipClient>((provider, http) =>
            {
                // Read when the client is made, so the service starts without it (TEAM010: no address literal)
                string baseUrl = provider.GetRequiredService<IConfiguration>()[MembershipClient.BaseUrlConfigurationKey]
                    ?? throw new InvalidOperationException(
                        $"Found no {MembershipClient.BaseUrlConfigurationKey} in configuration. Set it to Membership's address (deploy/compose/services.yml).");
                http.BaseAddress = new Uri(baseUrl, UriKind.Absolute);
            })
            .AddHttpMessageHandler<CorrelationIdHandler>()
            .AddStandardResilienceHandler();

        return services;
    }
}
