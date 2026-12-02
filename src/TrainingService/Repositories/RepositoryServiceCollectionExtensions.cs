using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace TrainingService.Repositories;

/// <summary>Registers the database, here because MongoDB types stay in this namespace (TEAM001).</summary>
public static class RepositoryServiceCollectionExtensions
{
    /// <summary>
    /// The service's own database from the <c>MongoDb</c> configuration section (#1109). The client connects on first use, so
    /// the service starts without MongoDB; the features of #1110 onwards add their repositories here.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The service's configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddTrainingDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MongoDbOptions>(configuration.GetSection(MongoDbOptions.Section));
        services.AddSingleton<IMongoClient>(provider =>
        {
            MongoDbOptions options = provider.GetRequiredService<IOptions<MongoDbOptions>>().Value;
            return new MongoClient(new MongoClientSettings
            {
                Server = new MongoServerAddress(options.Host, options.Port),
                Credential = MongoCredential.CreateCredential(options.AuthSource ?? options.Database, options.Username, options.Password),
            });
        });
        services.AddSingleton(provider => provider.GetRequiredService<IMongoClient>()
            .GetDatabase(provider.GetRequiredService<IOptions<MongoDbOptions>>().Value.Database));
        return services;
    }
}
