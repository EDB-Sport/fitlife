using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BookingService.Api;
using BookingService.Application;
using BookingService.Domain;
using FitLife.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>A Træner or an Admin changes a class session's capacity with <c>PUT /class-sessions/{id}/capacity</c> (#1029).</summary>
public sealed class ChangeClassSessionCapacityApiTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly Uri ClassSessions = new("/class-sessions", UriKind.Relative);

    [Test]
    public async Task PutCapacity_WithTheRoleTraener_ReturnsNoContentAndTheScheduleShowsTheNewCapacity()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory).ConfigureAwait(false);
        using HttpClient client = ClientWithRole(factory, FitLifeRoles.Traener);

        // Act
        using HttpResponseMessage response = await client.PutAsJsonAsync(CapacityOf(classSession.Id), new ChangeCapacityRequest(5)).ConfigureAwait(false);

        // Assert
        List<ClassSessionResponse>? schedule = await client.GetFromJsonAsync<List<ClassSessionResponse>>(ClassSessions).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That((schedule?.Single().Capacity, schedule?.Single().FreeSeats), Is.EqualTo((5, 4)));
        });
    }

    [Test]
    public async Task PutCapacity_RaisedOnAFullClassSession_GivesTheNewSeatToTheWaitlistAndSavesReservationMade()
    {
        // Arrange: full, one member on the waitlist
        using BookingApiFactory factory = Factory();
        var waitingMemberId = Guid.NewGuid();
        ClassSession classSession = await StoredAsync(factory, waitingMemberId).ConfigureAwait(false);
        using HttpClient client = ClientWithRole(factory, FitLifeRoles.Admin);

        // Act
        using HttpResponseMessage response = await client.PutAsJsonAsync(CapacityOf(classSession.Id), new ChangeCapacityRequest(3)).ConfigureAwait(false);

        // Assert
        ClassSession? stored = await ReadAsync(factory, classSession.Id).ConfigureAwait(false);
        IReadOnlyList<PendingEvent> pending = await PendingAsync(factory).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(stored?.Capacity, Is.EqualTo(new Capacity(3)));
            Assert.That(stored?.Reservations[^1].MemberId, Is.EqualTo(waitingMemberId));
            Assert.That(stored?.Waitlist, Is.Empty);
            Assert.That(pending.Select(pendingEvent => pendingEvent.RoutingKey), Is.EqualTo(new[] { FitLife.Messaging.Events.ReservationMade.RoutingKey }));
        });
    }

    [Test]
    public async Task PutCapacity_UnderTheReservations_ReturnsConflictAndSavesNothing()
    {
        // Arrange: two reservations
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory, Guid.NewGuid()).ConfigureAwait(false);
        using HttpClient client = ClientWithRole(factory, FitLifeRoles.Traener);

        // Act
        using HttpResponseMessage response = await client.PutAsJsonAsync(CapacityOf(classSession.Id), new ChangeCapacityRequest(1)).ConfigureAwait(false);

        // Assert
        (HttpStatusCode Status, string? Code) problem = await StatusAndCodeAsync(response).ConfigureAwait(false);
        ClassSession? stored = await ReadAsync(factory, classSession.Id).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(problem, Is.EqualTo((HttpStatusCode.Conflict, "CapacityUnderReservations")));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(stored?.Capacity, Is.EqualTo(new Capacity(2)));
        });
    }

    [Test]
    public async Task PutCapacity_ToZero_ReturnsConflict()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory).ConfigureAwait(false);
        using HttpClient client = ClientWithRole(factory, FitLifeRoles.Traener);

        // Act
        using HttpResponseMessage response = await client.PutAsJsonAsync(CapacityOf(classSession.Id), new ChangeCapacityRequest(0)).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.Conflict, "CapacityUnderOne")));
    }

    [Test]
    public async Task PutCapacity_OverTheLimit_ReturnsBadRequestAndSavesNothing()
    {
        // Arrange (#1206): a class session has at most 200 seats
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory).ConfigureAwait(false);
        using HttpClient client = ClientWithRole(factory, FitLifeRoles.Traener);

        // Act
        using HttpResponseMessage response = await client.PutAsJsonAsync(CapacityOf(classSession.Id), new ChangeCapacityRequest(201)).ConfigureAwait(false);

        // Assert
        (HttpStatusCode Status, string? Code) problem = await StatusAndCodeAsync(response).ConfigureAwait(false);
        ClassSession? stored = await ReadAsync(factory, classSession.Id).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(problem, Is.EqualTo((HttpStatusCode.BadRequest, "CapacityOverLimit")));
            Assert.That(stored?.Capacity, Is.EqualTo(new Capacity(2)));
        });
    }

    [Test]
    public async Task PutCapacity_OnACancelledClassSession_ReturnsConflict()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory).ConfigureAwait(false);
        using HttpClient client = ClientWithRole(factory, FitLifeRoles.Traener);
        using HttpResponseMessage cancellation = await client.PostAsync(new Uri($"/class-sessions/{classSession.Id}/cancellation", UriKind.Relative), content: null).ConfigureAwait(false);

        // Act
        using HttpResponseMessage response = await client.PutAsJsonAsync(CapacityOf(classSession.Id), new ChangeCapacityRequest(5)).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.Conflict, "ClassSessionCancelled")));
    }

    [Test]
    public async Task PutCapacity_AfterTheClassSessionHasStarted_ReturnsConflict()
    {
        // Arrange: started five minutes ago
        using BookingApiFactory factory = Factory();
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(2), Now.AddMinutes(-5), Details());
        await factory.AddAsync(classSession).ConfigureAwait(false);
        using HttpClient client = ClientWithRole(factory, FitLifeRoles.Traener);

        // Act
        using HttpResponseMessage response = await client.PutAsJsonAsync(CapacityOf(classSession.Id), new ChangeCapacityRequest(5)).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.Conflict, "ClassSessionStarted")));
    }

    [Test]
    public async Task PutCapacity_OfAnUnknownClassSession_ReturnsNotFound()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        using HttpClient client = ClientWithRole(factory, FitLifeRoles.Traener);

        // Act
        using HttpResponseMessage response = await client.PutAsJsonAsync(CapacityOf(Guid.NewGuid()), new ChangeCapacityRequest(5)).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.NotFound, "ClassSessionNotFound")));
    }

    [Test]
    public async Task PutCapacity_WithoutAToken_ReturnsUnauthorized()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = null;

        // Act
        using HttpResponseMessage response = await client.PutAsJsonAsync(CapacityOf(classSession.Id), new ChangeCapacityRequest(5)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task PutCapacity_WithOnlyTheRoleMedlem_ReturnsForbidden()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory).ConfigureAwait(false);
        using HttpClient client = ClientWithRole(factory, FitLifeRoles.Medlem);

        // Act
        using HttpResponseMessage response = await client.PutAsJsonAsync(CapacityOf(classSession.Id), new ChangeCapacityRequest(5)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    private static Uri CapacityOf(Guid classSessionId)
    {
        return new Uri($"/class-sessions/{classSessionId}/capacity", UriKind.Relative);
    }

    private static ClassSessionDetails Details()
    {
        return new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60));
    }

    // Capacity 2 with one reservation
    private static async Task<ClassSession> StoredAsync(BookingApiFactory factory)
    {
        var clock = new FakeTimeProvider(Now);
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(2), Now.AddDays(1), Details());
        classSession.Reserve(Guid.NewGuid(), clock);
        await factory.AddAsync(classSession).ConfigureAwait(false);
        return classSession;
    }

    // Capacity 2, full, and the member on the waitlist
    private static async Task<ClassSession> StoredAsync(BookingApiFactory factory, Guid waitingMemberId)
    {
        var clock = new FakeTimeProvider(Now);
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(2), Now.AddDays(1), Details());
        classSession.Reserve(Guid.NewGuid(), clock);
        classSession.Reserve(Guid.NewGuid(), clock);
        classSession.JoinWaitlist(waitingMemberId, clock);
        await factory.AddAsync(classSession).ConfigureAwait(false);
        return classSession;
    }

    private static async Task<IReadOnlyList<PendingEvent>> PendingAsync(BookingApiFactory factory)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IPendingEventRepository>().ListAsync(CancellationToken.None).ConfigureAwait(false);
    }

    private static async Task<ClassSession?> ReadAsync(BookingApiFactory factory, Guid classSessionId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IClassSessionRepository>().GetByIdAsync(classSessionId, CancellationToken.None).ConfigureAwait(false);
    }

    private static HttpClient ClientWithRole(BookingApiFactory factory, string role)
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(Guid.NewGuid(), role));
        return client;
    }

    /// <summary>The status code and the problem details' <c>code</c>, which a client switches on.</summary>
    private static async Task<(HttpStatusCode Status, string? Code)> StatusAndCodeAsync(HttpResponseMessage response)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        string? code = null;
        if (problem.RootElement.TryGetProperty("code", out JsonElement value))
        {
            code = value.GetString();
        }

        return (response.StatusCode, code);
    }

    private static BookingApiFactory Factory()
    {
        return new BookingApiFactory(MongoDbContainerSetUp.ConnectionString, $"booking-{Guid.NewGuid():N}", new FakeTimeProvider(Now));
    }
}
