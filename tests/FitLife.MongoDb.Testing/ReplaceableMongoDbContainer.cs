using DotNet.Testcontainers.Containers;
using Testcontainers.MongoDb;

namespace FitLife.MongoDb.Testing;

/// <summary>A MongoDB test container that is replaced by a new one, once, when it exits while it starts.</summary>
public sealed class ReplaceableMongoDbContainer : IAsyncDisposable
{
    private readonly Func<int, MongoDbContainer> _build;

    /// <summary>Builds the first container without starting it.</summary>
    /// <param name="build">Builds the container for the given start attempt (1, 2).</param>
    public ReplaceableMongoDbContainer(Func<int, MongoDbContainer> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        _build = build;
        Current = build(1);
    }

    /// <summary>The container in use: the first one, or the second after a replacement.</summary>
    public MongoDbContainer Current { get; private set; }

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
}
