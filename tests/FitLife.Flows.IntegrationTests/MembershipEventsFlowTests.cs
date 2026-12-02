extern alias booking;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using booking::BookingService.Application;
using booking::BookingService.Domain;
using FitLife.Contracts.Testing;
using FitLife.Messaging.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using ReservationCancelled = FitLife.Messaging.Events.ReservationCancelled;

namespace FitLife.Flows.IntegrationTests;

/// <summary>
/// Membership → Booking (#700): a paused or cancelled membership in Membership frees the member's seats in Booking, over the
/// real RabbitMQ. The message Membership publishes is checked against its schema in <c>contracts/events/</c>.
/// </summary>
public sealed class MembershipEventsFlowTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    [Test]
    public async Task MembershipPaused_FromMembership_FreesTheMembersSeatInBooking()
    {
        // Arrange: a member joins in Membership and has a seat in Booking inside the coming pause period
        using var memberships = new MembershipHost();
        await memberships.CreateDatabaseUserAsync().ConfigureAwait(false);
        using HttpClient member = MemberOf(memberships);
        Guid memberId = await JoinAsync(member).ConfigureAwait(false);
        using var bookings = new BookingHost();
        await bookings.StartConsumingMembershipEventsAsync(Timeout).ConfigureAwait(false);
        DateOnly day = DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime).AddDays(2);
        Guid classSessionId = await StoreReservedAsync(bookings, memberId, day).ConfigureAwait(false);
        EventSpy published = await EventSpy.ListenAsync(MembershipPaused.RoutingKey).ConfigureAwait(false);
        await using ConfiguredAsyncDisposable disposesPublished = published.ConfigureAwait(false);
        EventSpy freed = await EventSpy.ListenAsync(ReservationCancelled.RoutingKey).ConfigureAwait(false);
        await using ConfiguredAsyncDisposable disposesFreed = freed.ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await member.PutAsJsonAsync(new Uri("/members/me/pause", UriKind.Relative), new { from = day, to = day.AddDays(7) }).ConfigureAwait(false);

        // Assert: Booking publishes ReservationCancelled once the freed seat is saved
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        string message = await published.FirstAsync(Timeout).ConfigureAwait(false);
        Assert.That(EventSchemas.Validate(MembershipPaused.RoutingKey, message), Is.Empty);
        await freed.FirstAsync(Timeout).ConfigureAwait(false);
        Assert.That(await ReservedMemberIdsAsync(bookings, classSessionId).ConfigureAwait(false), Is.Empty);
    }

    [Test]
    public async Task MembershipCancelled_FromMembership_FreesOnlyTheSeatAfterTheLastTrainingDay()
    {
        // Arrange: the last training day is Membership's own rule, so the test asks a first member what it is today
        using var memberships = new MembershipHost();
        await memberships.CreateDatabaseUserAsync().ConfigureAwait(false);
        using HttpClient first = MemberOf(memberships);
        await JoinAsync(first).ConfigureAwait(false);
        DateOnly lastTrainingDay = await CancelAsync(first).ConfigureAwait(false);
        using HttpClient member = MemberOf(memberships);
        Guid memberId = await JoinAsync(member).ConfigureAwait(false);
        using var bookings = new BookingHost();
        await bookings.StartConsumingMembershipEventsAsync(Timeout).ConfigureAwait(false);
        Guid keptId = await StoreReservedAsync(bookings, memberId, lastTrainingDay).ConfigureAwait(false);
        Guid freedId = await StoreReservedAsync(bookings, memberId, lastTrainingDay.AddDays(1)).ConfigureAwait(false);
        EventSpy published = await EventSpy.ListenAsync(MembershipCancelled.RoutingKey).ConfigureAwait(false);
        await using ConfiguredAsyncDisposable disposesPublished = published.ConfigureAwait(false);
        EventSpy freed = await EventSpy.ListenAsync(ReservationCancelled.RoutingKey).ConfigureAwait(false);
        await using ConfiguredAsyncDisposable disposesFreed = freed.ConfigureAwait(false);

        // Act
        await CancelAsync(member).ConfigureAwait(false);

        // Assert: Booking keeps the last training day and frees the seats after it once it has passed (#913), so the clock moves on
        string message = await published.FirstAsync(Timeout).ConfigureAwait(false);
        Assert.That(EventSchemas.Validate(MembershipCancelled.RoutingKey, message), Is.Empty);
        await EndTheMembershipAsync(bookings, memberId, lastTrainingDay).ConfigureAwait(false);
        await freed.FirstAsync(Timeout).ConfigureAwait(false);
        IReadOnlyList<Guid> onTheLastTrainingDay = await ReservedMemberIdsAsync(bookings, keptId).ConfigureAwait(false);
        IReadOnlyList<Guid> theDayAfter = await ReservedMemberIdsAsync(bookings, freedId).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(onTheLastTrainingDay, Is.EqualTo([memberId]));
            Assert.That(theDayAfter, Is.Empty);
        });
    }

    private static HttpClient MemberOf(MembershipHost memberships)
    {
        HttpClient client = memberships.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", FlowTokens.Medlem(Guid.NewGuid()));
        return client;
    }

    private static async Task<Guid> JoinAsync(HttpClient member)
    {
        using HttpResponseMessage response = await member.PostAsync(new Uri("/members", UriKind.Relative), content: null).ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        return body.GetProperty("memberId").GetGuid();
    }

    private static async Task<DateOnly> CancelAsync(HttpClient member)
    {
        using HttpResponseMessage response = await member.PostAsync(new Uri("/members/me/cancellation", UriKind.Relative), content: null).ConfigureAwait(false);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);
        return body.GetProperty("lastTrainingDay").Deserialize<DateOnly>();
    }

    private static async Task<Guid> StoreReservedAsync(BookingHost bookings, Guid memberId, DateOnly day)
    {
        var start = new DateTimeOffset(day.ToDateTime(new TimeOnly(17, 0)), TimeSpan.Zero);
        var classSession = new ClassSession(
            Guid.NewGuid(), new Capacity(1), start, new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        // The day before: a seat after the last training day is further ahead than a member can reserve today
        Assert.That(classSession.Reserve(memberId, new FakeTimeProvider(start.AddDays(-1))), Is.EqualTo(ReservationResult.Made));
        using IServiceScope scope = bookings.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IClassSessionRepository>().AddAsync(classSession, CancellationToken.None).ConfigureAwait(false);
        return classSession.Id;
    }

    /// <summary>Runs Booking's hourly job's handler once the event is stored, with a clock on the day after the last training day.</summary>
    private static async Task EndTheMembershipAsync(BookingHost bookings, Guid memberId, DateOnly lastTrainingDay)
    {
        await bookings.CancelledMembershipStoredAsync(memberId).WaitAsync(Timeout).ConfigureAwait(false);
        var clock = new FakeTimeProvider(new DateTimeOffset(lastTrainingDay.AddDays(1).ToDateTime(new TimeOnly(8, 0)), TimeSpan.Zero));
        using IServiceScope scope = bookings.Services.CreateScope();
        var handler = new EndCancelledMembershipsHandler(
            scope.ServiceProvider.GetRequiredService<ICancelledMembershipRepository>(),
            scope.ServiceProvider.GetRequiredService<IClassSessionRepository>(),
            clock);
        await handler.HandleAsync(CancellationToken.None).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<Guid>> ReservedMemberIdsAsync(BookingHost bookings, Guid classSessionId)
    {
        using IServiceScope scope = bookings.Services.CreateScope();
        ClassSession stored = await scope.ServiceProvider.GetRequiredService<IClassSessionRepository>().GetByIdAsync(classSessionId, CancellationToken.None).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Found no class session {classSessionId}.");
        return [.. stored.Reservations.Select(reservation => reservation.MemberId)];
    }
}
