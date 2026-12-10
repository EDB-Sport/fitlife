using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BookingService.Api;
using BookingService.Application;
using BookingService.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>A member joins the waitlist with their token and learns their position; the member comes from Membership (#263).</summary>
public sealed class JoinWaitlistApiTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task PostWaitlist_WithoutAToken_ReturnsUnauthorized()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredFullAsync(factory).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = null;

        // Act
        using HttpResponseMessage response = await client.PostAsync(WaitlistOf(classSession), content: null).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task PostWaitlist_OnAFullClassSession_ReturnsCreatedWithPositionOne()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        var memberId = Guid.NewGuid();
        factory.Membership.Answer = MemberLookup.Found(memberId, isActive: true);
        ClassSession classSession = await StoredFullAsync(factory).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.PostAsync(WaitlistOf(classSession), content: null).ConfigureAwait(false);

        // Assert
        WaitlistEntryResponse? waitlistEntry = await response.Content.ReadFromJsonAsync<WaitlistEntryResponse>().ConfigureAwait(false);
        ClassSession? stored = await LoadAsync(factory, classSession.Id).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(waitlistEntry, Is.EqualTo(new WaitlistEntryResponse(Position: 1)));
            Assert.That(stored?.Waitlist.Select(entry => entry.MemberId), Is.EqualTo(new[] { memberId }), "Membership's member id, not the token's account id");
        });
    }

    [Test]
    public async Task PostWaitlist_OnAClassSessionWithFreeSeats_ReturnsConflictWithACode()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        ClassSession classSession = NewClassSession(Now.AddDays(1));
        await factory.AddAsync(classSession).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.PostAsync(WaitlistOf(classSession), content: null).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.Conflict, nameof(WaitlistResult.ClassSessionNotFull))));
    }

    [Test]
    public async Task PostWaitlist_AfterTheWaitlistHasClosed_ReturnsConflictWithACode()
    {
        // Arrange: the class session starts in 1 hour, inside the 2 hours before start
        using BookingApiFactory factory = Factory();
        ClassSession classSession = NewClassSession(Now.AddHours(1));
        classSession.Reserve(Guid.NewGuid(), factory.Clock);
        await factory.AddAsync(classSession).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.PostAsync(WaitlistOf(classSession), content: null).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.Conflict, nameof(WaitlistResult.WaitlistClosed))));
    }

    [Test]
    public async Task PostWaitlist_WhenTheMembershipIsNotActive_ReturnsForbiddenWithACode()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        factory.Membership.Answer = MemberLookup.Found(Guid.NewGuid(), isActive: false);
        ClassSession classSession = await StoredFullAsync(factory).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.PostAsync(WaitlistOf(classSession), content: null).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.Forbidden, "MembershipNotActive")));
    }

    [Test]
    public async Task PostWaitlist_WhenMembershipIsUnavailable_ReturnsServiceUnavailableWithACode()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        factory.Membership.Answer = MemberLookup.Unavailable;
        ClassSession classSession = await StoredFullAsync(factory).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.PostAsync(WaitlistOf(classSession), content: null).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "MembershipUnavailable")));
    }

    [Test]
    public async Task PostWaitlist_OnAnUnknownClassSession_ReturnsNotFoundWithACode()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.PostAsync(new Uri($"/class-sessions/{Guid.NewGuid()}/waitlist", UriKind.Relative), content: null).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.NotFound, "ClassSessionNotFound")));
    }

    [Test]
    public async Task PostWaitlist_AsksMembershipWithTheTokensAccountIdAndTheTokenUnchanged()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredFullAsync(factory).ConfigureAwait(false);
        var accountId = Guid.NewGuid();
        string token = TestTokens.For(accountId);
        using HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act
        using HttpResponseMessage response = await client.PostAsync(WaitlistOf(classSession), content: null).ConfigureAwait(false);

        // Assert: the account id is the token's sub claim, and the token goes on without its "Bearer " prefix
        Assert.That((factory.Membership.AskedAccountId, factory.Membership.AskedBearerToken), Is.EqualTo(((Guid?)accountId, token)));
    }

    [Test]
    public async Task DeleteMyReservation_WhenAnotherMemberIsOnTheWaitlist_GivesThatMemberTheSeat()
    {
        // Arrange: capacity 1, and two members with their own accounts and tokens
        using BookingApiFactory factory = Factory();
        ClassSession classSession = NewClassSession(Now.AddDays(1));
        await factory.AddAsync(classSession).ConfigureAwait(false);
        (Guid accountA, Guid memberA) = (Guid.NewGuid(), Guid.NewGuid());
        (Guid accountB, Guid memberB) = (Guid.NewGuid(), Guid.NewGuid());
        factory.Membership.AnswerByAccount[accountA] = MemberLookup.Found(memberA, isActive: true);
        factory.Membership.AnswerByAccount[accountB] = MemberLookup.Found(memberB, isActive: true);
        using HttpClient memberAClient = ClientFor(factory, accountA);
        using HttpClient memberBClient = ClientFor(factory, accountB);

        // Act: B reserves, A joins the waitlist, B cancels
        using HttpResponseMessage reserved = await memberBClient.PostAsync(ReservationsOf(classSession), content: null).ConfigureAwait(false);
        using HttpResponseMessage joined = await memberAClient.PostAsync(WaitlistOf(classSession), content: null).ConfigureAwait(false);
        using HttpResponseMessage cancelled = await memberBClient.DeleteAsync(new Uri($"/class-sessions/{classSession.Id}/reservations/mine", UriKind.Relative)).ConfigureAwait(false);

        // Assert
        ClassSession? stored = await LoadAsync(factory, classSession.Id).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That((reserved.StatusCode, joined.StatusCode, cancelled.StatusCode), Is.EqualTo((HttpStatusCode.Created, HttpStatusCode.Created, HttpStatusCode.NoContent)));
            Assert.That(stored?.Reservations.Select(reservation => (reservation.MemberId, reservation.IsFromWaitlist)), Is.EqualTo(new[] { (memberA, true) }));
            Assert.That(stored?.Waitlist, Is.Empty);
        });
    }

    private static ClassSession NewClassSession(DateTimeOffset startTime)
    {
        return new ClassSession(Guid.NewGuid(), new Capacity(1), startTime, new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
    }

    private static async Task<ClassSession> StoredFullAsync(BookingApiFactory factory)
    {
        ClassSession classSession = NewClassSession(Now.AddDays(1));
        classSession.Reserve(Guid.NewGuid(), factory.Clock);
        await factory.AddAsync(classSession).ConfigureAwait(false);
        return classSession;
    }

    private static async Task<ClassSession?> LoadAsync(BookingApiFactory factory, Guid classSessionId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IClassSessionRepository repository = scope.ServiceProvider.GetRequiredService<IClassSessionRepository>();
        return await repository.GetByIdAsync(classSessionId, CancellationToken.None).ConfigureAwait(false);
    }

    private static HttpClient ClientFor(BookingApiFactory factory, Guid accountId)
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(accountId));
        return client;
    }

    private static Uri WaitlistOf(ClassSession classSession)
    {
        return new Uri($"/class-sessions/{classSession.Id}/waitlist", UriKind.Relative);
    }

    private static Uri ReservationsOf(ClassSession classSession)
    {
        return new Uri($"/class-sessions/{classSession.Id}/reservations", UriKind.Relative);
    }

    private static async Task<(HttpStatusCode Status, string? Code)> StatusAndCodeAsync(HttpResponseMessage response)
    {
        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>().ConfigureAwait(false);
        object? code = null;
        problem?.Extensions.TryGetValue("code", out code);
        return (response.StatusCode, code?.ToString());
    }

    private static BookingApiFactory Factory()
    {
        return new BookingApiFactory(MongoDbContainerSetUp.ConnectionString, $"booking-{Guid.NewGuid():N}", new FakeTimeProvider(Now));
    }
}
