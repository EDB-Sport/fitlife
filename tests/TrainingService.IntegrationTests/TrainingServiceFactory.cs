using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TrainingService.Clients;
using TrainingService.Repositories;

namespace TrainingService.IntegrationTests;

/// <summary>
/// TrainingService in memory (#1109). Membership and the stores are fakes (#1112), so the endpoint tests need no MongoDB;
/// the MongoDB stores have their own tests in <c>Repositories/</c>.
/// </summary>
public sealed class TrainingServiceFactory : WebApplicationFactory<Program>
{
    /// <summary>Gets what Membership answers; the member's own endpoints ask it who the token's account is (#1112).</summary>
    internal FakeMembershipClient Membership { get; } = new();

    /// <summary>Gets the stored Samtykke.</summary>
    internal InMemoryConsentRepository Consents { get; } = new();

    /// <summary>Gets the log of helbredsdata reads.</summary>
    internal InMemoryHealthDataReadLog Reads { get; } = new();

    /// <summary>Gets the stored PT-forløb (#1331).</summary>
    internal InMemoryTrainingProgramRepository Programs { get; } = new();

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IMembershipClient>(Membership));
            services.Replace(ServiceDescriptor.Singleton<IConsentRepository>(Consents));
            services.Replace(ServiceDescriptor.Singleton<IHealthDataReadLog>(Reads));
            services.Replace(ServiceDescriptor.Singleton<ITrainingProgramRepository>(Programs));
        });
    }
}
