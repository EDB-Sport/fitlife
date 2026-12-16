using FitLife.Configuration.Repositories;
using IdentityService.Application;
using MongoDB.Driver;

namespace IdentityService.Repositories;

/// <summary>Registers <see cref="IPasswordResetLinkRepository"/> on the service's MongoDB database. Nothing connects until it is first used.</summary>
public static class PasswordResetLinkRepositoryServiceCollectionExtensions
{
    /// <summary>
    /// The repository on the database from the <c>MongoDb:*</c> settings. The client and database are registered here only when
    /// nothing has registered them yet (<see cref="AccountRepositoryServiceCollectionExtensions.AddMongoAccountRepository"/> does).
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMongoPasswordResetLinkRepository(this IServiceCollection services)
    {
        if (!services.Any(descriptor => descriptor.ServiceType == typeof(IMongoDatabase)))
        {
            services.AddMongoDatabase();
        }

        services.AddSingleton<IPasswordResetLinkRepository>(provider => new MongoPasswordResetLinkRepository(provider.GetRequiredService<IMongoDatabase>()));
        return services;
    }
}
