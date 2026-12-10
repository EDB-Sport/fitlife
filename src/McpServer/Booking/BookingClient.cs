using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;

namespace McpServer.Booking;

/// <summary>
/// Booking's class schedule (<c>GET class-sessions</c>), one class session (<c>GET class-sessions/{id}</c>, #1293), the member's own reservations (<c>GET reservations/mine</c>, #704), and the
/// member's reserve, cancel, join and leave the waitlist (#705), reached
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
    public async Task<IReadOnlyList<ClassSession>> GetClassSessionsAsync(
        Guid? centerId, Guid? classTypeId, DateOnly? from, DateOnly? until, CancellationToken cancellationToken)
    {
        string path = PathOf(centerId, classTypeId, from, until);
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
    public async Task<ClassSession?> GetClassSessionAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync(new Uri($"{ClassSessionsPath}/{classSessionId}", UriKind.Relative), cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<ClassSession>(cancellationToken).ConfigureAwait(false)
                ?? throw new BookingUnavailableException("Booking's answer is empty.");
        }
        catch (HttpRequestException exception)
        {
            throw new BookingUnavailableException("Booking can't be reached, or answered an error.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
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

    // The class schedule's path with the filters and the window it is asked for; Booking applies its defaults for what is left out
    private static string PathOf(Guid? centerId, Guid? classTypeId, DateOnly? from, DateOnly? until)
    {
        var query = new List<string>(4);
        if (centerId is Guid center)
        {
            query.Add($"centerId={center}");
        }

        if (classTypeId is Guid classType)
        {
            query.Add($"classTypeId={classType}");
        }

        if (from is DateOnly firstDay)
        {
            query.Add($"from={firstDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
        }

        if (until is DateOnly lastDay)
        {
            query.Add($"to={lastDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
        }

        if (query.Count == 0)
        {
            return ClassSessionsPath;
        }

        return $"{ClassSessionsPath}?{string.Join("&", query)}";
    }

    /// <inheritdoc />
    public Task<BookingAnswer<MyReservations>> GetMyReservationsAsync(string? authorization, CancellationToken cancellationToken)
    {
        return SendAsync(HttpMethod.Get, MyReservationsPath, authorization, ReadMyReservationsAsync, cancellationToken);
    }

    /// <inheritdoc />
    public Task<BookingAnswer<Reservation>> ReserveSeatAsync(Guid classSessionId, string? authorization, CancellationToken cancellationToken)
    {
        return SendAsync(HttpMethod.Post, $"{ClassSessionsPath}/{classSessionId}/reservations", authorization, ReadAsync<Reservation>, cancellationToken);
    }

    /// <inheritdoc />
    public Task<BookingAnswer<Done>> CancelReservationAsync(Guid classSessionId, string? authorization, CancellationToken cancellationToken)
    {
        return SendAsync(HttpMethod.Delete, $"{ClassSessionsPath}/{classSessionId}/reservations/mine", authorization, DoneOn(classSessionId), cancellationToken);
    }

    /// <inheritdoc />
    public Task<BookingAnswer<WaitlistEntry>> JoinWaitlistAsync(Guid classSessionId, string? authorization, CancellationToken cancellationToken)
    {
        return SendAsync(HttpMethod.Post, $"{ClassSessionsPath}/{classSessionId}/waitlist", authorization, ReadAsync<WaitlistEntry>, cancellationToken);
    }

    /// <inheritdoc />
    public Task<BookingAnswer<Done>> LeaveWaitlistAsync(Guid classSessionId, string? authorization, CancellationToken cancellationToken)
    {
        return SendAsync(HttpMethod.Delete, $"{ClassSessionsPath}/{classSessionId}/waitlist/mine", authorization, DoneOn(classSessionId), cancellationToken);
    }

    // A member's call with the caller's token (#704, #705): a success status is read into the value, any other status under 500 is a
    // rejection with its status and code, and a server error, no answer or a body that can't be read is a BookingUnavailableException
    private async Task<BookingAnswer<T>> SendAsync<T>(
        HttpMethod method, string path, string? authorization, Func<HttpResponseMessage, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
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
                return BookingAnswer.Rejected<T>((int)response.StatusCode, await CodeAsync(response, cancellationToken).ConfigureAwait(false));
            }

            return BookingAnswer.Ok(await read(response, cancellationToken).ConfigureAwait(false));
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

    private static async Task<MyReservations> ReadMyReservationsAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        MyReservations? answer = await response.Content.ReadFromJsonAsync<MyReservations>(cancellationToken).ConfigureAwait(false);
        if (answer?.Reservations is null || answer.WaitlistEntries is null)
        {
            throw new BookingUnavailableException("Booking's answer has no reservations and waitlist entries.");
        }

        return answer;
    }

    // A 201's body: the reservation, or the waitlist entry
    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
        where T : class
    {
        T? answer = await response.Content.ReadFromJsonAsync<T>(cancellationToken).ConfigureAwait(false);
        return answer ?? throw new BookingUnavailableException("Booking's answer is empty.");
    }

    // A 204 has no body: done on the class session it was asked about
    private static Func<HttpResponseMessage, CancellationToken, Task<Done>> DoneOn(Guid classSessionId)
    {
        return (_, _) => Task.FromResult(new Done(classSessionId));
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
