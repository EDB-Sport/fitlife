using System.Net;
using BookingService.Application;
using BookingService.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using ReservationMadeEvent = FitLife.Messaging.Events.ReservationMade;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>
/// A RabbitMQ outage loses no event (#980): the reservation and its <c>ReservationMade</c> are stored together, and the job
/// publishes it once RabbitMQ takes it again, once.
/// </summary>
public sealed class RabbitMqOutageApiTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task PostReservation_WhileThePublisherFails_IsPublishedOnceWhenItSucceedsAgain()
    {
        // Arrange: RabbitMQ is down while the member reserves, and through one run of the job
        using var factory = new BookingApiFactory(MongoDbContainerSetUp.ConnectionString, $"booking-{Guid.NewGuid():N}", new FakeTimeProvider(Now));
        var memberId = Guid.NewGuid();
        factory.Membership.Answer = MemberLookup.Found(memberId, isActive: true);
        var classSession = new ClassSession(
            Guid.NewGuid(), new Capacity(1), Now.AddDays(1), new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        await factory.AddAsync(classSession).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();
        factory.Events.Failure = new InvalidOperationException("RabbitMQ is down.");
        using HttpResponseMessage response = await client.PostAsync(new Uri($"/class-sessions/{classSession.Id}/reservations", UriKind.Relative), content: null).ConfigureAwait(false);
        await factory.PublishPendingEventsAsync().ConfigureAwait(false);

        // Act: RabbitMQ is back; a second run finds nothing left to publish
        factory.Events.Failure = null;
        await factory.PublishPendingEventsAsync().ConfigureAwait(false);
        await factory.PublishPendingEventsAsync().ConfigureAwait(false);

        // Assert
        using IServiceScope scope = factory.Services.CreateScope();
        ClassSession? stored = await scope.ServiceProvider.GetRequiredService<IClassSessionRepository>().GetByIdAsync(classSession.Id, CancellationToken.None).ConfigureAwait(false);
        Guid reservationId = stored?.Reservations.Single().Id ?? Guid.Empty;
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(
                factory.Events.Published,
                Is.EqualTo(new object[] { new ReservationMadeEvent(reservationId.ToString(), classSession.Id.ToString(), memberId.ToString(), classSession.StartTime) }));
        });
    }
}
