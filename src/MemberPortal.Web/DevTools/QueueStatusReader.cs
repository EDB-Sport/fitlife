using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace MemberPortal.Web.DevTools;

/// <summary>
/// Reads RabbitMQ's queues from its management API for the status page (#715), directly over the compose network.
/// Counts only: it asks for the queue list and never for the messages themselves, which the management API removes
/// when it returns them.
/// </summary>
/// <param name="http">The client; its timeout is how long RabbitMQ gets to answer.</param>
/// <param name="configuration">Holds the address and the credentials, which only the compose stack sets.</param>
public sealed class QueueStatusReader(HttpClient http, IConfiguration configuration) : IQueueStatusReader
{
    /// <summary>The management API's queue list (TEAM010: no address literal).</summary>
    public const string QueuesUrlConfigurationKey = "DevTools:RabbitMqQueuesUrl";

    /// <summary>The management API's user: the <c>RABBITMQ_USERNAME</c> the services use.</summary>
    public const string UsernameConfigurationKey = "DevTools:RabbitMqUsername";

    /// <summary>The management API's password: the <c>RABBITMQ_PASSWORD</c> the services use.</summary>
    public const string PasswordConfigurationKey = "DevTools:RabbitMqPassword";

    /// <inheritdoc />
    public async Task<IReadOnlyList<QueueStatus>?> ReadAllAsync(CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(configuration[QueuesUrlConfigurationKey], UriKind.Absolute, out Uri? address) || !IsWebAddress(address))
        {
            return null;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", BasicCredentials());

        try
        {
            using HttpResponseMessage response = await http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            return await response.Content.ReadFromJsonAsync<List<QueueStatus>>(cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            return null; // RabbitMQ is not up yet, or not reachable
        }
        catch (JsonException)
        {
            return null; // not the queue list
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null; // the client's timeout
        }
    }

    private string BasicCredentials()
    {
        string username = configuration[UsernameConfigurationKey] ?? string.Empty;
        string password = configuration[PasswordConfigurationKey] ?? string.Empty;
        return Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));
    }

    private static bool IsWebAddress(Uri address)
    {
        return string.Equals(address.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal)
            || string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal);
    }
}
