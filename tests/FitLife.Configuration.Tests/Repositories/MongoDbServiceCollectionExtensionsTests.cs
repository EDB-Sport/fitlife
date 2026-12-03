using FitLife.Configuration.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;

namespace FitLife.Configuration.Tests.Repositories;

/// <summary>
/// The one MongoDB registration every service uses (#1075): the client and the service's database from the <c>MongoDb:*</c>
/// keys docs/ADDING_A_SERVICE.md names (#307). Resolving them connects to nothing.
/// </summary>
public sealed class MongoDbServiceCollectionExtensionsTests
{
    private static Dictionary<string, string?> AllSettings()
    {
        return new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["MongoDb:Host"] = "mongodb",
            ["MongoDb:Port"] = "27017",
            ["MongoDb:Database"] = "booking",
            ["MongoDb:Username"] = "booking-svc",
            ["MongoDb:Password"] = "made-up",
        };
    }

    private static ServiceProvider Provider(Dictionary<string, string?> settings)
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection().AddSingleton(configuration).AddMongoDatabase().BuildServiceProvider();
    }

    private static MongoClientSettings ClientSettings(Dictionary<string, string?> settings)
    {
        using ServiceProvider provider = Provider(settings);
        return provider.GetRequiredService<IMongoClient>().Settings;
    }

    [Test]
    public void AddMongoDatabase_WithEverySetting_BuildsTheClientForThatServerAndLogin()
    {
        // Arrange
        Dictionary<string, string?> settings = AllSettings();

        // Act
        MongoClientSettings client = ClientSettings(settings);

        // Assert
        Assert.That(client.Server, Is.EqualTo(new MongoServerAddress("mongodb", 27017)));
        Assert.That(client.Credential.Username, Is.EqualTo("booking-svc"));
        Assert.That(client.Credential.Source, Is.EqualTo("booking"));
    }

    [Test]
    public void AddMongoDatabase_WithEverySetting_ResolvesTheServiceDatabase()
    {
        // Arrange
        using ServiceProvider provider = Provider(AllSettings());

        // Act
        IMongoDatabase database = provider.GetRequiredService<IMongoDatabase>();

        // Assert
        Assert.That(database.DatabaseNamespace.DatabaseName, Is.EqualTo("booking"));
    }

    [TestCase("MongoDb:Host")]
    [TestCase("MongoDb:Port")]
    [TestCase("MongoDb:Database")]
    [TestCase("MongoDb:Username")]
    [TestCase("MongoDb:Password")]
    public void AddMongoDatabase_WithoutASetting_ThrowsAndNamesTheSetting(string setting)
    {
        // Arrange
        Dictionary<string, string?> settings = AllSettings();
        settings.Remove(setting);

        // Act & Assert
        Assert.That(() => ClientSettings(settings), Throws.InvalidOperationException.With.Message.EqualTo($"Set {setting}."));
    }

    [Test]
    public void AddMongoDatabase_WithAnEmptySetting_ThrowsAndNamesTheSetting()
    {
        // Arrange
        Dictionary<string, string?> settings = AllSettings();
        settings["MongoDb:Password"] = string.Empty;

        // Act & Assert
        Assert.That(() => ClientSettings(settings), Throws.InvalidOperationException.With.Message.EqualTo("Set MongoDb:Password."));
    }

    [TestCase("mongo")]
    [TestCase("-1")]
    public void AddMongoDatabase_WithAPortThatIsNotANumber_ThrowsAndNamesTheSetting(string port)
    {
        // Arrange
        Dictionary<string, string?> settings = AllSettings();
        settings["MongoDb:Port"] = port;

        // Act & Assert
        Assert.That(() => ClientSettings(settings), Throws.InvalidOperationException.With.Message.EqualTo("MongoDb:Port must be a number."));
    }

    [Test]
    public void AddMongoDatabase_WithAnAuthSource_LogsInToThatDatabase()
    {
        // Arrange
        Dictionary<string, string?> settings = AllSettings();
        settings["MongoDb:AuthSource"] = "admin";

        // Act
        MongoClientSettings client = ClientSettings(settings);

        // Assert
        Assert.That(client.Credential.Source, Is.EqualTo("admin"));
    }

    [Test]
    public void AddMongoDatabase_WithAnEmptyAuthSource_LogsInToTheServiceDatabase()
    {
        // Arrange
        Dictionary<string, string?> settings = AllSettings();
        settings["MongoDb:AuthSource"] = string.Empty;

        // Act
        MongoClientSettings client = ClientSettings(settings);

        // Assert
        Assert.That(client.Credential.Source, Is.EqualTo("booking"));
    }
}
