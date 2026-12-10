using FitLife.Correlation;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Membership;
using MemberPortal.Web.Clients.Notification;
using MemberPortal.Web.Clients.Training;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MemberPortal.Web.Clients;

/// <summary>Registers the clients the portal calls the services with.</summary>
public static class ClientRegistration
{
    /// <summary>
    /// Adds <see cref="IdentityClient"/> as the <see cref="IIdentityClient"/>: a typed client with the gateway's address from
    /// <see cref="IdentityClient.BaseUrlConfigurationKey"/>, the correlation ID handler and the <see cref="BearerTokenHandler"/>,
    /// which the Admin's calls need (#741). Logging in needs no token, and a request without the cookie gets no header. Also
    /// <see cref="AccountPasswordClient"/> as the <see cref="IAccountPasswordClient"/> (#1195), the same way, and
    /// <see cref="PasswordResetClient"/> as the <see cref="IPasswordResetClient"/> (#1098), without the token handler: a person who
    /// forgot their password isn't logged in.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddIdentityClient(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddTransient<CorrelationIdHandler>();
        services.AddTransient<BearerTokenHandler>();
        services.AddHttpClient<IIdentityClient, IdentityClient>((provider, http) => http.BaseAddress = GatewayAddress(provider))
            .AddHttpMessageHandler<CorrelationIdHandler>()
            .AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<IAccountPasswordClient, AccountPasswordClient>((provider, http) => http.BaseAddress = GatewayAddress(provider))
            .AddHttpMessageHandler<CorrelationIdHandler>()
            .AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<IPasswordResetClient, PasswordResetClient>((provider, http) => http.BaseAddress = GatewayAddress(provider))
            .AddHttpMessageHandler<CorrelationIdHandler>();

        return services;
    }

    /// <summary>
    /// Adds <see cref="MembershipClient"/> as the <see cref="IMembershipClient"/>, and <see cref="NameVisibilityClient"/> as the
    /// <see cref="INameVisibilityClient"/> (#1145): typed clients with the gateway's address from <see cref="IdentityClient.BaseUrlConfigurationKey"/>, the correlation ID handler and the <see cref="BearerTokenHandler"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddMembershipClient(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddTransient<CorrelationIdHandler>();
        services.AddTransient<BearerTokenHandler>();
        services.TryAddSingleton(TimeProvider.System); // /mit-medlemskab compares the Betalingsfrist with today (#1023)
        services.AddHttpClient<IMembershipClient, MembershipClient>((provider, http) => http.BaseAddress = GatewayAddress(provider))
            .AddHttpMessageHandler<CorrelationIdHandler>()
            .AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<INameVisibilityClient, NameVisibilityClient>((provider, http) => http.BaseAddress = GatewayAddress(provider))
            .AddHttpMessageHandler<CorrelationIdHandler>()
            .AddHttpMessageHandler<BearerTokenHandler>();

        return services;
    }

    /// <summary>
    /// Adds <see cref="BookingClient"/> as the <see cref="IBookingClient"/>, <see cref="MyClassSessionsClient"/> as the
    /// <see cref="IMyClassSessionsClient"/> (#1143) and <see cref="OtherMembersClient"/> as the <see cref="IOtherMembersClient"/>
    /// (#1145): typed clients with the gateway's address from
    /// <see cref="IdentityClient.BaseUrlConfigurationKey"/>, the correlation ID handler and the <see cref="BearerTokenHandler"/>:
    /// reserving and the waitlist need the member's token (#207). The class schedule needs no log-in (#205), and without the
    /// cookie the handler sends no header.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddBookingClient(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddTransient<CorrelationIdHandler>();
        services.AddHttpContextAccessor();
        services.AddTransient<BearerTokenHandler>();
        services.AddHttpClient<IBookingClient, BookingClient>((provider, http) => http.BaseAddress = GatewayAddress(provider))
            .AddHttpMessageHandler<CorrelationIdHandler>()
            .AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<IMyClassSessionsClient, MyClassSessionsClient>((provider, http) => http.BaseAddress = GatewayAddress(provider))
            .AddHttpMessageHandler<CorrelationIdHandler>()
            .AddHttpMessageHandler<BearerTokenHandler>();
        services.AddHttpClient<IOtherMembersClient, OtherMembersClient>((provider, http) => http.BaseAddress = GatewayAddress(provider))
            .AddHttpMessageHandler<CorrelationIdHandler>()
            .AddHttpMessageHandler<BearerTokenHandler>();

        return services;
    }

    /// <summary>
    /// Adds <see cref="TrainingClient"/> as the <see cref="ITrainingClient"/> (#1110): a typed client with the gateway's address from
    /// <see cref="IdentityClient.BaseUrlConfigurationKey"/>, the correlation ID handler and the <see cref="BearerTokenHandler"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddTrainingClient(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddTransient<CorrelationIdHandler>();
        services.AddHttpContextAccessor();
        services.AddTransient<BearerTokenHandler>();
        services.AddHttpClient<ITrainingClient, TrainingClient>((provider, http) => http.BaseAddress = GatewayAddress(provider))
            .AddHttpMessageHandler<CorrelationIdHandler>()
            .AddHttpMessageHandler<BearerTokenHandler>();

        return services;
    }

    /// <summary>
    /// Adds <see cref="NotificationClient"/> as the <see cref="INotificationClient"/>: a typed client with the gateway's
    /// address from <see cref="IdentityClient.BaseUrlConfigurationKey"/>, the correlation ID handler and the <see cref="BearerTokenHandler"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddNotificationClient(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddTransient<CorrelationIdHandler>();
        services.AddTransient<BearerTokenHandler>();
        services.AddHttpClient<INotificationClient, NotificationClient>((provider, http) => http.BaseAddress = GatewayAddress(provider))
            .AddHttpMessageHandler<CorrelationIdHandler>()
            .AddHttpMessageHandler<BearerTokenHandler>();

        return services;
    }

    // Read when a client is made, so the portal starts without it (TEAM010: no address literal)
    private static Uri GatewayAddress(IServiceProvider provider)
    {
        string baseUrl = provider.GetRequiredService<IConfiguration>()[IdentityClient.BaseUrlConfigurationKey]
            ?? throw new InvalidOperationException(
                $"Found no {IdentityClient.BaseUrlConfigurationKey} in configuration. Set it to the gateway's address (deploy/compose/services.yml).");
        return new Uri(baseUrl, UriKind.Absolute);
    }
}
