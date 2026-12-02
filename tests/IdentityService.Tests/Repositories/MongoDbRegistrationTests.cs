using IdentityService.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;

namespace IdentityService.Tests.Repositories;

/// <summary>
/// How IdentityService turns the <c>MongoDb:*</c> settings into its MongoDB client and database (#1075, #307). Resolving
/// the client connects to nothing.
/// </summary>
public sealed class MongoDbRegistrationTests
{
    private static Dictionary<string, string?> AllSettings()
    {
        return new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["MongoDb:Host"] = "mongodb",
            ["MongoDb:Port"] = "27017",
            ["MongoDb:Database"] = "identity",
            ["MongoDb:Username"] = "identity-svc",
            ["MongoDb:Password"] = "made-up",
        };
    }

    private static ServiceProvider Provider(Dictionary<string, string?> settings)
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection().AddSingleton(configuration).AddMongoAccountRepository().BuildServiceProvider();
    }

    private static MongoClientSettings ClientSettings(Dictionary<string, string?> settings)
    {
        using ServiceProvider provider = Provider(settings);
        return provider.GetRequiredService<IMongoClient>().Settings;
    }

    [Test]
    public void Register_WithEverySetting_BuildsTheClientForThatServerAndLogin()
    {
        // Arrange
        Dictionary<string, string?> settings = AllSettings();

        // Act
        MongoClientSettings client = ClientSettings(settings);

        // Assert
        Assert.That(client.Server, Is.EqualTo(new MongoServerAddress("mongodb", 27017)));
        Assert.That(client.Credential.Username, Is.EqualTo("identity-svc"));
        Assert.That(client.Credential.Source, Is.EqualTo("identity"));
    }

    [Test]
    public void Register_WithAnAuthSource_IgnoresItAndLogsInToTheServiceDatabase()
    {
        // Arrange
        Dictionary<string, string?> settings = AllSettings();
        settings["MongoDb:AuthSource"] = "admin";

        // Act
        MongoClientSettings client = ClientSettings(settings);

        // Assert
        Assert.That(client.Credential.Source, Is.EqualTo("identity"));
    }
}
