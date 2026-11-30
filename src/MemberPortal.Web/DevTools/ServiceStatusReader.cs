using System.Text.Json;

namespace MemberPortal.Web.DevTools;

/// <summary>
/// Reads each service's <c>/health</c> directly over the compose network, not through the gateway, which routes no
/// service's <c>/health</c> (#714).
/// </summary>
/// <param name="http">The client; its timeout is the time one service gets to answer.</param>
/// <param name="configuration">Holds the addresses, one per service under <see cref="HealthUrlsConfigurationKey"/>.</param>
/// <param name="time">Measures the response time.</param>
public sealed class ServiceStatusReader(HttpClient http, IConfiguration configuration, TimeProvider time) : IServiceStatusReader
{
    /// <summary>The section with one <c>name: address of /health</c> per service (TEAM010: no address literal).</summary>
    public const string HealthUrlsConfigurationKey = "DevTools:HealthUrls";

    /// <inheritdoc />
    public async Task<IReadOnlyList<ServiceStatus>> ReadAllAsync(CancellationToken cancellationToken)
    {
        IEnumerable<Task<ServiceStatus>> reads = configuration.GetSection(HealthUrlsConfigurationKey)
            .GetChildren()
            .Select(service => ReadAsync(service.Key, service.Value, cancellationToken));

        return await Task.WhenAll(reads).ConfigureAwait(false);
    }

    private async Task<ServiceStatus> ReadAsync(string name, string? healthUrl, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(healthUrl, UriKind.Absolute, out Uri? address) || !IsWebAddress(address))
        {
            return NoAnswer(name);
        }

        long start = time.GetTimestamp();
        try
        {
            // The status is the answer's code; the version is in its JSON body when the service maps /health with FitLife.Health (#716)
            using HttpResponseMessage response = await http
                .GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            string? version = await ReadVersionAsync(response, cancellationToken).ConfigureAwait(false);
            return new ServiceStatus(name, response.IsSuccessStatusCode, time.GetElapsedTime(start), version);
        }
        catch (HttpRequestException)
        {
            return NoAnswer(name);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return NoAnswer(name); // the client's timeout
        }
    }

    private static async Task<string?> ReadVersionAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("version", out JsonElement version)
                && version.ValueKind == JsonValueKind.String)
            {
                return version.GetString();
            }
        }
        catch (JsonException)
        {
            // Not JSON, like the gateway's "ok": the service answered, but it shows no version
        }

        return null;
    }

    private static bool IsWebAddress(Uri address)
    {
        return string.Equals(address.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal)
            || string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal);
    }

    private static ServiceStatus NoAnswer(string name)
    {
        return new ServiceStatus(name, IsUp: false, ResponseTime: null);
    }
}
