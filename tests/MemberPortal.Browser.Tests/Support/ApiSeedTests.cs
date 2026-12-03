using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Time.Testing;

namespace MemberPortal.Browser.Tests.Support;

/// <summary>
/// Proves the browser flows' set-up over HTTP (#937) without a stack: a recording <see cref="HttpMessageHandler"/> answers
/// as the gateway's Identity, Membership and Booking routes do (tests/postman/e2e/*), and each test asserts the request
/// <see cref="ApiSeed"/> sent: the trainer's log-in, the class session it schedules, the fresh member's account and
/// membership, and the clean-up. The flows themselves run only with <c>FITLIFE_BROWSER_TESTS=1</c>; these tests run in
/// every test run.
/// </summary>
public sealed class ApiSeedTests
{
    private static readonly Uri BaseAddress = new("http://localhost:8080", UriKind.Absolute);

    private static readonly Guid CenterId = new("6f1c2d1e-0000-4000-8000-000000000001");
    private static readonly Guid ClassTypeId = new("7a2b3c4d-0000-4000-8000-000000000002");
    private static readonly Guid ScheduledClassSessionId = new("22222222-2222-4222-8222-222222222222");
    private static readonly string[] MedlemRoles = ["Medlem"];
    private static readonly string[] TwoAccounts = ["/api/identity/accounts", "/api/identity/accounts"];

    // The fake clock: a week ahead of it is the start the helper schedules on
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset StartsAt = new(2026, 12, 8, 3, 17, 0, TimeSpan.Zero);

    private const string TrainerEmail = "traener@fitlife.example";
    private const string TrainerPassword = "pw-trainer";

    private const string Schedule = """
        [
          {
            "id": "11111111-1111-4111-8111-111111111111",
            "centerId": "6f1c2d1e-0000-4000-8000-000000000001",
            "centerName": "FitLife Center 1",
            "classTypeId": "7a2b3c4d-0000-4000-8000-000000000002",
            "classTypeName": "Yoga",
            "instructorName": "Mette",
            "startTime": "2026-12-08T17:00:00+00:00",
            "durationMinutes": 60,
            "capacity": 20,
            "freeSeats": 20,
            "isCancelled": false
          }
        ]
        """;

    /// <summary>
    /// The class session a flow books is one the helper scheduled: it logs the Træner demo account in, reads the class
    /// schedule for a centre and class type, and schedules a class session there a week ahead.
    /// </summary>
    /// <returns>A task that completes when the request is proven.</returns>
    [Test]
    public async Task ScheduleClassSession_AnyRun_LogsTheTrainerInAndSchedulesItsOwnClassSession()
    {
        using var handler = new RecordingHandler((request, body) => (request.Method, PathOf(request)) switch
        {
            (var method, "/api/identity/tokens") when method == HttpMethod.Post =>
                Json(HttpStatusCode.OK, new { accessToken = "trainer-token" }),
            (var method, "/api/booking/class-sessions") when method == HttpMethod.Get =>
                Json(HttpStatusCode.OK, JsonDocument.Parse(Schedule).RootElement.Clone()),
            (var method, "/api/booking/class-sessions") when method == HttpMethod.Post =>
                ScheduledFrom(body),
            (var method, var path) => throw new InvalidOperationException($"Unexpected request: {method} {path}"),
        });
        using var seed = new ApiSeed(BaseAddress, handler, new FakeTimeProvider(Now), TrainerPassword);

        SeededClassSession classSession = await seed.ScheduleClassSessionAsync().ConfigureAwait(false);

        Assert.Multiple(() =>
        {
            Assert.That(classSession.Id, Is.EqualTo(ScheduledClassSessionId));
            Assert.That(classSession.CenterName, Is.EqualTo("FitLife Center 1"));
            Assert.That(classSession.ClassTypeName, Is.EqualTo("Yoga"));
            Assert.That(classSession.InstructorName, Does.StartWith("Browser Test "));
            Assert.That(classSession.StartsAt, Is.EqualTo(StartsAt));
            Assert.That(handler.Requests, Has.Count.EqualTo(3), "the log-in, the schedule and the class session");
            Assert.That(handler.Requests[0].Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(handler.Requests[0].Path, Is.EqualTo("/api/identity/tokens"));
            Assert.That(handler.Requests[0].Authorization, Is.Null, "the log-in carries no token yet");
            Assert.That(handler.Requests[1].Method, Is.EqualTo(HttpMethod.Get));
            Assert.That(handler.Requests[1].Path, Is.EqualTo("/api/booking/class-sessions"));
            Assert.That(handler.Requests[2].Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(handler.Requests[2].Path, Is.EqualTo("/api/booking/class-sessions"));
            Assert.That(handler.Requests[2].Authorization, Is.EqualTo("Bearer trainer-token"), "Booking schedules only for Træner or Admin");
        });

        using var login = JsonDocument.Parse(handler.Requests[0].Body);
        Assert.Multiple(() =>
        {
            Assert.That(login.RootElement.GetProperty("email").GetString(), Is.EqualTo(TrainerEmail));
            Assert.That(login.RootElement.GetProperty("password").GetString(), Is.EqualTo(TrainerPassword));
        });

        using var scheduled = JsonDocument.Parse(handler.Requests[2].Body);
        Assert.Multiple(() =>
        {
            Assert.That(classSession.InstructorName, Is.EqualTo(scheduled.RootElement.GetProperty("instructorName").GetString()));
            Assert.That(scheduled.RootElement.GetProperty("centerId").GetGuid(), Is.EqualTo(CenterId));
            Assert.That(scheduled.RootElement.GetProperty("classTypeId").GetGuid(), Is.EqualTo(ClassTypeId));
            Assert.That(scheduled.RootElement.GetProperty("instructorName").GetString(), Is.Not.Empty);
            Assert.That(scheduled.RootElement.GetProperty("startsAt").GetDateTimeOffset(), Is.EqualTo(StartsAt));
            Assert.That(scheduled.RootElement.GetProperty("durationMinutes").GetInt32(), Is.EqualTo(60));
            Assert.That(scheduled.RootElement.GetProperty("capacity").GetInt32(), Is.EqualTo(20));
        });
    }

    /// <summary>
    /// Every flow gets its own member: each call creates an account with a new e-mail address and password, logs it in,
    /// and makes it a member of FitLife with that account's own token.
    /// </summary>
    /// <returns>A task that completes when the requests are proven.</returns>
    [Test]
    public async Task RegisterMember_TwoRuns_CreatesTwoAccountsWithUniqueEmailsAndMakesEachOneAMember()
    {
        using var handler = new RecordingHandler((request, body) => (request.Method, PathOf(request)) switch
        {
            (var method, "/api/identity/accounts") when method == HttpMethod.Post =>
                Json(HttpStatusCode.Created, new { id = Guid.NewGuid(), email = EmailIn(body), roles = MedlemRoles }),
            (var method, "/api/identity/tokens") when method == HttpMethod.Post =>
                Json(HttpStatusCode.OK, new { accessToken = $"token-{EmailIn(body)}" }),
            (var method, "/api/membership/members") when method == HttpMethod.Post =>
                Json(HttpStatusCode.Created, new { memberId = Guid.NewGuid(), isActive = true }),
            (var method, var path) => throw new InvalidOperationException($"Unexpected request: {method} {path}"),
        });
        using var seed = new ApiSeed(BaseAddress, handler, new FakeTimeProvider(Now), TrainerPassword);

        SeededMember first = await seed.RegisterMemberAsync().ConfigureAwait(false);
        SeededMember second = await seed.RegisterMemberAsync().ConfigureAwait(false);

        Assert.Multiple(() =>
        {
            Assert.That(first.Email, Is.Not.EqualTo(second.Email), "a fresh member per run");
            Assert.That(first.Email, Does.EndWith("@example.test"));
            Assert.That(first.Password, Is.Not.EqualTo(second.Password));
            Assert.That(handler.Requests, Has.Count.EqualTo(6), "three requests per member");
        });

        SeededMember[] members = [first, second];
        for (int index = 0; index < members.Length; index++)
        {
            SeededMember member = members[index];
            int start = index * 3;
            using var account = JsonDocument.Parse(handler.Requests[start].Body);
            using var login = JsonDocument.Parse(handler.Requests[start + 1].Body);
            Assert.Multiple(() =>
            {
                Assert.That(handler.Requests[start].Path, Is.EqualTo("/api/identity/accounts"));
                Assert.That(account.RootElement.GetProperty("email").GetString(), Is.EqualTo(member.Email));
                Assert.That(account.RootElement.GetProperty("password").GetString(), Is.EqualTo(member.Password));
                Assert.That(handler.Requests[start + 1].Path, Is.EqualTo("/api/identity/tokens"));
                Assert.That(login.RootElement.GetProperty("email").GetString(), Is.EqualTo(member.Email));
                Assert.That(handler.Requests[start + 2].Path, Is.EqualTo("/api/membership/members"));
                Assert.That(handler.Requests[start + 2].Authorization, Is.EqualTo($"Bearer token-{member.Email}"), "the new account joins with its own token");
            });
        }
    }

    /// <summary>
    /// A member with an unpaid fee (#966): the account and log-in of <see cref="ApiSeed.RegisterMemberAsync"/>, and the join
    /// carries the payment mock's declined example, so the membership starts in Betaling mangler and "Betal nu" has a
    /// fee to pay. The join's answer is checked, so a flow never runs against a member who owes nothing.
    /// </summary>
    /// <returns>A task that completes when the requests are proven.</returns>
    [Test]
    public async Task RegisterMemberWithUnpaidFee_OneRun_JoinsWithTheDeclinedExampleAndIsPaymentMissing()
    {
        using var handler = new RecordingHandler((request, body) => (request.Method, PathOf(request)) switch
        {
            (var method, "/api/identity/accounts") when method == HttpMethod.Post =>
                Json(HttpStatusCode.Created, new { id = Guid.NewGuid(), email = EmailIn(body), roles = MedlemRoles }),
            (var method, "/api/identity/tokens") when method == HttpMethod.Post =>
                Json(HttpStatusCode.OK, new { accessToken = $"token-{EmailIn(body)}" }),
            (var method, "/api/membership/members") when method == HttpMethod.Post =>
                Json(HttpStatusCode.Created, new { memberId = Guid.NewGuid(), membershipStatus = "PaymentMissing", isActive = false }),
            (var method, var path) => throw new InvalidOperationException($"Unexpected request: {method} {path}"),
        });
        using var seed = new ApiSeed(BaseAddress, handler, new FakeTimeProvider(Now), TrainerPassword);

        SeededMember member = await seed.RegisterMemberWithUnpaidFeeAsync().ConfigureAwait(false);

        Assert.That(handler.Requests, Has.Count.EqualTo(3), "the account, the log-in and the join");
        RecordedRequest join = handler.Requests[2];
        Assert.Multiple(() =>
        {
            Assert.That(join.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(join.Path, Is.EqualTo("/api/membership/members"));
            Assert.That(join.Authorization, Is.EqualTo($"Bearer token-{member.Email}"), "the new account joins with its own token");
            Assert.That(join.MockResponseName, Is.EqualTo("charge-declined"), "the payment mock's declined example");
        });
    }

    /// <summary>
    /// A join that didn't end in Betaling mangler is an error: the flow would otherwise click a "Betal nu" that the
    /// page never shows, and the message would not say why (#966).
    /// </summary>
    /// <returns>A task that completes when the error is proven.</returns>
    [Test]
    public async Task RegisterMemberWithUnpaidFee_WhenTheMockApproves_Throws()
    {
        using var handler = new RecordingHandler((request, body) => (request.Method, PathOf(request)) switch
        {
            (var method, "/api/identity/accounts") when method == HttpMethod.Post =>
                Json(HttpStatusCode.Created, new { id = Guid.NewGuid(), email = EmailIn(body), roles = MedlemRoles }),
            (var method, "/api/identity/tokens") when method == HttpMethod.Post =>
                Json(HttpStatusCode.OK, new { accessToken = $"token-{EmailIn(body)}" }),
            (var method, "/api/membership/members") when method == HttpMethod.Post =>
                Json(HttpStatusCode.Created, new { memberId = Guid.NewGuid(), membershipStatus = "Active", isActive = true }),
            (var method, var path) => throw new InvalidOperationException($"Unexpected request: {method} {path}"),
        });
        using var seed = new ApiSeed(BaseAddress, handler, new FakeTimeProvider(Now), TrainerPassword);

        await Assert.ThatAsync(async () => await seed.RegisterMemberWithUnpaidFeeAsync().ConfigureAwait(false),
            Throws.InvalidOperationException.With.Message.Contains("PaymentMissing")).ConfigureAwait(false);
    }

    /// <summary>
    /// A fresh account that hasn't joined (#939): it is created with a unique e-mail, and nothing is sent to Membership, so
    /// the browser can go through Bliv medlem itself.
    /// </summary>
    /// <returns>A task that completes when the requests are proven.</returns>
    [Test]
    public async Task RegisterAccount_TwoRuns_CreatesTwoAccountsWithUniqueEmailsAndJoinsNeither()
    {
        using var handler = new RecordingHandler((request, body) => (request.Method, PathOf(request)) switch
        {
            (var method, "/api/identity/accounts") when method == HttpMethod.Post =>
                Json(HttpStatusCode.Created, new { id = Guid.NewGuid(), email = EmailIn(body), roles = MedlemRoles }),
            (var method, var path) => throw new InvalidOperationException($"Unexpected request: {method} {path}"),
        });
        using var seed = new ApiSeed(BaseAddress, handler, new FakeTimeProvider(Now), TrainerPassword);

        SeededMember first = await seed.RegisterAccountAsync().ConfigureAwait(false);
        SeededMember second = await seed.RegisterAccountAsync().ConfigureAwait(false);

        Assert.Multiple(() =>
        {
            Assert.That(first.Email, Is.Not.EqualTo(second.Email), "a fresh account per run");
            Assert.That(first.Email, Does.EndWith("@example.test"));
            Assert.That(handler.Requests.Select(request => request.Path), Is.EqualTo(TwoAccounts), "no log-in and no join");
        });
    }

    /// <summary>
    /// The clean-up removes the reservation over the API, with the member's token, and a failed run that never booked
    /// one is not an error: Booking answers 404 when there is nothing to remove.
    /// </summary>
    /// <returns>A task that completes when the request is proven.</returns>
    [Test]
    public async Task CancelReservationQuietly_AFailedRunWithoutAReservation_DeletesItAndDoesNotThrow()
    {
        using var handler = new RecordingHandler((request, body) => (request.Method, PathOf(request)) switch
        {
            (var method, "/api/identity/accounts") when method == HttpMethod.Post =>
                Json(HttpStatusCode.Created, new { id = Guid.NewGuid(), email = EmailIn(body), roles = MedlemRoles }),
            (var method, "/api/identity/tokens") when method == HttpMethod.Post =>
                Json(HttpStatusCode.OK, new { accessToken = $"token-{EmailIn(body)}" }),
            (var method, "/api/membership/members") when method == HttpMethod.Post =>
                Json(HttpStatusCode.Created, new { memberId = Guid.NewGuid(), isActive = true }),
            (var method, var path) when method == HttpMethod.Delete && path.EndsWith("/reservations/mine", StringComparison.Ordinal) =>
                new HttpResponseMessage(HttpStatusCode.NotFound),
            (var method, var path) => throw new InvalidOperationException($"Unexpected request: {method} {path}"),
        });
        using var seed = new ApiSeed(BaseAddress, handler, new FakeTimeProvider(Now), TrainerPassword);
        SeededMember member = await seed.RegisterMemberAsync().ConfigureAwait(false);

        await Assert.ThatAsync(async () => await seed.CancelReservationQuietlyAsync(ScheduledClassSessionId).ConfigureAwait(false), Throws.Nothing).ConfigureAwait(false);

        RecordedRequest cleanup = handler.Requests[^1];
        Assert.Multiple(() =>
        {
            Assert.That(cleanup.Method, Is.EqualTo(HttpMethod.Delete));
            Assert.That(cleanup.Path, Is.EqualTo($"/api/booking/class-sessions/{ScheduledClassSessionId}/reservations/mine"));
            Assert.That(cleanup.Authorization, Is.EqualTo($"Bearer token-{member.Email}"));
        });
    }

    /// <summary>
    /// The class session a flow scheduled is cancelled over the API even when the flow failed, and one that is already
    /// cancelled is not an error: Booking answers 409 then.
    /// </summary>
    /// <returns>A task that completes when the request is proven.</returns>
    [Test]
    public async Task CancelClassSessionQuietly_AFailedRun_LogsTheTrainerInAgainAndCancelsItWithoutThrowing()
    {
        using var handler = new RecordingHandler((request, body) => (request.Method, PathOf(request)) switch
        {
            (var method, "/api/identity/tokens") when method == HttpMethod.Post =>
                Json(HttpStatusCode.OK, new { accessToken = "trainer-token" }),
            (var method, "/api/booking/class-sessions") when method == HttpMethod.Get =>
                Json(HttpStatusCode.OK, JsonDocument.Parse(Schedule).RootElement.Clone()),
            (var method, "/api/booking/class-sessions") when method == HttpMethod.Post =>
                ScheduledFrom(body),
            (var method, var path) when method == HttpMethod.Post && path.EndsWith("/cancellation", StringComparison.Ordinal) =>
                new HttpResponseMessage(HttpStatusCode.Conflict),
            (var method, var path) => throw new InvalidOperationException($"Unexpected request: {method} {path}"),
        });
        using var seed = new ApiSeed(BaseAddress, handler, new FakeTimeProvider(Now), TrainerPassword);
        SeededClassSession classSession = await seed.ScheduleClassSessionAsync().ConfigureAwait(false);

        await Assert.ThatAsync(async () => await seed.CancelClassSessionQuietlyAsync(classSession.Id).ConfigureAwait(false), Throws.Nothing).ConfigureAwait(false);

        RecordedRequest cleanup = handler.Requests[^1];
        Assert.Multiple(() =>
        {
            Assert.That(cleanup.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(cleanup.Path, Is.EqualTo($"/api/booking/class-sessions/{classSession.Id}/cancellation"));
            Assert.That(cleanup.Authorization, Is.EqualTo("Bearer trainer-token"), "only Træner or Admin may cancel a class session");
        });
    }

    /// <summary>
    /// The waitlist flow schedules a class session with one seat (#938), so member B's single reservation fills it and
    /// member A sees "Skriv på venteliste": the request asks Booking for the capacity the flow names.
    /// </summary>
    /// <returns>A task that completes when the request is proven.</returns>
    [Test]
    public async Task ScheduleClassSession_ACapacityOfOne_AsksBookingForOneSeat()
    {
        using var handler = new RecordingHandler((request, body) => (request.Method, PathOf(request)) switch
        {
            (var method, "/api/identity/tokens") when method == HttpMethod.Post =>
                Json(HttpStatusCode.OK, new { accessToken = "trainer-token" }),
            (var method, "/api/booking/class-sessions") when method == HttpMethod.Get =>
                Json(HttpStatusCode.OK, JsonDocument.Parse(Schedule).RootElement.Clone()),
            (var method, "/api/booking/class-sessions") when method == HttpMethod.Post =>
                ScheduledFrom(body),
            (var method, var path) => throw new InvalidOperationException($"Unexpected request: {method} {path}"),
        });
        using var seed = new ApiSeed(BaseAddress, handler, new FakeTimeProvider(Now), TrainerPassword);

        SeededClassSession classSession = await seed.ScheduleClassSessionAsync(capacity: 1).ConfigureAwait(false);

        RecordedRequest scheduled = handler.Requests[^1];
        using var request = JsonDocument.Parse(scheduled.Body);
        Assert.Multiple(() =>
        {
            Assert.That(scheduled.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(scheduled.Path, Is.EqualTo("/api/booking/class-sessions"));
            Assert.That(request.RootElement.GetProperty("capacity").GetInt32(), Is.EqualTo(1), "member B's one reservation fills the class session");
            Assert.That(classSession.Id, Is.EqualTo(ScheduledClassSessionId));
        });
    }

    /// <summary>
    /// The waitlist flow's member B reserves the class session's one seat over the API (#938) after member A's account
    /// exists: the reservation carries B's token, not the last member the helper registered.
    /// </summary>
    /// <returns>A task that completes when the request is proven.</returns>
    [Test]
    public async Task ReserveSeat_MemberBWasNotTheLastRegistered_ReservesWithMemberBsToken()
    {
        using var handler = new RecordingHandler((request, body) => (request.Method, PathOf(request)) switch
        {
            (var method, "/api/identity/accounts") when method == HttpMethod.Post =>
                Json(HttpStatusCode.Created, new { id = Guid.NewGuid(), email = EmailIn(body), roles = MedlemRoles }),
            (var method, "/api/identity/tokens") when method == HttpMethod.Post =>
                Json(HttpStatusCode.OK, new { accessToken = $"token-{EmailIn(body)}" }),
            (var method, "/api/membership/members") when method == HttpMethod.Post =>
                Json(HttpStatusCode.Created, new { memberId = Guid.NewGuid(), isActive = true }),
            (var method, var path) when method == HttpMethod.Post && path.EndsWith("/reservations", StringComparison.Ordinal) =>
                Json(HttpStatusCode.Created, new { id = Guid.NewGuid(), memberId = Guid.NewGuid() }),
            (var method, var path) => throw new InvalidOperationException($"Unexpected request: {method} {path}"),
        });
        using var seed = new ApiSeed(BaseAddress, handler, new FakeTimeProvider(Now), TrainerPassword);

        SeededMember memberB = await seed.RegisterMemberAsync().ConfigureAwait(false);
        await seed.RegisterMemberAsync().ConfigureAwait(false);
        await seed.ReserveSeatAsync(memberB, ScheduledClassSessionId).ConfigureAwait(false);

        RecordedRequest reservation = handler.Requests[^1];
        Assert.Multiple(() =>
        {
            Assert.That(reservation.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(reservation.Path, Is.EqualTo($"/api/booking/class-sessions/{ScheduledClassSessionId}/reservations"));
            Assert.That(reservation.Authorization, Is.EqualTo($"Bearer token-{memberB.Email}"), "the seat is member B's, not the last member the helper registered");
        });
    }

    private static HttpResponseMessage ScheduledFrom(string body)
    {
        using var request = JsonDocument.Parse(body);
        JsonElement element = request.RootElement;
        return Json(HttpStatusCode.Created, new
        {
            id = ScheduledClassSessionId,
            centerId = element.GetProperty("centerId").GetString(),
            centerName = "FitLife Center 1",
            classTypeId = element.GetProperty("classTypeId").GetString(),
            classTypeName = "Yoga",
            instructorName = element.GetProperty("instructorName").GetString(),
            startTime = element.GetProperty("startsAt").GetString(),
            durationMinutes = element.GetProperty("durationMinutes").GetInt32(),
            capacity = element.GetProperty("capacity").GetInt32(),
            freeSeats = element.GetProperty("capacity").GetInt32(),
            isCancelled = false,
        });
    }

    private static string EmailIn(string body)
    {
        using var request = JsonDocument.Parse(body);
        return request.RootElement.GetProperty("email").GetString() ?? "";
    }

    private static HttpResponseMessage Json<T>(HttpStatusCode status, T body)
    {
        return new HttpResponseMessage(status) { Content = JsonContent.Create(body) };
    }

    private static string PathOf(HttpRequestMessage request)
    {
        return request.RequestUri?.AbsolutePath ?? "";
    }

    private sealed record RecordedRequest(HttpMethod Method, string Path, string? Authorization, string Body, string? MockResponseName);

    private sealed class RecordingHandler(Func<HttpRequestMessage, string, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<RecordedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string body = "";
            if (request.Content is not null)
            {
                body = await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            }

            string? mockResponseName = null;
            if (request.Headers.TryGetValues("x-mock-response-name", out IEnumerable<string>? names))
            {
                mockResponseName = names.Single();
            }
            Requests.Add(new RecordedRequest(request.Method, PathOf(request), request.Headers.Authorization?.ToString(), body, mockResponseName));
            return answer(request, body);
        }
    }
}
