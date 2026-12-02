extern alias booking;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using booking::BookingService.Application;
using booking::BookingService.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace FitLife.Flows.IntegrationTests;

/// <summary>The steps the flow tests of Membership's events share: a member in Membership, and class sessions in Booking.</summary>
internal static class MemberSteps
{
    /// <summary>A client for a new account, with a token as Identity signs it.</summary>
    /// <param name="memberships">The Membership host.</param>
    /// <returns>The client.</returns>
    public static HttpClient MemberOf(MembershipHost memberships)
    {
        HttpClient client = memberships.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", FlowTokens.Medlem(Guid.NewGuid()));
        return client;
    }

    /// <summary>Joins the account: the real request, so Membership publishes what it publishes when a member joins.</summary>
    /// <param name="member">The account's client.</param>
    /// <returns>The new member's id.</returns>
    public static async Task<Guid> JoinAsync(HttpClient member)
    {
        using HttpResponseMessage response = await member.PostAsync(new Uri("/members", UriKind.Relative), content: null).ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        return body.GetProperty("memberId").GetGuid();
    }

    /// <summary>Stores a class session of one seat on the day, reserved by the member, with others on its waitlist in order.</summary>
    /// <param name="bookings">The Booking host.</param>
    /// <param name="memberId">The member who has the seat.</param>
    /// <param name="day">The day of the class session.</param>
    /// <param name="waiting">The members on the waitlist, first first; none by default.</param>
    /// <returns>The class session's id.</returns>
    public static async Task<Guid> StoreReservedAsync(BookingHost bookings, Guid memberId, DateOnly day, IReadOnlyList<Guid>? waiting = null)
    {
        var start = new DateTimeOffset(day.ToDateTime(new TimeOnly(17, 0)), TimeSpan.Zero);
        var classSession = new ClassSession(
            Guid.NewGuid(), new Capacity(1), start, new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        // The day before: a seat after the last training day is further ahead than a member can reserve today
        var clock = new FakeTimeProvider(start.AddDays(-1));
        Assert.That(classSession.Reserve(memberId, clock), Is.EqualTo(ReservationResult.Made));
        foreach (Guid waitingId in waiting ?? [])
        {
            Assert.That(classSession.JoinWaitlist(waitingId, clock), Is.EqualTo(WaitlistResult.Joined));
        }

        using IServiceScope scope = bookings.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IClassSessionRepository>().AddAsync(classSession, CancellationToken.None).ConfigureAwait(false);
        return classSession.Id;
    }

    /// <summary>The members who have a seat on the stored class session.</summary>
    /// <param name="bookings">The Booking host.</param>
    /// <param name="classSessionId">The class session.</param>
    /// <returns>Their ids, in the order of the seats.</returns>
    public static async Task<IReadOnlyList<Guid>> ReservedMemberIdsAsync(BookingHost bookings, Guid classSessionId)
    {
        using IServiceScope scope = bookings.Services.CreateScope();
        ClassSession stored = await scope.ServiceProvider.GetRequiredService<IClassSessionRepository>().GetByIdAsync(classSessionId, CancellationToken.None).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Found no class session {classSessionId}.");
        return [.. stored.Reservations.Select(reservation => reservation.MemberId)];
    }
}
