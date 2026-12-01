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

/// <summary>A member reads their own reservations and waitlist entries with their token; the route has no member id (#265).</summary>
public sealed class MyReservationsApiTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly Uri MyReservations = new("/reservations/mine", UriKind.Relative);

    [Test]
    public async Task GetMyReservations_WithoutAToken_ReturnsUnauthorized()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        using HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = null;

        // Act
        using HttpResponseMessage response = await client.GetAsync(MyReservations).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task GetMyReservations_WithoutTheRoleMedlem_Returns403()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        using HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(Guid.NewGuid(), FitLifeRoles.Traener));

        // Act
        using HttpResponseMessage response = await client.GetAsync(MyReservations).ConfigureAwait(false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task GetMyReservations_ForTwoMembers_ReturnsOnlyTheCallersOwn()
    {
        // Arrange: each member has a seat on one class session; the first also waits on the second's full one
        using BookingApiFactory factory = Factory();
        var firstAccount = Guid.NewGuid();
        var firstMember = Guid.NewGuid();
        var secondAccount = Guid.NewGuid();
        var secondMember = Guid.NewGuid();
        factory.Membership.AnswerByAccount[firstAccount] = MemberLookup.Found(firstMember, isActive: true);
        factory.Membership.AnswerByAccount[secondAccount] = MemberLookup.Found(secondMember, isActive: true);
        ClassSession firstsSeat = At(Now.AddDays(1));
        firstsSeat.Reserve(firstMember, factory.Clock);
        ClassSession secondsSeat = At(Now.AddDays(2));
        secondsSeat.Reserve(secondMember, factory.Clock);
        secondsSeat.JoinWaitlist(firstMember, factory.Clock);
        await factory.AddAsync(firstsSeat).ConfigureAwait(false);
        await factory.AddAsync(secondsSeat).ConfigureAwait(false);
        using HttpClient client = ClientFor(factory, firstAccount);

        // Act
        using HttpResponseMessage response = await client.GetAsync(MyReservations).ConfigureAwait(false);

        // Assert
        MyReservationsResponse? answer = await response.Content.ReadFromJsonAsync<MyReservationsResponse>().ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(answer?.Reservations.Select(reservation => reservation.ClassSessionId), Is.EqualTo(new[] { firstsSeat.Id }));
            Assert.That(answer?.WaitlistEntries.Select(entry => (entry.ClassSessionId, entry.Position)), Is.EqualTo(new[] { (secondsSeat.Id, 1) }));
            Assert.That(answer?.Reservations.Single().StartsAt, Is.EqualTo(Now.AddDays(1)));
        });
    }

    [Test]
    public async Task GetMyReservations_WhenTheAccountIsNotAMember_ReturnsEmptyLists()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        var accountId = Guid.NewGuid();
        factory.Membership.AnswerByAccount[accountId] = MemberLookup.NotAMember;
        using HttpClient client = ClientFor(factory, accountId);

        // Act
        using HttpResponseMessage response = await client.GetAsync(MyReservations).ConfigureAwait(false);

        // Assert
        MyReservationsResponse? answer = await response.Content.ReadFromJsonAsync<MyReservationsResponse>().ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(answer?.Reservations, Is.Empty);
            Assert.That(answer?.WaitlistEntries, Is.Empty);
        });
    }

    [Test]
    public async Task GetMyReservations_WhenMembershipIsUnavailable_Returns503WithTheCode()
    {
        // Arrange
        using BookingApiFactory factory = Factory();
        var accountId = Guid.NewGuid();
        factory.Membership.AnswerByAccount[accountId] = MemberLookup.Unavailable;
        using HttpClient client = ClientFor(factory, accountId);

        // Act
        using HttpResponseMessage response = await client.GetAsync(MyReservations).ConfigureAwait(false);

        // Assert
        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>().ConfigureAwait(false);
        object? code = null;
        problem?.Extensions.TryGetValue("code", out code);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
            Assert.That(code?.ToString(), Is.EqualTo("MembershipUnavailable"));
        });
    }

    private static ClassSession At(DateTimeOffset start)
    {
        return new ClassSession(Guid.NewGuid(), new Capacity(1), start, new ClassSessionDetails(Guid.NewGuid(), Guid.NewGuid(), new Instructor("Mette"), TimeSpan.FromMinutes(60)));
    }

    private static HttpClient ClientFor(BookingApiFactory factory, Guid accountId)
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(accountId));
        return client;
    }

    private static BookingApiFactory Factory()
    {
        return new BookingApiFactory(MongoDbContainerSetUp.ConnectionString, $"booking-{Guid.NewGuid():N}", new FakeTimeProvider(Now));
    }
}
