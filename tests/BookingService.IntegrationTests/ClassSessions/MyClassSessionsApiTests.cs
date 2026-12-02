using System.Net;
using System.Net.Http.Json;
using BookingService.Api;
using BookingService.Domain;
using FitLife.Authentication;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>A Træner sees their own upcoming class sessions, and who is on them, with <c>GET /class-sessions/mine</c> (#1143).</summary>
public sealed class MyClassSessionsApiTests
{
    private static readonly Uri Mine = new("/class-sessions/mine", UriKind.Relative);

    [Test]
    public async Task GetMine_ReturnsOnlyTheTraenersUpcoming_WithWhoIsOnThem()
    {
        // Arrange: the Træner's two, one started, one cancelled, another Træner's, and nobody's
        using BookingApiFactory factory = InstructorTestData.Factory();
        var traener = Guid.NewGuid();
        var member = Guid.NewGuid();
        ClassSession later = await InstructorTestData.StoredAsync(factory, traener, InstructorTestData.Start.AddDays(1)).ConfigureAwait(false);
        ClassSession first = LedBy(traener, InstructorTestData.Start);
        first.Reserve(member, new FakeTimeProvider(InstructorTestData.Now));
        await factory.AddAsync(first).ConfigureAwait(false);
        ClassSession cancelled = LedBy(traener, InstructorTestData.Start.AddDays(2));
        cancelled.Cancel(new FakeTimeProvider(InstructorTestData.Now));
        await factory.AddAsync(cancelled).ConfigureAwait(false);
        await InstructorTestData.StoredAsync(factory, traener, InstructorTestData.Now.AddMinutes(-5)).ConfigureAwait(false);
        await InstructorTestData.StoredAsync(factory, Guid.NewGuid(), InstructorTestData.Start).ConfigureAwait(false);
        await InstructorTestData.StoredAsync(factory, instructorAccountId: null, InstructorTestData.Start).ConfigureAwait(false);
        using HttpClient client = InstructorTestData.ClientOf(factory, traener);

        // Act
        MyClassSessionResponse[]? mine = await client.GetFromJsonAsync<MyClassSessionResponse[]>(Mine).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(mine?.Select(session => session.ClassSession.Id), Is.EqualTo(new[] { first.Id, later.Id }));
            Assert.That(mine?[0].Participants.Reservations, Is.EqualTo(new[] { new ParticipantReservationResponse(member) }));
            Assert.That(mine?[1].Participants.Reservations, Is.Empty);
        });
    }

    [Test]
    public async Task GetMine_WithOnlyTheRoleMedlem_ReturnsForbidden()
    {
        // Arrange
        using BookingApiFactory factory = InstructorTestData.Factory();
        using HttpClient client = InstructorTestData.ClientOf(factory, Guid.NewGuid(), FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage response = await client.GetAsync(Mine).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    private static ClassSession LedBy(Guid traener, DateTimeOffset start)
    {
        var details = new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette", traener.ToString()), TimeSpan.FromMinutes(60));
        return new ClassSession(Guid.NewGuid(), new Capacity(2), start, details);
    }
}
