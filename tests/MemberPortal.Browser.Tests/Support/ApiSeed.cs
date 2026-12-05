using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace MemberPortal.Browser.Tests.Support;

/// <summary>
/// The set-up the browser flows do over HTTP before the browser starts (#937), and their clean-up after it: through the
/// gateway it logs the Træner demo account in, schedules a class session, registers a fresh member with a unique e-mail
/// and makes that account a member, or a member whose first fee the payment mock declines (#966), reserves a seat for
/// the member registered last (#964) or for a given member (#938), and cancels what it created. The routes and request shapes are the Postman e2e
/// collections' (tests/postman/e2e/*), and the demo centre and class type come from Booking's class schedule, since no
/// endpoint lists them. The browser then does only the step under test, and the flow no longer depends on the seeded
/// schedule's first free seat or on the Medlem demo account.
/// </summary>
public sealed class ApiSeed : IDisposable
{
    // The demo account and password from .env.example, the ones the compose stack seeds (#237); a stack with another
    // password sets FITLIFE_TRAENER_PASSWORD
    private const string TraenerEmail = "traener@fitlife.example";
    private const string DefaultTraenerPassword = "change-me-demo-traener";

    // The gateway's routes (tests/postman/e2e/* and deploy/compose/services.yml)
    private const string AccountsPath = "api/identity/accounts";
    private const string TokensPath = "api/identity/tokens";
    private const string MembersPath = "api/membership/members";
    private const string ClassSessionsPath = "api/booking/class-sessions";

    // The payment mock's declined example and the header Membership forwards to it, compose only (#901, #966)
    private const string MockResponseNameHeader = "x-mock-response-name";
    private const string DeclinedChargeExample = "charge-declined";

    // MembershipStatus.PaymentMissing in contracts/openapi/membershipservice.json
    private const string PaymentMissing = "PaymentMissing";

    // A week ahead, at an hour the demo seed never uses (it schedules 17:00 and 18:00), so the class session the flow
    // booked is unmistakable in the class schedule; a week is inside the 4 weeks a member may reserve ahead (#159)
    private const int DaysAhead = 7;
    private const int StartHour = 3;
    private const int StartMinute = 17;
    private const int ClassSessionDurationMinutes = 60;
    private const int DefaultClassSessionCapacity = 20;

    // Shown in the class schedule's instructor column, so the flow can find its own row among the demo sessions and the
    // cancelled rows a failed run left; unique per run, like the member's e-mail
    private const string ClassSessionInstructorName = "Browser Test";

    private readonly HttpClient _http;

    // ApiSeed disposes the handler it made itself; a handler handed in (the tests' recorder) stays its caller's
    private readonly HttpMessageHandler? _ownedHandler;
    private readonly TimeProvider _clock;
    private readonly string _traenerPassword;

    private readonly Dictionary<string, string> _memberTokens = new(StringComparer.Ordinal);

    private string? _traenerToken;

    // The last member the helper registered: the existing flows have exactly one, and their clean-up cancels its seat
    private string? _memberToken;

    /// <summary>Creates the set-up for the portal's gateway at <paramref name="baseAddress"/>.</summary>
    /// <param name="baseAddress">The gateway, <c>FITLIFE_BASE_URL</c> or the compose stack's default.</param>
    public ApiSeed(Uri baseAddress)
    {
        _ownedHandler = new SocketsHttpHandler();
        _http = new HttpClient(_ownedHandler, disposeHandler: false) { BaseAddress = baseAddress };
        _clock = TimeProvider.System;
        _traenerPassword = ConfiguredTraenerPassword();
    }

    internal ApiSeed(Uri baseAddress, HttpMessageHandler handler, TimeProvider clock, string traenerPassword)
    {
        _http = new HttpClient(handler, disposeHandler: false) { BaseAddress = baseAddress };
        _clock = clock;
        _traenerPassword = traenerPassword;
    }

    /// <summary>
    /// Schedules a class session for the flow to book: it logs the Træner demo account in, takes a centre and class type
    /// from Booking's class schedule, and creates a class session there a week ahead with <paramref name="capacity"/> seats.
    /// </summary>
    /// <param name="capacity">The number of seats; the waitlist flow schedules one, which member B fills (#938).</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The class session it scheduled.</returns>
    public async Task<SeededClassSession> ScheduleClassSessionAsync(int capacity = DefaultClassSessionCapacity, CancellationToken cancellationToken = default)
    {
        string traenerToken = await TraenerTokenAsync(cancellationToken).ConfigureAwait(false);

        JsonElement schedule;
        try
        {
            schedule = await _http.GetFromJsonAsync<JsonElement>(ClassSessionsPath, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            throw new InvalidOperationException("Booking's class schedule could not be read: no centre and class type to schedule a class session on.", exception);
        }

        if (schedule.ValueKind != JsonValueKind.Array || schedule.GetArrayLength() == 0)
        {
            throw new InvalidOperationException("Booking's class schedule is empty: no centre and class type to schedule a class session on.");
        }

        JsonElement reference = schedule[0];
        string instructorName = $"{ClassSessionInstructorName} {Guid.NewGuid():N}";
        var request = new ScheduleClassSessionRequest(
            reference.GetProperty("centerId").GetGuid(),
            reference.GetProperty("classTypeId").GetGuid(),
            instructorName,
            StartTime(),
            ClassSessionDurationMinutes,
            capacity);
        using var message = new HttpRequestMessage(HttpMethod.Post, ClassSessionsPath) { Content = JsonContent.Create(request) };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", traenerToken);
        using HttpResponseMessage response = await _http.SendAsync(message, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.Created)
        {
            throw new InvalidOperationException($"Booking answered {(int)response.StatusCode} when ApiSeed scheduled a class session.");
        }

        JsonElement created = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken).ConfigureAwait(false);
        return new SeededClassSession(
            created.GetProperty("id").GetGuid(),
            created.GetProperty("centerName").GetString() ?? "",
            created.GetProperty("classTypeName").GetString() ?? "",
            created.GetProperty("instructorName").GetString() ?? "",
            created.GetProperty("startTime").GetDateTimeOffset());
    }

    /// <summary>
    /// Registers a fresh member for the flow: a new account with a unique e-mail address and password, logged in, and
    /// made a member of FitLife with that account's own token.
    /// </summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The account the flow logs in with.</returns>
    public async Task<SeededMember> RegisterMemberAsync(CancellationToken cancellationToken = default)
    {
        SeededMember account = await RegisterAccountAsync(cancellationToken).ConfigureAwait(false);
        (string email, string password) = (account.Email, account.Password);
        _memberToken = await TokenForAsync(email, password, cancellationToken).ConfigureAwait(false);
        _memberTokens[email] = _memberToken;

        using var join = new HttpRequestMessage(HttpMethod.Post, MembersPath);
        join.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _memberToken);
        using HttpResponseMessage joined = await _http.SendAsync(join, cancellationToken).ConfigureAwait(false);
        if (joined.StatusCode != HttpStatusCode.Created)
        {
            throw new InvalidOperationException($"Membership answered {(int)joined.StatusCode} when ApiSeed made the member's account a member.");
        }

        return new SeededMember(email, password);
    }

    /// <summary>
    /// Registers a fresh member whose first fee the payment mock declines (#966): a new account with a unique e-mail,
    /// logged in, and joined with the mock's declined example, so the membership starts in Betaling mangler and
    /// "Betal nu" has a fee to pay. The join's answer must say PaymentMissing, or the stack's mock isn't declining and
    /// the flow would wait for a button the page never shows.
    /// </summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The account the flow logs in with.</returns>
    public async Task<SeededMember> RegisterMemberWithUnpaidFeeAsync(CancellationToken cancellationToken = default)
    {
        SeededMember account = await RegisterAccountAsync(cancellationToken).ConfigureAwait(false);
        _memberToken = await TokenForAsync(account.Email, account.Password, cancellationToken).ConfigureAwait(false);

        using var join = new HttpRequestMessage(HttpMethod.Post, MembersPath);
        join.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _memberToken);
        join.Headers.Add(MockResponseNameHeader, DeclinedChargeExample);
        using HttpResponseMessage joined = await _http.SendAsync(join, cancellationToken).ConfigureAwait(false);
        if (joined.StatusCode != HttpStatusCode.Created)
        {
            throw new InvalidOperationException($"Membership answered {(int)joined.StatusCode} when ApiSeed made the member's account a member with a declined fee.");
        }

        JsonElement member = await joined.Content.ReadFromJsonAsync<JsonElement>(cancellationToken).ConfigureAwait(false);
        string? status = null;
        if (member.TryGetProperty("membershipStatus", out JsonElement statusElement))
        {
            status = statusElement.GetString();
        }

        if (!string.Equals(status, PaymentMissing, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Membership answered membershipStatus {status ?? "(none)"} when ApiSeed joined with the declined example, expected {PaymentMissing}: the payment mock did not decline the first fee.");
        }

        return account;
    }

    /// <summary>
    /// Registers a fresh account that hasn't joined (#939): a unique e-mail address and password, nothing more, so the flow
    /// can go through Bliv medlem in the browser.
    /// </summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The account the flow logs in with.</returns>
    public async Task<SeededMember> RegisterAccountAsync(CancellationToken cancellationToken = default)
    {
        string email = $"{Guid.NewGuid():D}@example.test";
        string password = $"pw-{Guid.NewGuid():D}";

        using var account = new HttpRequestMessage(HttpMethod.Post, AccountsPath) { Content = JsonContent.Create(new CreateAccountRequest(email, password)) };
        using HttpResponseMessage response = await _http.SendAsync(account, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.Created)
        {
            throw new InvalidOperationException($"Identity answered {(int)response.StatusCode} when ApiSeed created the member's account.");
        }

        return new SeededMember(email, password);
    }

    /// <summary>
    /// Reserves the class session's seat for the member the helper registered (#964): Booking gives it to that member's
    /// own token, so a flow can open <c>/mine-bookinger</c> with a booking the browser did not make.
    /// </summary>
    /// <param name="classSessionId">The class session to reserve.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>A task that completes when Booking gave the member the seat.</returns>
    public async Task ReserveSeatAsync(Guid classSessionId, CancellationToken cancellationToken = default)
    {
        if (_memberToken is null)
        {
            throw new InvalidOperationException("ApiSeed has no member to reserve a seat for: call RegisterMemberAsync first.");
        }

        await ReserveSeatWithTokenAsync(_memberToken, classSessionId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Reserves the class session's seat for a member the helper registered (#938): the waitlist flow fills its one-seat
    /// class session with member B's reservation, over the API, so the browser does only member A's waitlist step.
    /// </summary>
    /// <param name="member">The member whose seat it becomes.</param>
    /// <param name="classSessionId">The class session to reserve.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>A task that completes when Booking gave the member the seat.</returns>
    public async Task ReserveSeatAsync(SeededMember member, Guid classSessionId, CancellationToken cancellationToken = default)
    {
        string token = await MemberTokenAsync(member, cancellationToken).ConfigureAwait(false);
        await ReserveSeatWithTokenAsync(token, classSessionId, cancellationToken).ConfigureAwait(false);
    }

    private async Task ReserveSeatWithTokenAsync(string token, Guid classSessionId, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, $"{ClassSessionsPath}/{classSessionId}/reservations");
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using HttpResponseMessage response = await _http.SendAsync(message, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.Created)
        {
            throw new InvalidOperationException($"Booking answered {(int)response.StatusCode} when ApiSeed reserved the member's seat.");
        }
    }

    /// <summary>Deletes the member's reservation on the class session over the API, quietly: a failed run may have none.</summary>
    /// <param name="classSessionId">The class session the flow booked.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>A task that completes when the gateway answered or the clean-up gave up.</returns>
    public async Task CancelReservationQuietlyAsync(Guid classSessionId, CancellationToken cancellationToken = default)
    {
        if (_memberToken is null)
        {
            return;
        }

        await SendQuietlyAsync(HttpMethod.Delete, $"{ClassSessionsPath}/{classSessionId}/reservations/mine", _memberToken, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Cancels the class session the flow scheduled, quietly: a failed run may have cancelled it already.</summary>
    /// <param name="classSessionId">The class session the flow scheduled.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>A task that completes when the gateway answered or the clean-up gave up.</returns>
    public async Task CancelClassSessionQuietlyAsync(Guid classSessionId, CancellationToken cancellationToken = default)
    {
        if (_traenerToken is null)
        {
            return;
        }

        await SendQuietlyAsync(HttpMethod.Post, $"{ClassSessionsPath}/{classSessionId}/cancellation", _traenerToken, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _http.Dispose();
        _ownedHandler?.Dispose();
    }

    private static string ConfiguredTraenerPassword()
    {
        return BrowserTestGate.Value("FITLIFE_TRAENER_PASSWORD") ?? DefaultTraenerPassword;
    }

    private async Task<string> TraenerTokenAsync(CancellationToken cancellationToken)
    {
        if (_traenerToken is null)
        {
            _traenerToken = await TokenForAsync(TraenerEmail, _traenerPassword, cancellationToken).ConfigureAwait(false);
        }

        return _traenerToken;
    }

    // The member's token: the one its registration got, or a new log-in when the helper registered it before (#938)
    private async Task<string> MemberTokenAsync(SeededMember member, CancellationToken cancellationToken)
    {
        if (!_memberTokens.TryGetValue(member.Email, out string? token))
        {
            token = await TokenForAsync(member.Email, member.Password, cancellationToken).ConfigureAwait(false);
            _memberTokens[member.Email] = token;
        }

        return token;
    }

    private async Task<string> TokenForAsync(string email, string password, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, TokensPath) { Content = JsonContent.Create(new LogInRequest(email, password)) };
        using HttpResponseMessage response = await _http.SendAsync(message, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new InvalidOperationException($"Identity answered {(int)response.StatusCode} when ApiSeed logged {email} in.");
        }

        JsonElement token = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken).ConfigureAwait(false);
        string? accessToken = token.GetProperty("accessToken").GetString();
        if (string.IsNullOrEmpty(accessToken))
        {
            throw new InvalidOperationException($"Identity answered no access token when ApiSeed logged {email} in.");
        }

        return accessToken;
    }

    private DateTimeOffset StartTime()
    {
        DateTime date = _clock.GetUtcNow().UtcDateTime.Date.AddDays(DaysAhead).AddHours(StartHour).AddMinutes(StartMinute);
        return new DateTimeOffset(date, TimeSpan.Zero);
    }

    // The clean-up runs after a failure that is already the one to report: no status and no connection is an error here
    private async Task SendQuietlyAsync(HttpMethod method, string path, string token, CancellationToken cancellationToken)
    {
        try
        {
            using var message = new HttpRequestMessage(method, path);
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using HttpResponseMessage response = await _http.SendAsync(message, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            // The gateway couldn't be reached; the flow's own failure is the one to report
        }
        catch (TaskCanceledException)
        {
            // The gateway didn't answer in time; the flow's own failure is the one to report
        }
    }

    private sealed record LogInRequest(string Email, string Password);

    private sealed record CreateAccountRequest(string Email, string Password);

    private sealed record ScheduleClassSessionRequest(Guid CenterId, Guid ClassTypeId, string InstructorName, DateTimeOffset StartsAt, int DurationMinutes, int Capacity);
}
