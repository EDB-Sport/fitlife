using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Configuration;
using Testcontainers.MongoDb;

namespace MembershipService.IntegrationTests;

/// <summary>
/// The fixture's image is compose's, and MONGO_IMAGE overrides it as in the other services' fixtures (#588). A container that
/// exits while it starts (mongod's exit code 48, #643) is replaced once.
/// </summary>
public sealed class MongoDbFixtureTests
{
    [Test]
    public async Task Image_WithMongoImageSet_IsThatImage()
    {
        // Arrange: as on a Docker whose kernel MongoDB 8 refuses (deploy/compose/README.md)
        IConfiguration environment = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { ["MONGO_IMAGE"] = "mongo:7.0" })
            .Build();

        // Act
        await using var fixture = new MongoDbFixture(environment);

        // Assert
        Assert.That(fixture.Image, Is.EqualTo("mongo:7.0"));
    }

    [Test]
    public async Task Image_WithoutMongoImage_IsComposesImage()
    {
        // Arrange
        IConfiguration environment = new ConfigurationBuilder().Build();

        // Act
        await using var fixture = new MongoDbFixture(environment);

        // Assert
        Assert.That(fixture.Image, Is.EqualTo("mongo:8.0.38"));
    }

    [Test]
    public async Task StartAsync_RunsMongodWithAQuarterGbWiredTigerCache()
    {
        // Arrange
        IConfiguration environment = new ConfigurationBuilder().Build();
        await using var fixture = new MongoDbFixture(environment);

        // Act
        await fixture.StartAsync().ConfigureAwait(false);
        string configured = await fixture.RunScriptAsync(
            "print(db.adminCommand({ serverStatus: 1 }).wiredTiger.cache['maximum bytes configured'].valueOf())").ConfigureAwait(false);

        // Assert: 0.25 GB, MongoDB's minimum, so the container can't grow into the host's RAM (#1007)
        Assert.That(configured.Split('\n')[0].Trim(), Is.EqualTo("268435456"));
    }

    [Test]
    public async Task StartAsync_WhenTheFirstContainerExitsWhileStarting_StartsASecondOne()
    {
        // Arrange: the first container exits with mongod's "address in use" code while it starts, as in the port race (#643)
        IConfiguration environment = new ConfigurationBuilder().Build();
        await using var fixture = new MongoDbFixture(environment, (builder, attempt) => attempt == 1 ? ExitingAtStart(builder) : builder);

        // Act
        await fixture.StartAsync().ConfigureAwait(false);

        // Assert
        await Assert.ThatAsync(
            () => fixture.RunScriptAsync("if (db.getSiblingDB('membership').getUser('membership-svc') === null) { quit(1) }"),
            Throws.Nothing).ConfigureAwait(false);
    }

    [Test]
    public async Task StartAsync_WhenTheSecondContainerExitsToo_Throws()
    {
        // Arrange
        IConfiguration environment = new ConfigurationBuilder().Build();
        await using var fixture = new MongoDbFixture(environment, (builder, _) => ExitingAtStart(builder));

        // Act
        Task start = fixture.StartAsync();

        // Assert
        await Assert.ThatAsync(() => start, Throws.TypeOf<ContainerNotRunningException>()).ConfigureAwait(false);
    }

    private static MongoDbBuilder ExitingAtStart(MongoDbBuilder builder)
    {
        return builder.WithEntrypoint("sh", "-c", "sleep 2; exit 48");
    }
}
