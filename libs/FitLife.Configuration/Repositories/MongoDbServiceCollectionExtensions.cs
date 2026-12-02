using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;

namespace FitLife.Configuration.Repositories;

/// <summary>
/// The one MongoDB registration every service uses (#1075), from the keys docs/ADDING_A_SERVICE.md names (#307). Here, in a
/// <c>Repositories</c> namespace, because MongoDB types stay in one (TEAM001).
/// </summary>
public static class MongoDbServiceCollectionExtensions
{
    /// <summary>
    /// Registers the <see cref="IMongoClient"/> and the service's <see cref="IMongoDatabase"/> from <c>MongoDb:Host</c>,
    /// <c>MongoDb:Port</c>, <c>MongoDb:Database</c>, <c>MongoDb:Username</c>, <c>MongoDb:Password</c> (from Vault) and the
    /// optional <c>MongoDb:AuthSource</c>, the database the login lives in (default: <c>MongoDb:Database</c>, as compose
    /// creates the service's user). The settings are read when the client is first resolved, and nothing connects until
    /// the first query. A missing or empty key, or a port that is not a number, throws and names the key.
    /// </summary>
    /// <param name="services">The service collection, with the service's <see cref="IConfiguration"/>.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMongoDatabase(this IServiceCollection services)
    {
        services.AddSingleton<IMongoClient>(provider => new MongoClient(Settings(provider.GetRequiredService<IConfiguration>())));
        services.AddSingleton(provider =>
        {
            string database = Required(provider.GetRequiredService<IConfiguration>(), "MongoDb:Database");
            return provider.GetRequiredService<IMongoClient>().GetDatabase(database);
        });
        return services;
    }

    private static MongoClientSettings Settings(IConfiguration configuration)
    {
        string host = Required(configuration, "MongoDb:Host");
        if (!int.TryParse(Required(configuration, "MongoDb:Port"), NumberStyles.None, CultureInfo.InvariantCulture, out int port))
        {
            throw new InvalidOperationException("MongoDb:Port must be a number.");
        }

        string database = Required(configuration, "MongoDb:Database");
        string? authSource = configuration["MongoDb:AuthSource"];
        if (string.IsNullOrEmpty(authSource))
        {
            authSource = database;
        }

        var url = new MongoUrlBuilder
        {
            Server = new MongoServerAddress(host, port),
            Username = Required(configuration, "MongoDb:Username"),
            Password = Required(configuration, "MongoDb:Password"),
            AuthenticationSource = authSource,
        };
        return MongoClientSettings.FromUrl(url.ToMongoUrl());
    }

    private static string Required(IConfiguration configuration, string key)
    {
        string? value = configuration[key];
        if (string.IsNullOrEmpty(value))
        {
            throw new InvalidOperationException($"Set {key}.");
        }

        return value;
    }
}
