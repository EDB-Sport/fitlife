using System.Text.Json;

namespace MemberPortal.Web.DevTools;

/// <summary>
/// Reads the feature status file that <c>tools/dev/feature-status.sh</c> generates (#723). A missing file is null,
/// not an exception: the page says "ikke genereret".
/// </summary>
/// <param name="configuration">Holds the file's path under <see cref="FeatureStatusPathConfigurationKey"/>.</param>
public sealed class FeatureStatusReader(IConfiguration configuration) : IFeatureStatusReader
{
    /// <summary>The setting with the generated file's path (TEAM010: no path literal).</summary>
    public const string FeatureStatusPathConfigurationKey = "DevTools:FeatureStatusPath";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <inheritdoc />
    public async Task<FeatureStatus?> ReadAsync(CancellationToken cancellationToken)
    {
        string? path = configuration[FeatureStatusPathConfigurationKey];
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        using FileStream stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<FeatureStatus>(stream, Options, cancellationToken).ConfigureAwait(false);
    }
}
