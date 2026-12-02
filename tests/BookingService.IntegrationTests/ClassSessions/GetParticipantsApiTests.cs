using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BookingService.Api;
using BookingService.Domain;
using FitLife.Authentication;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>A Træner or an Admin sees who is on a class session with <c>GET /class-sessions/{id}/participants</c> (#1024).</summary>
public sealed class GetParticipantsApiTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Reserved = Guid.NewGuid();
    private static readonly Guid Waiting = Guid.NewGuid();

    [TestCase(FitLifeRoles.Traener)]
    [TestCase(FitLifeRoles.Admin)]
    public async Task GetParticipants_AsStaff_ReturnsTheReservationsAndTheWaitlist(string role)
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory).ConfigureAwait(false);
        using HttpClient client = ClientWithRole(factory, role);

        // Act
        using HttpResponseMessage response = await client.GetAsync(ParticipantsOf(classSession.Id)).ConfigureAwait(false);

        // Assert
        ParticipantsResponse? body = await response.Content.ReadFromJsonAsync<ParticipantsResponse>().ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(body?.Reservations, Is.EqualTo(new[] { new ParticipantReservationResponse(Reserved) }));
            Assert.That(body?.WaitlistEntries, Is.EqualTo(new[] { new ParticipantWaitlistEntryResponse(Waiting, 1) }));
        });
    }

    [Test]
    public async Task GetParticipants_WithOnlyTheRoleMedlem_ReturnsForbidden()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory).ConfigureAwait(false);
        using HttpClient client = ClientWithRole(factory, FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage response = await client.GetAsync(ParticipantsOf(classSession.Id)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task GetParticipants_OfAnUnknownClassSession_Returns404ClassSessionNotFound()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        using HttpClient client = ClientWithRole(factory, FitLifeRoles.Traener);

        // Act
        using HttpResponseMessage response = await client.GetAsync(ParticipantsOf(Guid.NewGuid())).ConfigureAwait(false);

        // Assert
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(problem.RootElement.GetProperty("code").GetString(), Is.EqualTo("ClassSessionNotFound"));
        });
    }

    private static Uri ParticipantsOf(Guid classSessionId)
    {
        return new Uri($"/class-sessions/{classSessionId}/participants", UriKind.Relative);
    }

    // One seat, taken by one member, with another on the waitlist
    private static async Task<ClassSession> StoredAsync(BookingApiFactory factory)
    {
        var classSession = new ClassSession(
            Guid.NewGuid(), new Capacity(1), Now.AddDays(1), new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        classSession.Reserve(Reserved, new FakeTimeProvider(Now));
        classSession.JoinWaitlist(Waiting, new FakeTimeProvider(Now));
        await factory.AddAsync(classSession).ConfigureAwait(false);
        return classSession;
    }

    private static HttpClient ClientWithRole(BookingApiFactory factory, string role)
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(Guid.NewGuid(), role));
        return client;
    }

    private static BookingApiFactory Factory()
    {
        return new BookingApiFactory(MongoDbContainerSetUp.ConnectionString, $"booking-{Guid.NewGuid():N}", new FakeTimeProvider(Now));
    }
}
