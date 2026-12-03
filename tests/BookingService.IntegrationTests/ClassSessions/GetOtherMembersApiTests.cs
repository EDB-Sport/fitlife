using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BookingService.Api;
using BookingService.Application;
using BookingService.Domain;
using FitLife.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Time.Testing;

namespace BookingService.IntegrationTests.ClassSessions;

/// <summary>A member with a reservation sees who else is on the class session with <c>GET /class-sessions/{id}/reservations/others</c> (#1145).</summary>
public sealed class GetOtherMembersApiTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task GetOthers_WithAReservation_ReturnsTheOthers()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        var me = Guid.NewGuid();
        var other = Guid.NewGuid();
        factory.Membership.Answer = MemberLookup.Found(me, isActive: true);
        ClassSession classSession = await StoredAsync(factory, me, other).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(OthersOn(classSession.Id)).ConfigureAwait(false);

        // Assert
        OtherMembersResponse? body = await response.Content.ReadFromJsonAsync<OtherMembersResponse>().ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(body?.MemberIds, Is.EqualTo(new[] { other }));
        });
    }

    [Test]
    public async Task GetOthers_WithoutAReservation_Returns403NoReservation()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory, Guid.NewGuid()).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(OthersOn(classSession.Id)).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.Forbidden, "NoReservation")));
    }

    [Test]
    public async Task GetOthers_WhenTheTokensAccountIdIsNotAnAccount_Returns403NoReservation()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory, Guid.NewGuid()).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For("not-a-guid"));

        // Act
        using HttpResponseMessage response = await client.GetAsync(OthersOn(classSession.Id)).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.Forbidden, "NoReservation")));
    }

    [Test]
    public async Task GetOthers_OfAnUnknownClassSession_Returns404ClassSessionNotFound()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(OthersOn(Guid.NewGuid())).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.NotFound, "ClassSessionNotFound")));
    }

    [Test]
    public async Task GetOthers_WhenMembershipIsUnavailable_Returns503()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        factory.Membership.Answer = MemberLookup.Unavailable;
        ClassSession classSession = await StoredAsync(factory, Guid.NewGuid()).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();

        // Act
        using HttpResponseMessage response = await client.GetAsync(OthersOn(classSession.Id)).ConfigureAwait(false);

        // Assert
        Assert.That(await StatusAndCodeAsync(response).ConfigureAwait(false), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "MembershipUnavailable")));
    }

    [Test]
    public async Task GetOthers_WithoutTheRoleMedlem_IsForbidden()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        ClassSession classSession = await StoredAsync(factory, Guid.NewGuid()).ConfigureAwait(false);
        using HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(Guid.NewGuid(), FitLifeRoles.Traener));

        // Act
        using HttpResponseMessage response = await client.GetAsync(OthersOn(classSession.Id)).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task GetOthers_WithoutAToken_IsUnauthorized()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        using HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = null;

        // Act
        using HttpResponseMessage response = await client.GetAsync(OthersOn(Guid.NewGuid())).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    private static Uri OthersOn(Guid classSessionId)
    {
        return new Uri($"/class-sessions/{classSessionId}/reservations/others", UriKind.Relative);
    }

    private static async Task<ClassSession> StoredAsync(BookingApiFactory factory, params Guid[] reservedBy)
    {
        var classSession = new ClassSession(Guid.NewGuid(), new Capacity(5), Now.AddDays(1), new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
        foreach (Guid memberId in reservedBy)
        {
            classSession.Reserve(memberId, factory.Clock);
        }

        await factory.AddAsync(classSession).ConfigureAwait(false);
        return classSession;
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
