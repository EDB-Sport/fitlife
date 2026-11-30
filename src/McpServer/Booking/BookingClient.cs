using System.Net.Http.Json;
using System.Text.Json;

namespace McpServer.Booking;

/// <summary>
/// Booking's class schedule (<c>GET class-sessions</c>) and the member's own reservations (<c>GET reservations/mine</c>, #704), reached
/// through the gateway's route <c>api/booking</c> (#213), over a typed client. A member's call carries the caller's own token and gives a
/// rejection back with its status and <c>code</c>; every other failure becomes a <see cref="BookingUnavailableException"/>.
/// </summary>
/// <param name="http">A client with the gateway's base address, from <c>IHttpClientFactory</c>.</param>
public sealed class BookingClient(HttpClient http) : IBookingClient
{
    /// <summary>The configuration key of the gateway's address.</summary>
    public const string BaseUrlConfigurationKey = "Gateway:BaseUrl";

    private const string ClassSessionsPath = "api/booking/class-sessions";

    private const string MyReservationsPath = "api/booking/reservations/mine";

    private const int FirstServerError = 500;

    /// <inheritdoc />
    public async Task<IReadOnlyList<ClassSession>> GetClassSessionsAsync(Guid? centerId, CancellationToken cancellationToken)
    {
        string path = ClassSessionsPath;
        if (centerId is Guid center)
        {
            path = $"{ClassSessionsPath}?centerId={center}";
        }

        ClassSession[]? sessions;
        try
        {
            sessions = await http.GetFromJsonAsync<ClassSession[]>(new Uri(path, UriKind.Relative), cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            // No connection, or an error status (GetFromJsonAsync checks it)
            throw new BookingUnavailableException("Booking can't be reached, or answered an error.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Booking didn't answer in time: HttpClient's timeout, as a TaskCanceledException while it waits for the answer
            // and as a plain OperationCanceledException while the body is read. The caller's own cancellation passes on untouched
            throw new BookingUnavailableException("Booking didn't answer in time.", exception);
        }
        catch (IOException exception)
        {
            // The connection ended in the middle of the body (HttpIOException is an IOException)
            throw new BookingUnavailableException("The connection to Booking ended before the answer was read.", exception);
        }
        catch (JsonException exception)
        {
            throw new BookingUnavailableException("Booking's answer can't be read.", exception);
        }

        if (sessions is null)
        {
            throw new BookingUnavailableException("Booking's answer is empty.");
        }

        return sessions;
    }

    /// <inheritdoc />
    public async Task<BookingAnswer<MyReservations>> GetMyReservationsAsync(string? authorization, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(MyReservationsPath, UriKind.Relative));
        if (authorization is not null)
        {
            // The caller's header as it came, never logged (TEAM003); Booking checks it and decides
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        try
        {
            using HttpResponseMessage response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if ((int)response.StatusCode >= FirstServerError)
            {
                throw new BookingUnavailableException($"Booking answered {(int)response.StatusCode}.");
            }

            if (!response.IsSuccessStatusCode)
            {
                return BookingAnswer.Rejected<MyReservations>((int)response.StatusCode, await CodeAsync(response, cancellationToken).ConfigureAwait(false));
            }

            MyReservations? answer = await response.Content.ReadFromJsonAsync<MyReservations>(cancellationToken).ConfigureAwait(false);
            if (answer?.Reservations is null || answer.WaitlistEntries is null)
            {
                throw new BookingUnavailableException("Booking's answer has no reservations and waitlist entries.");
            }

            return BookingAnswer.Ok(answer);
        }
        catch (HttpRequestException exception)
        {
            throw new BookingUnavailableException("Booking can't be reached.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's timeout. The caller's own cancellation passes on untouched
            throw new BookingUnavailableException("Booking didn't answer in time.", exception);
        }
        catch (IOException exception)
        {
            throw new BookingUnavailableException("The connection to Booking ended before the answer was read.", exception);
        }
        catch (JsonException exception)
        {
            throw new BookingUnavailableException("Booking's answer can't be read.", exception);
        }
    }

    // The problem details' "code", or empty when the body has none or isn't JSON
    private static async Task<string> CodeAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            Stream content = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using JsonDocument problem = await JsonDocument.ParseAsync(content, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (problem.RootElement.ValueKind == JsonValueKind.Object
                && problem.RootElement.TryGetProperty("code", out JsonElement code)
                && code.ValueKind == JsonValueKind.String)
            {
                return code.GetString() ?? string.Empty;
            }

            return string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }
}
