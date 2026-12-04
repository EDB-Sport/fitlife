using FitLife.Configuration.Repositories;

namespace TrainingService.Repositories;

/// <summary>Registers the database, here because MongoDB types stay in this namespace (TEAM001).</summary>
public static class RepositoryServiceCollectionExtensions
{
    /// <summary>
    /// The service's own database from the <c>MongoDb:*</c> settings (<see cref="MongoDbServiceCollectionExtensions"/>,
    /// #1075, #1109). The client connects on first use, so the service starts without MongoDB. The Samtykke and the log of
    /// helbredsdata reads (#1112) are stored here.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddTrainingDatabase(this IServiceCollection services)
    {
        services.AddMongoDatabase();
        services.AddSingleton<IConsentRepository, MongoConsentRepository>();
        services.AddSingleton<IHealthDataReadLog, MongoHealthDataReadLog>();
        return services;
    }
}
