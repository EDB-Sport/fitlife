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
            // Only the status counts, so the body is not read
            using HttpResponseMessage response = await http
                .GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            return new ServiceStatus(name, response.IsSuccessStatusCode, time.GetElapsedTime(start));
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
