using FitLife.MongoDb.Testing;
using Microsoft.Extensions.Configuration;
using MongoDB.Driver;
using Testcontainers.MongoDb;

namespace TrainingService.IntegrationTests.Repositories;

/// <summary>
/// One MongoDB for the store tests in this namespace only (#1112), the image compose uses; the endpoint tests run on the
/// in-memory stores and start no container.
/// </summary>
[SetUpFixture]
public sealed class MongoDbFixture
{
    private static readonly ReplaceableMongoDbContainer Mongo = new(
        new ConfigurationBuilder().AddEnvironmentVariables().Build()["MONGO_IMAGE"] ?? ReplaceableMongoDbContainer.DefaultImage);

    private static MongoClient? Client;

    /// <summary>Gets the running MongoDB.</summary>
    public static MongoDbContainer MongoDb => Mongo.Current;

    /// <summary>A database of its own for one test, so no test sees another's documents.</summary>
    /// <returns>The empty database.</returns>
    public static IMongoDatabase NewDatabase()
    {
        MongoClient started = Client ?? throw new InvalidOperationException("MongoDB isn't started yet.");
        return started.GetDatabase("training-" + Guid.NewGuid().ToString("N"));
    }

    [OneTimeSetUp]
    public async Task StartAsync()
    {
        await Mongo.StartAsync().ConfigureAwait(false);
        Client = new MongoClient(MongoDb.GetConnectionString());
    }

    [OneTimeTearDown]
    public async Task StopAsync()
    {
        Client?.Dispose();
        await Mongo.DisposeAsync().ConfigureAwait(false);
    }
}
