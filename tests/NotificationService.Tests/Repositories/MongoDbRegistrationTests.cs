using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using NotificationService.Repositories;

namespace NotificationService.Tests.Repositories;

/// <summary>
/// How NotificationService turns the <c>MongoDb:*</c> settings into its MongoDB client and database (#1075, #307). Resolving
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
            ["MongoDb:Database"] = "notification",
            ["MongoDb:Username"] = "notification-svc",
            ["MongoDb:Password"] = "made-up",
        };
    }

    private static ServiceProvider Provider(Dictionary<string, string?> settings)
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection().AddSingleton(configuration).AddNotificationRepository(configuration).BuildServiceProvider();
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
        Assert.That(client.Credential.Username, Is.EqualTo("notification-svc"));
        Assert.That(client.Credential.Source, Is.EqualTo("notification"));
    }

    [Test]
    public void Register_WithEverySetting_ResolvesTheServiceDatabase()
    {
        // Arrange
        using ServiceProvider provider = Provider(AllSettings());

        // Act
        IMongoDatabase database = provider.GetRequiredService<IMongoDatabase>();

        // Assert
        Assert.That(database.DatabaseNamespace.DatabaseName, Is.EqualTo("notification"));
    }

    [Test]
    public void Register_WithoutTheHostAndPort_UsesLocalhostAnd27017()
    {
        // Arrange
        Dictionary<string, string?> settings = AllSettings();
        settings.Remove("MongoDb:Host");
        settings.Remove("MongoDb:Port");

        // Act
        MongoClientSettings client = ClientSettings(settings);

        // Assert
        Assert.That(client.Server, Is.EqualTo(new MongoServerAddress("localhost", 27017)));
    }

    [Test]
    public void Register_WithoutTheDatabase_UsesTheServiceNameForTheDatabaseAndTheLogin()
    {
        // Arrange
        Dictionary<string, string?> settings = AllSettings();
        settings.Remove("MongoDb:Database");
        using ServiceProvider provider = Provider(settings);

        // Act
        IMongoDatabase database = provider.GetRequiredService<IMongoDatabase>();

        // Assert
        Assert.That(database.DatabaseNamespace.DatabaseName, Is.EqualTo("notification"));
        Assert.That(provider.GetRequiredService<IMongoClient>().Settings.Credential.Source, Is.EqualTo("notification"));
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
        Assert.That(client.Credential.Username, Is.EqualTo("notification-svc"));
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
    public void Register_WithAnAuthSource_LogsInToThatDatabase()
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
    public void Register_WithAnEmptyAuthSource_LogsInToAnEmptyDatabaseName()
    {
        // Arrange
        Dictionary<string, string?> settings = AllSettings();
        settings["MongoDb:AuthSource"] = string.Empty;

        // Act
        MongoClientSettings client = ClientSettings(settings);

        // Assert
        Assert.That(client.Credential.Source, Is.Empty);
    }
}
