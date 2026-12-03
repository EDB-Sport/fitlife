using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace MemberPortal.Web.Clients.Booking;

/// <summary>
/// Booking's class schedule (<c>GET class-sessions</c>), reserving and the waitlist (#207), the member's own reservations
/// (#208), and staff scheduling, moving and cancelling a class session (#739), reached through the gateway's route
/// <c>api/booking</c>, over a typed client. A rejection is a <see cref="ClientResult{T}"/> problem with Booking's <c>code</c>; every other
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

    // The statuses Booking refuses a move or a cancellation with, each with a code (#239, #241); 403 is another Træner's class session (#1143)
    private static readonly HashSet<HttpStatusCode> StaffRejectionStatuses = [HttpStatusCode.Forbidden, HttpStatusCode.NotFound, HttpStatusCode.Conflict];

    // The statuses Booking refuses to schedule a class session with: a field it doesn't accept, no such centre or class type
    // (#238), or an instructor with another class session at that time (#1143)
    private static readonly HashSet<HttpStatusCode> ScheduleRejectionStatuses = [HttpStatusCode.BadRequest, HttpStatusCode.NotFound, HttpStatusCode.Conflict];

    /// <inheritdoc />
    public async Task<IReadOnlyList<ClassSessionResponse>> GetClassSessionsAsync(DateOnly? from, DateOnly? until, CancellationToken cancellationToken)
    {
        ClassSessionResponse[]? sessions;
        try
        {
            sessions = await http.GetFromJsonAsync<ClassSessionResponse[]>(new Uri(PathOf(from, until), UriKind.Relative), cancellationToken).ConfigureAwait(false);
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

    // The class schedule's path with the window it is asked for; Booking applies its defaults for what is left out (#1205)
    private static string PathOf(DateOnly? from, DateOnly? until)
    {
        var query = new List<string>(2);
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
    public Task<ClientResult<int?>> ReserveAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        return PostAsync($"{ClassSessionsPath}/{classSessionId}/reservations", cancellationToken);
    }

    /// <inheritdoc />
    public Task<ClientResult<int?>> JoinWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        return PostAsync($"{ClassSessionsPath}/{classSessionId}/waitlist", cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ClientResult<int?>> ScheduleClassSessionAsync(ScheduleClassSessionRequest request, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(ClassSessionsPath, UriKind.Relative)) { Content = JsonContent.Create(request) };
        // Booking's 400 and 404 on scheduling carry only a title, so the page has one sentence for them
        return await SendStaffAsync(message, HttpStatusCode.Created, ScheduleRejectionStatuses, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ClientResult<int?>> ChangeStartAsync(Guid classSessionId, DateTimeOffset startsAt, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Put, new Uri($"{ClassSessionsPath}/{classSessionId}/start", UriKind.Relative))
        {
            Content = JsonContent.Create(new ChangeStartRequest(startsAt)),
        };
        return await SendStaffAsync(message, HttpStatusCode.NoContent, StaffRejectionStatuses, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ClientResult<int?>> ChangeCapacityAsync(Guid classSessionId, int capacity, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Put, new Uri($"{ClassSessionsPath}/{classSessionId}/capacity", UriKind.Relative))
        {
            Content = JsonContent.Create(new ChangeCapacityRequest(capacity)),
        };
        return await SendStaffAsync(message, HttpStatusCode.NoContent, StaffRejectionStatuses, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ClientResult<int?>> CancelClassSessionAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri($"{ClassSessionsPath}/{classSessionId}/cancellation", UriKind.Relative));
        return await SendStaffAsync(message, HttpStatusCode.NoContent, StaffRejectionStatuses, cancellationToken).ConfigureAwait(false);
    }

    // A staff change (#739): the accepted status is ok, a rejection status a problem with Booking's code. Anything else, a 403
    // without a code among them (a token without Træner or Admin, which the page's policy keeps out), is a BookingUnavailableException
    private async Task<ClientResult<int?>> SendStaffAsync(HttpRequestMessage message, HttpStatusCode accepted, HashSet<HttpStatusCode> rejections, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.SendAsync(message, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == accepted)
            {
                return ClientResult.Ok<int?>(null, response.StatusCode);
            }

            string code = await RejectionCodeAsync(response, cancellationToken).ConfigureAwait(false);
            bool isRoleMissing = response.StatusCode == HttpStatusCode.Forbidden && code.Length == 0;
            if (rejections.Contains(response.StatusCode) && !isRoleMissing)
            {
                return ClientResult.Problem<int?>(response.StatusCode, code);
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

    /// <inheritdoc />
    public async Task<ParticipantsResponse> GetParticipantsAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        try
        {
            var path = new Uri($"{ClassSessionsPath}/{classSessionId}/participants", UriKind.Relative);
            using HttpResponseMessage response = await http.GetAsync(path, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            ParticipantsResponse? answer = await response.Content.ReadFromJsonAsync<ParticipantsResponse>(cancellationToken).ConfigureAwait(false);
            if (answer?.Reservations is null || answer.WaitlistEntries is null)
            {
                throw new BookingUnavailableException("Booking's answer has no reservations and waitlist entries.");
            }

            return answer;
        }
        catch (HttpRequestException exception)
        {
            throw new BookingUnavailableException("Booking can't be reached, or answered an error.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's timeout. The caller's own cancellation passes on untouched
            throw new BookingUnavailableException("Booking didn't answer in time.", exception);
        }
        catch (JsonException exception)
        {
            throw new BookingUnavailableException("Booking's answer isn't who is on a class session.", exception);
        }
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
    public Task<ClientResult<int?>> CancelReservationAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        return DeleteAsync($"{ClassSessionsPath}/{classSessionId}/reservations/mine", cancellationToken);
    }

    /// <inheritdoc />
    public Task<ClientResult<int?>> LeaveWaitlistAsync(Guid classSessionId, CancellationToken cancellationToken)
    {
        return DeleteAsync($"{ClassSessionsPath}/{classSessionId}/waitlist/mine", cancellationToken);
    }

    // A DELETE of the member's own reservation or waitlist entry: 204 is ok; 403, 404 (nothing to remove), 409 and 503 are
    // problems with Booking's code; anything else, or no answer, is a BookingUnavailableException
    private async Task<ClientResult<int?>> DeleteAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.DeleteAsync(new Uri(path, UriKind.Relative), cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NoContent)
            {
                return ClientResult.Ok<int?>(null, response.StatusCode);
            }

            if (RejectionStatuses.Contains(response.StatusCode))
            {
                return ClientResult.Problem<int?>(response.StatusCode, await ProblemDetailsReader.ReadCodeAsync(response, cancellationToken).ConfigureAwait(false));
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

    // A POST without a body: 201 is ok (with the waitlist position when the body has one); 403, 404, 409 and 503 are
    // problems with Booking's code; anything else, or no answer, is a BookingUnavailableException
    private async Task<ClientResult<int?>> PostAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.PostAsync(new Uri(path, UriKind.Relative), content: null, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Created)
            {
                return ClientResult.Ok(await PositionAsync(response, cancellationToken).ConfigureAwait(false), response.StatusCode);
            }

            if (RejectionStatuses.Contains(response.StatusCode))
            {
                return ClientResult.Problem<int?>(response.StatusCode, await RejectionCodeAsync(response, cancellationToken).ConfigureAwait(false));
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
    private static async Task<string> RejectionCodeAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        string code = await ProblemDetailsReader.ReadCodeAsync(response, cancellationToken).ConfigureAwait(false);
        if (code.Length == 0 && response.StatusCode == HttpStatusCode.NotFound)
        {
            return ClassSessionNotFoundCode;
        }

        return code;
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
