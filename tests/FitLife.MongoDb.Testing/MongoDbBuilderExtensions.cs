using Testcontainers.MongoDb;

namespace FitLife.MongoDb.Testing;

/// <summary>Starts the test MongoDB the way compose starts it (deploy/compose/infrastructure.yml).</summary>
public static class MongoDbBuilderExtensions
{
    /// <summary>
    /// Caps WiredTiger's cache at 0.25 GB, MongoDB's minimum, so a test run can't grow into the host's RAM and stall
    /// the machine (#1007). Every integration-test project that starts MongoDB goes through this.
    /// </summary>
    /// <param name="builder">The container builder whose mongod command to cap.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static MongoDbBuilder WithCappedCache(this MongoDbBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.WithCommand("--wiredTigerCacheSizeGB", "0.25");
    }
}
