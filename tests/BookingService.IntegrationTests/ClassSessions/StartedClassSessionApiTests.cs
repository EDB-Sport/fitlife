using System.Net;
using System.Net.Http.Json;
using BookingService.Api;
using BookingService.Application;
using BookingService.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>Reserving a seat (#312) and cancelling a reservation (#539) on a class session that has started answer 409.</summary>
public sealed class StartedClassSessionApiTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task PostReservation_AfterTheClassSessionHasStarted_Returns409ProblemDetails()
    {
        // Arrange
        var clock = new FakeTimeProvider(Now);
        using var factory = new BookingApiFactory(MongoDbContainerSetUp.ConnectionString, $"booking-{Guid.NewGuid():N}", clock);
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(1), Now.AddMinutes(-5), new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        await factory.AddAsync(classSession).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.PostAsync(new Uri($"/class-sessions/{classSession.Id}/reservations", UriKind.Relative), content: null).ConfigureAwait(false);

        // Assert
        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>().ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(problem?.Title, Is.EqualTo("The class session has started."));
        });
    }

    [Test]
    public async Task DeleteMyReservation_AfterTheClassSessionHasStarted_Returns409WithCodeAndSavesNothing()
    {
        // Arrange: reserved before the start, cancelled at the start
        var clock = new FakeTimeProvider(Now);
        using var factory = new BookingApiFactory(MongoDbContainerSetUp.ConnectionString, $"booking-{Guid.NewGuid():N}", clock);
        var memberId = Guid.NewGuid();
        factory.Membership.Answer = MemberLookup.Found(memberId, isActive: true);
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(1), Now.AddHours(1), new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        classSession.Reserve(memberId, clock);
        await factory.AddAsync(classSession).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();
        clock.SetUtcNow(classSession.StartTime);

        // Act
        using HttpResponseMessage response = await client.DeleteAsync(new Uri($"/class-sessions/{classSession.Id}/reservations/mine", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>().ConfigureAwait(false);
        using IServiceScope scope = factory.Services.CreateScope();
        ClassSession? stored = await scope.ServiceProvider.GetRequiredService<IClassSessionRepository>().GetByIdAsync(classSession.Id, CancellationToken.None).ConfigureAwait(false);
        await factory.PublishPendingEventsAsync().ConfigureAwait(false); // anything saved would be published now (#980)
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(problem?.Extensions["code"]?.ToString(), Is.EqualTo("ClassSessionStarted"));
            Assert.That(stored?.Reservations.Select(reservation => reservation.MemberId), Is.EqualTo(new[] { memberId }));
            Assert.That(stored?.Version, Is.EqualTo(classSession.Version), "nothing was saved");
            Assert.That(factory.Events.Published, Is.Empty);
        });
    }
}
