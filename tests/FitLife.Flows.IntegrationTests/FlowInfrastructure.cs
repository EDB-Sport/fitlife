extern alias booking;

using booking::BookingService.Repositories;
using FitLife.MongoDb.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.MongoDb;
using Testcontainers.RabbitMq;

namespace FitLife.Flows.IntegrationTests;

/// <summary>One RabbitMQ and one MongoDB for every flow test, and the token key both services trust (#192).</summary>
[SetUpFixture]
public sealed class FlowInfrastructure
{
    private const string SigningKeyVariable = "Jwt__SigningKey";

    /// <summary>The broker both services use.</summary>
    public static RabbitMqContainer RabbitMq { get; } = new RabbitMqBuilder("rabbitmq:4.4.1-management").Build();

    private static readonly ReplaceableMongoDbContainer Mongo = new(_ => new MongoDbBuilder(
        new ConfigurationBuilder().AddEnvironmentVariables().Build()["MONGO_IMAGE"] ?? "mongo:8.0.38").WithCappedCache().Build());

    /// <summary>One server; each service has its own database on it, as in compose.</summary>
    public static MongoDbContainer MongoDb => Mongo.Current;

    /// <summary>Starts the containers and sets the signing key for both hosts.</summary>
    /// <returns>A task that completes when both containers run.</returns>
    [OneTimeSetUp]
    public async Task StartAsync()
    {
        // The services share one process here, and with it MongoDB's serializers. Booking registers its Guid serializer when
        // it adds its repositories, and that throws once another service has used MongoDB. So it goes first, on a throwaway
        // list: without this, a test that calls Membership before it starts Booking fails (#700).
        new ServiceCollection().AddRepositories();
        Environment.SetEnvironmentVariable(SigningKeyVariable, FlowTokens.SigningKey);
        await Task.WhenAll(RabbitMq.StartAsync(), Mongo.StartAsync()).ConfigureAwait(false);
    }

    /// <summary>Stops the containers.</summary>
    /// <returns>A task that completes when both are gone.</returns>
    [OneTimeTearDown]
    public async Task StopAsync()
    {
        Environment.SetEnvironmentVariable(SigningKeyVariable, null);
        await RabbitMq.DisposeAsync().ConfigureAwait(false);
        await Mongo.DisposeAsync().ConfigureAwait(false);
    }
}
