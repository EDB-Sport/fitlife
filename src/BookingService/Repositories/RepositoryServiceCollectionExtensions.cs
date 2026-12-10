using BookingService.Application;
using FitLife.Configuration.Repositories;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;

namespace BookingService.Repositories;

/// <summary>Registers the MongoDB client and the repositories. Nothing connects until a repository is first used.</summary>
public static class RepositoryServiceCollectionExtensions
{
    /// <summary>
    /// The MongoDB client and database from the <c>MongoDb:*</c> settings (<see cref="MongoDbServiceCollectionExtensions"/>,
    /// #1075), and the repositories. Read when the client is first resolved, not here.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddRepositories(this IServiceCollection services)
    {
        // Ids are stored as standard UUIDs. One registration per process; the tests start the app many times.
        BsonSerializer.TryRegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));
        services.AddMongoDatabase();
        services.AddSingleton<ClassSessionIndexes>(); // once per process, though the repository is scoped (#1192)
        services.AddScoped<IClassSessionRepository, ClassSessionRepository>();
        services.AddScoped<IPendingEventRepository, PendingEventRepository>(); // the events saved with each class session (#980)
        services.AddScoped<ICancelledMembershipRepository, CancelledMembershipRepository>(); // until the last training day has passed (#913)
        services.AddSingleton<IReferenceDataRepository, ReferenceDataRepository>();
        services.AddSingleton<IReferenceDataWriter, ReferenceDataWriter>(); // only the demo-data seeder writes (#255)
        return services;
    }
}
