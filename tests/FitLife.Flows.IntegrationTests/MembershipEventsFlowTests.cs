extern alias booking;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using booking::BookingService.Application;
using booking::BookingService.Domain;
using FitLife.Contracts.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FitLife.Flows.IntegrationTests;

/// <summary>
/// Membership → Booking (#700): the event Membership really publishes reaches Booking over RabbitMQ and frees the member's seat
/// (#243), so a mapping that drifts between the two is seen.
/// </summary>
public sealed class MembershipEventsFlowTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    [Test]
    public async Task MembershipPaused_FromMembership_FreesTheMembersSeatInBooking()
    {
        // Arrange: Booking consumes, the test listens to both events, and a member of Membership has a seat in Booking
        using var bookings = new BookingHost();
        await bookings.StartConsumingAsync(Timeout).ConfigureAwait(false);
        EventSpy paused = await EventSpy.ListenAsync("membership-paused").ConfigureAwait(false);
        await using ConfiguredAsyncDisposable pausedListening = paused.ConfigureAwait(false);
        EventSpy cancelled = await EventSpy.ListenAsync("reservation-cancelled").ConfigureAwait(false);
        await using ConfiguredAsyncDisposable cancelledListening = cancelled.ConfigureAwait(false);
        using var memberships = new MembershipHost();
        using HttpClient member = memberships.CreateClient();
        member.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", FlowTokens.Medlem(Guid.NewGuid()));
        using HttpResponseMessage joined = await member.PostAsync(new Uri("/members", UriKind.Relative), content: null).ConfigureAwait(false);
        using var joinedBody = JsonDocument.Parse(await joined.Content.ReadAsStringAsync().ConfigureAwait(false));
        Guid memberId = joinedBody.RootElement.GetProperty("memberId").GetGuid();
        var today = DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime);
        ClassSession classSession = await StoredWithASeatForAsync(bookings, memberId, today.AddDays(3)).ConfigureAwait(false);

        // Act
        using HttpResponseMessage pause = await member.PutAsJsonAsync(new Uri("/members/me/pause", UriKind.Relative), new { from = today.AddDays(2), to = today.AddDays(5) }).ConfigureAwait(false);

        // Assert: Booking publishes ReservationCancelled after the save, so the stored class session is read after it
        string pausedMessage = await paused.FirstAsync(Timeout).ConfigureAwait(false);
        await cancelled.FirstAsync(Timeout).ConfigureAwait(false);
        ClassSession? stored = await StoredAsync(bookings, classSession.Id).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(pause.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(EventSchemas.Validate("membership-paused", pausedMessage), Is.Empty, "Membership's message no longer fits its schema");
            Assert.That(stored?.Reservations, Is.Empty);
        });
    }

    private static async Task<ClassSession> StoredWithASeatForAsync(BookingHost bookings, Guid memberId, DateOnly day)
    {
        var start = new DateTimeOffset(day.ToDateTime(new TimeOnly(17, 0)), TimeSpan.Zero);
        var classSession = new ClassSession(
            Guid.NewGuid(), new Capacity(5), start, new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        classSession.Reserve(memberId, TimeProvider.System);
        using IServiceScope scope = bookings.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IClassSessionRepository>().AddAsync(classSession, CancellationToken.None).ConfigureAwait(false);
        return classSession;
    }

    private static async Task<ClassSession?> StoredAsync(BookingHost bookings, Guid classSessionId)
    {
        using IServiceScope scope = bookings.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IClassSessionRepository>().GetByIdAsync(classSessionId, CancellationToken.None).ConfigureAwait(false);
    }
}
