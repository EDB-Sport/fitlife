using DotNet.Testcontainers.Containers;
using Testcontainers.MongoDb;

namespace FitLife.MongoDb.Testing;

/// <summary>
/// A MongoDB test container that is replaced by a new one, once, when it exits while it starts. It is the one place that
/// builds the container (#1073), so every test run starts MongoDB the way compose does: compose's image and the WiredTiger
/// cache cap (#1007).
/// </summary>
public sealed class ReplaceableMongoDbContainer : IAsyncDisposable
{
    /// <summary>The image compose starts (deploy/compose/infrastructure.yml), unless MONGO_IMAGE names another.</summary>
    public const string DefaultImage = "mongo:8.0.38";

    private readonly Func<int, MongoDbContainer> _build;

    /// <summary>Builds the first container from <paramref name="image"/>. Without starting it.</summary>
    /// <param name="image">The image to start, e.g. <c>mongo:8.0.38</c>, or MONGO_IMAGE when it is set.</param>
    public ReplaceableMongoDbContainer(string image)
        : this(image, _ => false)
    {
    }

    private ReplaceableMongoDbContainer(string image, Func<int, bool> exitsWhileStarting)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(exitsWhileStarting);
        _build = attempt => Build(image, exitsWhileStarting(attempt));
        Current = _build(1);
    }

    /// <summary>The container in use: the first one, or the second after a replacement.</summary>
    public MongoDbContainer Current { get; private set; }

    /// <summary>The port MongoDB is published on.</summary>
    public int Port => Current.GetMappedPublicPort(MongoDbBuilder.MongoDbPort);

    /// <summary>
    /// Builds a container whose start attempts in <paramref name="attempts"/> exit with mongod's "address in use" code (48),
    /// as the port race does (#643), to test that the container is replaced.
    /// </summary>
    /// <param name="image">The image to start.</param>
    /// <param name="attempts">The start attempts that exit while starting: 1 for the first container, 2 for the replacement.</param>
    /// <returns>The container, not yet started.</returns>
    public static ReplaceableMongoDbContainer ExitingWhileStarting(string image, params int[] attempts)
    {
        ArgumentNullException.ThrowIfNull(attempts);
        return new ReplaceableMongoDbContainer(image, attempt => Array.IndexOf(attempts, attempt) >= 0);
    }

    /// <summary>
    /// Starts the container. A container that exits while it starts is replaced by a new one once: the image's entrypoint
    /// restarts mongod after its init phase, and the new mongod sometimes finds the port still held and exits with code 48,
    /// "address in use" (#643).
    /// </summary>
    public async Task StartAsync()
    {
        try
        {
            await Current.StartAsync().ConfigureAwait(false);
        }
        catch (ContainerNotRunningException)
        {
            await Current.DisposeAsync().ConfigureAwait(false);
            Current = _build(2);
            await Current.StartAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return Current.DisposeAsync();
    }

    private static MongoDbContainer Build(string image, bool exitsWhileStarting)
    {
        MongoDbBuilder builder = new MongoDbBuilder(image).WithCappedCache();
        if (exitsWhileStarting)
        {
            builder = builder.WithEntrypoint("sh", "-c", "sleep 2; exit 48");
        }

        return builder.Build();
    }
}
