using DotNet.Testcontainers.Containers;
using FitLife.MongoDb.Testing;
using Microsoft.Extensions.Configuration;
using Testcontainers.MongoDb;

namespace MembershipService.IntegrationTests;

/// <summary>
/// A MongoDB in a container, with the database <c>membership</c> and its own user <c>membership-svc</c>,
/// as <c>deploy/compose/mongodb/init/01-service-users.js</c> creates them.
/// </summary>
public sealed class MongoDbFixture : IAsyncDisposable
{
    /// <summary>The password of the test database user.</summary>
    public const string ServicePassword = "membership-test-password";

    private readonly ReplaceableMongoDbContainer _mongo;

    /// <summary>A MongoDB with compose's image, unless the environment variable MONGO_IMAGE names another.</summary>
    public MongoDbFixture()
        : this(new ConfigurationBuilder().AddEnvironmentVariables().Build())
    {
    }

    /// <summary>
    /// A MongoDB with the image compose uses (deploy/compose/infrastructure.yml). MONGO_IMAGE overrides it the same way, for a
    /// Docker whose kernel MongoDB 8 refuses (deploy/compose/README.md), as in the other services' fixtures (#588).
    /// </summary>
    /// <param name="environment">Where MONGO_IMAGE is read from.</param>
    public MongoDbFixture(IConfiguration environment)
        : this(environment, (builder, _) => builder)
    {
    }

    /// <summary>A MongoDB as above, whose builder <paramref name="forAttempt"/> changes for each start attempt (1, 2).</summary>
    /// <param name="environment">Where MONGO_IMAGE is read from.</param>
    /// <param name="forAttempt">Changes the builder for the given start attempt.</param>
    internal MongoDbFixture(IConfiguration environment, Func<MongoDbBuilder, int, MongoDbBuilder> forAttempt)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(forAttempt);
        string image = environment["MONGO_IMAGE"] ?? "mongo:8.0.38";
        _mongo = new ReplaceableMongoDbContainer(attempt => forAttempt(new MongoDbBuilder(image).WithCappedCache(), attempt).Build());
    }

    /// <summary>The image the container runs, e.g. <c>mongo:8.0.38</c>.</summary>
    public string Image => _mongo.Current.Image.FullName;

    /// <summary>The host the container is reached on.</summary>
    public string Host => _mongo.Current.Hostname;

    /// <summary>The port MongoDB is published on.</summary>
    public int Port => _mongo.Current.GetMappedPublicPort(MongoDbBuilder.MongoDbPort);

    /// <summary>
    /// Starts the container, which <see cref="ReplaceableMongoDbContainer"/> replaces once if it exits while starting, and
    /// creates the service's user.
    /// </summary>
    public async Task StartAsync()
    {
        await _mongo.StartAsync().ConfigureAwait(false);

        ExecResult result = await _mongo.Current.ExecScriptAsync(
            $"db.getSiblingDB('membership').createUser({{ user: 'membership-svc', pwd: '{ServicePassword}', roles: [{{ role: 'readWrite', db: 'membership' }}] }})")
            .ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException("Found no membership-svc user after the create script: " + result.Stderr);
        }
    }

    /// <summary>Runs a mongosh script as the container's root user, for state the service would never write itself.</summary>
    /// <returns>What the script prints.</returns>
    public async Task<string> RunScriptAsync(string script)
    {
        ExecResult result = await _mongo.Current.ExecScriptAsync(script).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException("The mongosh script failed: " + result.Stderr);
        }

        return result.Stdout.Trim();
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return _mongo.DisposeAsync();
    }
}
