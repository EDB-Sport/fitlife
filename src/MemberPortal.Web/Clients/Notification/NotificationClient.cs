using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace MemberPortal.Web.Clients.Notification;

/// <summary>
/// Notification's <c>GET notifications?memberId={id}</c> and <c>GET notifications/mine</c> (#1028), reached through the
/// gateway's route <c>api/notification</c>, over a typed client. Every failure becomes a
/// <see cref="NotificationUnavailableException"/>.
/// </summary>
/// <param name="http">A client with the gateway's base address and the <see cref="BearerTokenHandler"/>, from <c>IHttpClientFactory</c>.</param>
public sealed class NotificationClient(HttpClient http) : INotificationClient
{
    private const string NotificationsPath = "api/notification/notifications";

    private const string MyNotificationsPath = NotificationsPath + "/mine";

    private const string FromTrainerPath = NotificationsPath + "/from-trainer";

    /// <inheritdoc />
    public Task<IReadOnlyList<NotificationResponse>> GetForMemberAsync(string memberId, string? accessToken, CancellationToken cancellationToken)
    {
        string path = $"{NotificationsPath}?memberId={Uri.EscapeDataString(memberId)}";
        return GetAsync(path, accessToken, cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<NotificationResponse>> GetMineAsync(CancellationToken cancellationToken)
    {
        // The cookie's token goes through the BearerTokenHandler, so the route's account decides whose list it is
        return GetAsync(MyNotificationsPath, accessToken: null, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ClientResult<int>> SendFromTrainerAsync(Guid? memberId, string text, CancellationToken cancellationToken)
    {
        // The cookie's token goes through the BearerTokenHandler: Notification asks Training who that trainer's members are
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(FromTrainerPath, UriKind.Relative))
        {
            Content = JsonContent.Create(new { memberId, text }),
        };
        try
        {
            using HttpResponseMessage response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                List<NotificationResponse>? sent = await response.Content.ReadFromJsonAsync<List<NotificationResponse>>(cancellationToken).ConfigureAwait(false);
                return ClientResult.Ok(sent?.Count ?? 0);
            }

            return await RefusalAsync(response, cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException exception)
        {
            throw new NotificationUnavailableException("Notification answered a body that isn't a list of notifications.", exception);
        }
        catch (HttpRequestException exception)
        {
            throw new NotificationUnavailableException("Notification can't be reached.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's timeout. The caller's own cancellation passes on untouched
            throw new NotificationUnavailableException("Notification didn't answer in time.", exception);
        }
    }

    // A 400 is Notification's refusal, and so is a 503 with a code (TrainingUnavailable); anything else is Notification down
    private static async Task<ClientResult<int>> RefusalAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.ServiceUnavailable)
        {
            string code = await ProblemDetailsReader.ReadCodeAsync(response, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.BadRequest || code.Length > 0)
            {
                return ClientResult.Problem<int>(response.StatusCode, code);
            }
        }

        throw new NotificationUnavailableException($"Notification answered {(int)response.StatusCode}.");
    }

    private async Task<IReadOnlyList<NotificationResponse>> GetAsync(string path, string? accessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        try
        {
            using HttpResponseMessage response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            List<NotificationResponse>? notifications =
                await response.Content.ReadFromJsonAsync<List<NotificationResponse>>(cancellationToken).ConfigureAwait(false);
            return notifications ?? throw new NotificationUnavailableException("Notification answered no notifications.");
        }
        catch (JsonException exception)
        {
            throw new NotificationUnavailableException("Notification answered a body that isn't a list of notifications.", exception);
        }
        catch (HttpRequestException exception)
        {
            throw new NotificationUnavailableException("Notification can't be reached, or answered an error.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's timeout. The caller's own cancellation passes on untouched
            throw new NotificationUnavailableException("Notification didn't answer in time.", exception);
        }
    }
}
