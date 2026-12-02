using FitLife.Configuration.Repositories;
using IdentityService.Application;
using MongoDB.Driver;

namespace IdentityService.Repositories;

/// <summary>Registers the MongoDB client and <see cref="IAccountRepository"/>. Nothing connects until the repository is first used.</summary>
public static class AccountRepositoryServiceCollectionExtensions
{
    /// <summary>
    /// The MongoDB client and database from the <c>MongoDb:*</c> settings (<see cref="MongoDbServiceCollectionExtensions"/>,
    /// #1075), and the repository on that database.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMongoAccountRepository(this IServiceCollection services)
    {
        services.AddMongoDatabase();
        services.AddSingleton<IAccountRepository>(provider => new MongoAccountRepository(provider.GetRequiredService<IMongoDatabase>()));
        return services;
    }
}
