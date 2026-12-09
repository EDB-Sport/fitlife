using FitLife.Configuration.Repositories;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;
using TrainingService.Domain;

namespace TrainingService.Repositories;

/// <summary>Registers the database, here because MongoDB types stay in this namespace (TEAM001).</summary>
public static class RepositoryServiceCollectionExtensions
{
    /// <summary>
    /// The service's own database from the <c>MongoDb:*</c> settings (<see cref="MongoDbServiceCollectionExtensions"/>,
    /// #1075, #1109). The client connects on first use, so the service starts without MongoDB. The features of #1110
    /// onwards add their repositories here: #1110 the trainer's calendar, #1112 the Samtykke and the log of helbredsdata reads, #1331 the PT-forløb.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddTrainingDatabase(this IServiceCollection services)
    {
        // Ids are stored as standard UUIDs. One registration per process; the tests start the app many times.
        BsonSerializer.TryRegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));
        services.AddMongoDatabase();
        services.AddScoped<ITrainerCalendarRepository, TrainerCalendarRepository>(); // the Træner's ledige tider (#1110)
        services.AddSingleton<IConsentRepository, MongoConsentRepository>();
        services.AddSingleton<IHealthDataReadLog, MongoHealthDataReadLog>();
        services.AddSingleton<ITrainingProgramRepository, MongoTrainingProgramRepository>(); // the PT-forløb (#1331)
        return services;
    }
}
