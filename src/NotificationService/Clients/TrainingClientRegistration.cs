using FitLife.Correlation;
using Microsoft.Extensions.Http.Resilience;

namespace NotificationService.Clients;

/// <summary>Registers the client Notification asks Training with.</summary>
public static class TrainingClientRegistration
{
    /// <summary>The configuration section of the resilience settings, in the shape of <see cref="HttpStandardResilienceOptions"/> (<c>appsettings.json</c>).</summary>
    public const string ResilienceConfigurationKey = "Training:Resilience";

    /// <summary>
    /// Adds <see cref="TrainingClient"/> as the <see cref="ITrainingClient"/>: a typed client with the address from
    /// <see cref="TrainingClient.BaseUrlConfigurationKey"/>, the correlation ID handler and the standard resilience handler
    /// (time-out, retry, circuit breaker) with the settings of <see cref="ResilienceConfigurationKey"/> (#991). Without that
    /// section the first call throws and names the key: the library's defaults, up to 30 s in all, are nobody's choice.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddTrainingClient(this IServiceCollection services)
    {
        return services.AddTrainingClient(configureResilience: static _ => { }, requireSettings: true);
    }

    /// <summary>As <see cref="AddTrainingClient(IServiceCollection)"/>, but the settings section is optional; the tests shorten the resilience delays here.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configureResilience">Changes the standard handler's options after the configuration has set them; production changes nothing.</param>
    /// <returns>The service collection.</returns>
    internal static IServiceCollection AddTrainingClient(this IServiceCollection services, Action<HttpStandardResilienceOptions> configureResilience)
    {
        return services.AddTrainingClient(configureResilience, requireSettings: false);
    }

    private static IServiceCollection AddTrainingClient(
        this IServiceCollection services, Action<HttpStandardResilienceOptions> configureResilience, bool requireSettings)
    {
        services.AddTransient<CorrelationIdHandler>();
        services.AddHttpClient<ITrainingClient, TrainingClient>((provider, http) =>
            {
                // Read when the client is made, so the service starts without it (TEAM010: no address literal)
                string baseUrl = provider.GetRequiredService<IConfiguration>()[TrainingClient.BaseUrlConfigurationKey]
                    ?? throw new InvalidOperationException(
                        $"Found no {TrainingClient.BaseUrlConfigurationKey} in configuration. Set it to Training's address (deploy/compose/services.yml).");
                http.BaseAddress = new Uri(baseUrl, UriKind.Absolute);
            })
            .AddHttpMessageHandler<CorrelationIdHandler>()
            .AddStandardResilienceHandler()
            .Configure((options, provider) =>
            {
                IConfigurationSection settings = provider.GetRequiredService<IConfiguration>().GetSection(ResilienceConfigurationKey);
                if (requireSettings && !settings.Exists())
                {
                    throw new InvalidOperationException($"Found no {ResilienceConfigurationKey} in configuration. Set it in appsettings.json (src/NotificationService/CONTEXT.md, Training).");
                }

                settings.Bind(options);
                configureResilience(options);
            });

        return services;
    }
}
