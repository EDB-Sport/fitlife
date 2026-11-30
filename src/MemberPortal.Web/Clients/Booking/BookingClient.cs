using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace MemberPortal.Web.Clients.Booking;

/// <summary>
/// Booking's class schedule (<c>GET class-sessions</c>), reserving and the waitlist (#207), reached through the gateway's route
/// <c>api/booking</c>, over a typed client. A rejection is a <see cref="BookingAnswer"/> with Booking's <c>code</c>; every other
/// failure becomes a <see cref="BookingUnavailableException"/>.
/// </summary>
/// <param name="http">A client with the gateway's base address and the <see cref="BearerTokenHandler"/>, from <c>IHttpClientFactory</c>.</param>
public sealed class BookingClient(HttpClient http) : IBookingClient
{
    private const string ClassSessionsPath = "api/booking/class-sessions";

    private const string MyReservationsPath = "api/booking/reservations/mine";

    // Booking's ClassSessionNotFound: a 404 without a code is read as this one
    private const string ClassSessionNotFoundCode = "ClassSessionNotFound";

    // The statuses Booking says no with, each with a code (contracts/openapi/bookingservice.json)
    private static readonly HashSet<HttpStatusCode> RejectionStatuses =
        [HttpStatusCode.Forbidden, HttpStatusCode.NotFound, HttpStatusCode.Conflict, HttpStatusCode.ServiceUnavailable];

    /// <inheritdoc />
    public async Task<IReadOnlyList<ClassSessionResponse>> GetClassSessionsAsync(CancellationToken cancellationToken)
    {
        ClassSessionResponse[]? sessions;
        try
        {
            sessions = await http.GetFromJsonAsync<ClassSessionResponse[]>(new Uri(ClassSessionsPath, UriKind.Relative), cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            // No connection, or an error status (GetFromJsonAsync checks it)
            throw new BookingUnavailableException("Booking can't be reached, or answered an error.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's timeout. The caller's own cancellation passes on untouched
            throw new BookingUnavailableException("Booking didn't answer in time.", exception);
        }
        catch (JsonException exception)
        {
            throw new BookingUnavailableException("Booking's answer isn't a list of class sessions.", exception);
        }

        if (sessions is null)
        {
            throw new BookingUnavailableException("Booking's answer is empty.");
        }

        return sessions;
    }

    /// <inheritdoc />
    public Task<BookingAnswer> ReserveAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        return PostAsync($"{ClassSessionsPath}/{classSessionId}/reservations", cancellationToken);
    }

    /// <inheritdoc />
    public Task<BookingAnswer> JoinWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        return PostAsync($"{ClassSessionsPath}/{classSessionId}/waitlist", cancellationToken);
    }

    /// <inheritdoc />
    public async Task<MyReservationsResponse> GetMyReservationsAsync(CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync(new Uri(MyReservationsPath, UriKind.Relative), cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                throw new BookingForbiddenException("Booking answered 403: the account has no role Medlem.");
            }

            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw new BookingUnavailableException($"Booking answered {(int)response.StatusCode}.");
            }

            MyReservationsResponse? answer = await response.Content.ReadFromJsonAsync<MyReservationsResponse>(cancellationToken).ConfigureAwait(false);
            if (answer?.Reservations is null || answer.WaitlistEntries is null)
            {
                throw new BookingUnavailableException("Booking's answer has no reservations and waitlist entries.");
            }

            return answer;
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
        catch (JsonException exception)
        {
            throw new BookingUnavailableException("Booking's answer isn't the member's reservations.", exception);
        }
    }

    /// <inheritdoc />
    public Task<BookingAnswer> CancelReservationAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        return DeleteAsync($"{ClassSessionsPath}/{classSessionId}/reservations/mine", cancellationToken);
    }

    /// <inheritdoc />
    public Task<BookingAnswer> LeaveWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        return DeleteAsync($"{ClassSessionsPath}/{classSessionId}/waitlist/mine", cancellationToken);
    }

    // A DELETE of the member's own reservation or waitlist entry: 204 is accepted; 404 is NotFoundCode, there was nothing to
    // remove; 403, 409 and 503 are rejections with Booking's code; anything else, or no answer, is a BookingUnavailableException
    private async Task<BookingAnswer> DeleteAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.DeleteAsync(new Uri(path, UriKind.Relative), cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NoContent)
            {
                return BookingAnswer.Accepted();
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return BookingAnswer.Rejected(BookingAnswer.NotFoundCode);
            }

            if (RejectionStatuses.Contains(response.StatusCode))
            {
                return BookingAnswer.Rejected(await RejectionCodeAsync(response, cancellationToken).ConfigureAwait(false));
            }

            throw new BookingUnavailableException($"Booking answered {(int)response.StatusCode}.");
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
    }

    // A POST without a body: 201 is accepted (with the waitlist position when the body has one); 403, 404, 409 and 503 are
    // rejections with Booking's code; anything else, or no answer, is a BookingUnavailableException
    private async Task<BookingAnswer> PostAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.PostAsync(new Uri(path, UriKind.Relative), content: null, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Created)
            {
                return BookingAnswer.Accepted(await PositionAsync(response, cancellationToken).ConfigureAwait(false));
            }

            if (RejectionStatuses.Contains(response.StatusCode))
            {
                return BookingAnswer.Rejected(await RejectionCodeAsync(response, cancellationToken).ConfigureAwait(false));
            }

            throw new BookingUnavailableException($"Booking answered {(int)response.StatusCode}.");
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
    }

    // The waitlist position of #263's 201 { "position" }, or null when the body has none (a reservation's 201, or today's waitlist answer)
    private static async Task<int?> PositionAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using JsonDocument? body = await BodyAsync(response, cancellationToken).ConfigureAwait(false);
        if (body is null || body.RootElement.ValueKind != JsonValueKind.Object || !body.RootElement.TryGetProperty("position", out JsonElement position))
        {
            return null;
        }

        if (position.ValueKind == JsonValueKind.Number && position.TryGetInt32(out int value))
        {
            return value;
        }

        return null;
    }

    // The problem details' "code"; a 404 without one is a class session that is gone
    private static async Task<string?> RejectionCodeAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using JsonDocument? body = await BodyAsync(response, cancellationToken).ConfigureAwait(false);
        if (body is not null
            && body.RootElement.ValueKind == JsonValueKind.Object
            && body.RootElement.TryGetProperty("code", out JsonElement code)
            && code.ValueKind == JsonValueKind.String)
        {
            return code.GetString();
        }

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return ClassSessionNotFoundCode;
        }

        return null;
    }

    // The body as JSON, or null when it is empty or isn't JSON
    private static async Task<JsonDocument?> BodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            Stream content = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            return await JsonDocument.ParseAsync(content, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
