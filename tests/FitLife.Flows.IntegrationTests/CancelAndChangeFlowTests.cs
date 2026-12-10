extern alias booking;
extern alias notification;

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using booking::BookingService.Application;
using booking::BookingService.Domain;
using Microsoft.Extensions.DependencyInjection;
using notification::NotificationService.Models;
using notification::NotificationService.Repositories;

namespace FitLife.Flows.IntegrationTests;

/// <summary>
/// Booking → Notification (#242): a cancelled reservation, a cancelled class session and a changed start in Booking make
/// Notification store the members' notifications, over the real RabbitMQ. Each event is done when its flow passes
/// (<c>contracts/events/README.md</c>).
/// </summary>
public sealed class CancelAndChangeFlowTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    // Whole minutes: the notification text shows the start to the minute
    private static readonly DateTimeOffset Start = new(DateTimeOffset.UtcNow.Date.AddDays(2).AddHours(17), TimeSpan.Zero);

    [Test]
    public async Task DeleteReservation_InBooking_MakesNotificationStoreTheMembersNotification()
    {
        // Arrange
        using var notifications = new NotificationHost();
        await notifications.StartConsumingAsync(Timeout).ConfigureAwait(false);
        using var bookings = new BookingHost();
        ClassSession classSession = NewClassSession();
        classSession.Reserve(bookings.MemberId, TimeProvider.System);
        Guid reservationId = classSession.Reservations.Single().Id;
        await StoreAsync(bookings, classSession).ConfigureAwait(false);
        using HttpClient member = ClientWith(bookings, FlowTokens.Medlem(Guid.NewGuid()));

        // Act
        using HttpResponseMessage response = await member.DeleteAsync(new Uri($"/class-sessions/{classSession.Id}/reservations/mine", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Notification received = await NotificationForAsync(notifications, bookings.MemberId).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(received.Id, Is.EqualTo($"reservation-cancelled:{reservationId}"));
            Assert.That(received.Text, Does.Contain(Shown(Start)));
        });
    }

    [Test]
    public async Task PostCancellation_InBooking_MakesNotificationStoreANotificationForEveryMember()
    {
        // Arrange: one member has the only seat, another waits
        using var notifications = new NotificationHost();
        await notifications.StartConsumingAsync(Timeout).ConfigureAwait(false);
        using var bookings = new BookingHost();
        ClassSession classSession = NewClassSession();
        var reservedMemberId = Guid.NewGuid();
        var waitingMemberId = Guid.NewGuid();
        classSession.Reserve(reservedMemberId, TimeProvider.System);
        classSession.JoinWaitlist(waitingMemberId, TimeProvider.System);
        await StoreAsync(bookings, classSession).ConfigureAwait(false);
        using HttpClient instructor = ClientWith(bookings, FlowTokens.Traener(Guid.NewGuid()));

        // Act
        using HttpResponseMessage response = await instructor.PostAsync(new Uri($"/class-sessions/{classSession.Id}/cancellation", UriKind.Relative), content: null).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Notification reserved = await NotificationForAsync(notifications, reservedMemberId).ConfigureAwait(false);
        Notification waiting = await NotificationForAsync(notifications, waitingMemberId).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(reserved.Id, Is.EqualTo($"class-session-cancelled:{classSession.Id}:{reservedMemberId}"));
            Assert.That(waiting.Id, Is.EqualTo($"class-session-cancelled:{classSession.Id}:{waitingMemberId}"));
            Assert.That(reserved.Text, Does.Contain(Shown(Start)));
        });
    }

    [Test]
    public async Task PutStart_InBooking_MakesNotificationTellTheReservedMemberTheNewStart()
    {
        // Arrange
        using var notifications = new NotificationHost();
        await notifications.StartConsumingAsync(Timeout).ConfigureAwait(false);
        using var bookings = new BookingHost();
        ClassSession classSession = NewClassSession();
        var memberId = Guid.NewGuid();
        classSession.Reserve(memberId, TimeProvider.System);
        await StoreAsync(bookings, classSession).ConfigureAwait(false);
        using HttpClient instructor = ClientWith(bookings, FlowTokens.Traener(Guid.NewGuid()));
        DateTimeOffset newStart = Start.AddDays(1);

        // Act
        using HttpResponseMessage response = await instructor.PutAsJsonAsync(new Uri($"/class-sessions/{classSession.Id}/start", UriKind.Relative), new { startsAt = newStart }).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Notification received = await NotificationForAsync(notifications, memberId).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(received.Id, Is.EqualTo($"class-session-changed:{classSession.Id}:{newStart.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)}:{memberId}"));
            Assert.That(received.Text, Does.Contain(Shown(newStart)));
        });
    }

    private static ClassSession NewClassSession()
    {
        return new ClassSession(
            Guid.NewGuid(), new Capacity(1), Start, new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
    }

    private static string Shown(DateTimeOffset start)
    {
        // Notification writes a start in Danish time, whatever offset the event carries (#1065)
        DateTimeOffset danish = TimeZoneInfo.ConvertTime(start, TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen"));
        return danish.ToString("dd.MM.yyyy 'kl.' HH:mm", CultureInfo.InvariantCulture);
    }

    private static async Task StoreAsync(BookingHost bookings, ClassSession classSession)
    {
        using IServiceScope scope = bookings.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IClassSessionRepository>().AddAsync(classSession, CancellationToken.None).ConfigureAwait(false);
    }

    private static HttpClient ClientWith(BookingHost bookings, string token)
    {
        HttpClient client = bookings.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    // Notification logs the line once the notification is stored
    private static async Task<Notification> NotificationForAsync(NotificationHost notifications, Guid memberId)
    {
        await notifications.Logs.WaitForAsync($"Notification to member {memberId}:", Timeout).ConfigureAwait(false);
        using IServiceScope scope = notifications.Services.CreateScope();
        IReadOnlyList<Notification> stored = await scope.ServiceProvider.GetRequiredService<INotificationRepository>()
            .ListForMemberAsync(memberId.ToString(), CancellationToken.None).ConfigureAwait(false);
        return stored.Single();
    }
}
