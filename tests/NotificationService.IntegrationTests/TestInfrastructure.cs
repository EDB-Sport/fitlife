using FitLife.MongoDb.Testing;
using Microsoft.Extensions.Configuration;
using Testcontainers.MongoDb;
using Testcontainers.RabbitMq;

namespace NotificationService.IntegrationTests;

/// <summary>One RabbitMQ and one MongoDB for the whole test run, the images compose uses (deploy/compose/infrastructure.yml).</summary>
[SetUpFixture]
public sealed class TestInfrastructure
{
    /// <summary>Gets the RabbitMQ the service consumes from.</summary>
    public static RabbitMqContainer RabbitMq { get; } = new RabbitMqBuilder("rabbitmq:4.4.1-management").Build();

    private static readonly ReplaceableMongoDbContainer Mongo = new(_ => new MongoDbBuilder(
        new ConfigurationBuilder().AddEnvironmentVariables().Build()["MONGO_IMAGE"] ?? "mongo:8.0.38").WithCappedCache().Build());

    /// <summary>
    /// Gets the MongoDB the service stores its notifications in. MONGO_IMAGE overrides the image, as in compose, for
    /// Docker hosts where MongoDB 8 won't start (deploy/compose/README.md).
    /// </summary>
    public static MongoDbContainer MongoDb => Mongo.Current;

    [OneTimeSetUp]
    public async Task StartAsync()
    {
        await Task.WhenAll(RabbitMq.StartAsync(), Mongo.StartAsync()).ConfigureAwait(false);
    }

    [OneTimeTearDown]
    public async Task StopAsync()
    {
        await RabbitMq.DisposeAsync().ConfigureAwait(false);
        await Mongo.DisposeAsync().ConfigureAwait(false);
    }
}
