using FitLife.Configuration.Repositories;

namespace NotificationService.Repositories;

/// <summary>Registers the database, here because MongoDB types stay in this namespace (TEAM001).</summary>
public static class RepositoryServiceCollectionExtensions
{
    /// <summary>
    /// The MongoDB client and database from the <c>MongoDb:*</c> settings (<see cref="MongoDbServiceCollectionExtensions"/>,
    /// #1075), and the repository.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddNotificationRepository(this IServiceCollection services)
    {
        services.AddMongoDatabase();
        services.AddSingleton<INotificationRepository, MongoNotificationRepository>();
        return services;
    }
}
