using FitLife.Configuration.Repositories;
using MembershipService.Application;
using MembershipService.Domain;

namespace MembershipService.Repositories;

/// <summary>Registers MongoDB and the repositories.</summary>
public static class MongoRepositoryRegistration
{
    /// <summary>
    /// Adds one MongoDB client for the service's database from the <c>MongoDb:*</c> settings
    /// (<see cref="MongoDbServiceCollectionExtensions"/>, #1075), and the repositories on it.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddMongoRepositories(this IServiceCollection services)
    {
        services.AddMongoDatabase();
        services.AddSingleton<IMemberRepository, MongoMemberRepository>();
        services.AddSingleton<IMembershipRepository, MongoMembershipRepository>();
        services.AddSingleton<IPendingEventRepository, MongoPendingEventRepository>();
        return services;
    }
}
