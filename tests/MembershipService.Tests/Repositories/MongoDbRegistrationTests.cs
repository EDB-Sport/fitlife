using MembershipService.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;

namespace MembershipService.Tests.Repositories;

/// <summary>
/// How MembershipService turns the <c>MongoDb:*</c> settings into its MongoDB client and database (#1075, #307). Resolving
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
            ["MongoDb:Database"] = "membership",
            ["MongoDb:Username"] = "membership-svc",
            ["MongoDb:Password"] = "made-up",
        };
    }

    private static ServiceProvider Provider(Dictionary<string, string?> settings)
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection().AddSingleton(configuration).AddMongoRepositories().BuildServiceProvider();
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
        Assert.That(client.Credential.Username, Is.EqualTo("membership-svc"));
        Assert.That(client.Credential.Source, Is.EqualTo("membership"));
    }

    [Test]
    public void Register_WithEverySetting_ResolvesTheServiceDatabase()
    {
        // Arrange
        using ServiceProvider provider = Provider(AllSettings());

        // Act
        IMongoDatabase database = provider.GetRequiredService<IMongoDatabase>();

        // Assert
        Assert.That(database.DatabaseNamespace.DatabaseName, Is.EqualTo("membership"));
    }

    [TestCase("MongoDb:Host")]
    [TestCase("MongoDb:Port")]
    public void Register_WithoutTheServer_ThrowsTheDriversArgumentException(string setting)
    {
        // Arrange
        Dictionary<string, string?> settings = AllSettings();
        settings.Remove(setting);

        // Act & Assert
        Assert.That(() => ClientSettings(settings), Throws.ArgumentException);
    }

    [Test]
    public void Register_WithoutTheDatabase_ThrowsTheDriversArgumentException()
    {
        // Arrange
        Dictionary<string, string?> settings = AllSettings();
        settings.Remove("MongoDb:Database");
        using ServiceProvider provider = Provider(settings);

        // Act & Assert
        Assert.That(() => provider.GetRequiredService<IMongoDatabase>(), Throws.ArgumentException);
    }

    [Test]
    public void Register_WithoutTheUsername_BuildsALoginWithAnEmptyUsername()
    {
        // Arrange
        Dictionary<string, string?> settings = AllSettings();
        settings.Remove("MongoDb:Username");

        // Act
        MongoClientSettings client = ClientSettings(settings);

        // Assert
        Assert.That(client.Credential.Username, Is.Empty);
    }

    [Test]
    public void Register_WithoutThePassword_BuildsTheClient()
    {
        // Arrange
        Dictionary<string, string?> settings = AllSettings();
        settings.Remove("MongoDb:Password");

        // Act
        MongoClientSettings client = ClientSettings(settings);

        // Assert
        Assert.That(client.Credential.Username, Is.EqualTo("membership-svc"));
    }

    [Test]
    public void Register_WithAPortThatIsNotANumber_ThrowsTheBindersErrorNamingTheSetting()
    {
        // Arrange
        Dictionary<string, string?> settings = AllSettings();
        settings["MongoDb:Port"] = "mongo";

        // Act & Assert
        Assert.That(() => ClientSettings(settings), Throws.InvalidOperationException.With.Message.Contains("'MongoDb:Port'"));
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
        Assert.That(client.Credential.Source, Is.EqualTo("membership"));
    }
}
