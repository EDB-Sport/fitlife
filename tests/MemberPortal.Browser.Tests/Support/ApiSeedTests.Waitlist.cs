using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Time.Testing;

namespace MemberPortal.Browser.Tests.Support;

/// <summary>
/// The waitlist flow's set-up (#938): the class session is scheduled with one seat and member B reserves it over the API,
/// so the browser only does member A's waitlist step. Split from <c>ApiSeedTests.cs</c> to keep each file under the
/// analyzer's line limit.
/// </summary>
public sealed partial class ApiSeedTests
{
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
}
