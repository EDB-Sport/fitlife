using System.Net;
using System.Security.Claims;
using System.Text;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The portal reserves a seat and joins the waitlist with <c>POST api/booking/class-sessions/{id}/reservations</c> and
/// <c>…/waitlist</c>, with the member's token (#207). The real registration, with a stub handler in place of the gateway.
/// </summary>
public sealed class BookingClientReservationTests
{
    private static readonly Guid ClassSessionId = new("0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90");

    [Test]
    public async Task ReserveAsync_PostsToTheClassSessionsReservations_AndIsAcceptedOn201()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Created, """{"classSessionId":"0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90","memberId":"5d0a8a4e-1c2b-4d3e-9f80-0a1b2c3d4e5f"}""");
        using ServiceProvider services = Services(gateway);

        // Act
        BookingAnswer answer = await Client(services).ReserveAsync(ClassSessionId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer, Is.EqualTo(BookingAnswer.Accepted() with { Status = HttpStatusCode.Created }));
            Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(gateway.Uri, Is.EqualTo(new Uri($"https://gateway.test/api/booking/class-sessions/{ClassSessionId}/reservations")));
        });
    }

    [Test]
    public async Task JoinWaitlistAsync_PostsToTheClassSessionsWaitlist_AndReadsThePosition()
    {
        // Arrange: #263's answer, 201 { "position" }
        using var gateway = new StubGateway(HttpStatusCode.Created, """{"position":2}""");
        using ServiceProvider services = Services(gateway);

        // Act
        BookingAnswer answer = await Client(services).JoinWaitlistAsync(ClassSessionId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer, Is.EqualTo(BookingAnswer.Accepted(position: 2) with { Status = HttpStatusCode.Created }));
            Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(gateway.Uri, Is.EqualTo(new Uri($"https://gateway.test/api/booking/class-sessions/{ClassSessionId}/waitlist")));
        });
    }

    [TestCase("""{"classSessionId":"0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90","memberId":"5d0a8a4e-1c2b-4d3e-9f80-0a1b2c3d4e5f"}""")]
    [TestCase("""{"position":"two"}""")]
    [TestCase("")]
    public async Task JoinWaitlistAsync_On201WithoutAPosition_IsAcceptedWithoutOne(string body)
    {
        // Arrange: an older Booking answered a waitlist entry without a position (before #263)
        using var gateway = new StubGateway(HttpStatusCode.Created, body);
        using ServiceProvider services = Services(gateway);

        // Act
        BookingAnswer answer = await Client(services).JoinWaitlistAsync(ClassSessionId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(BookingAnswer.Accepted() with { Status = HttpStatusCode.Created }));
    }

    [TestCase(HttpStatusCode.Forbidden, "MembershipNotActive")]
    [TestCase(HttpStatusCode.NotFound, "ClassSessionNotFound")]
    [TestCase(HttpStatusCode.Conflict, "ClassSessionFull")]
    [TestCase(HttpStatusCode.Conflict, "MemberAlreadyHasReservation")]
    [TestCase(HttpStatusCode.ServiceUnavailable, "MembershipUnavailable")]
    public async Task ReserveAsync_OnARejection_ReturnsItsCode(HttpStatusCode status, string code)
    {
        // Arrange
        using var gateway = new StubGateway(status, $$"""{"status":{{(int)status}},"code":"{{code}}"}""");
        using ServiceProvider services = Services(gateway);

        // Act
        BookingAnswer answer = await Client(services).ReserveAsync(ClassSessionId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(BookingAnswer.Rejected(code) with { Status = status }));
    }

    [Test]
    public async Task ReserveAsync_On404WithoutACode_IsClassSessionNotFound()
    {
        // Arrange: the gateway or an older Booking answers 404 with no code
        using var gateway = new StubGateway(HttpStatusCode.NotFound, """{"status":404}""");
        using ServiceProvider services = Services(gateway);

        // Act
        BookingAnswer answer = await Client(services).ReserveAsync(ClassSessionId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(BookingAnswer.Rejected("ClassSessionNotFound") with { Status = HttpStatusCode.NotFound }));
    }

    [TestCase("""{"status":409}""")]
    [TestCase("""{"status":409,"code":7}""")]
    [TestCase("not json")]
    public async Task JoinWaitlistAsync_On409WithoutAReadableCode_IsRejectedWithoutOne(string body)
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Conflict, body);
        using ServiceProvider services = Services(gateway);

        // Act
        BookingAnswer answer = await Client(services).JoinWaitlistAsync(ClassSessionId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(BookingAnswer.Rejected(null) with { Status = HttpStatusCode.Conflict }));
    }

    [TestCase(HttpStatusCode.InternalServerError)]
    [TestCase(HttpStatusCode.Unauthorized)]
    [TestCase(HttpStatusCode.BadGateway)]
    public async Task ReserveAsync_OnAnyOtherError_ThrowsBookingUnavailable(HttpStatusCode status)
    {
        // Arrange
        using var gateway = new StubGateway(status, "{}");
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => Client(services).ReserveAsync(ClassSessionId, CancellationToken.None), Throws.TypeOf<BookingUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task JoinWaitlistAsync_WhenTheGatewayCantBeReached_ThrowsBookingUnavailable()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, string.Empty) { Failure = new HttpRequestException("No connection could be made.") };
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => Client(services).JoinWaitlistAsync(ClassSessionId, CancellationToken.None), Throws.TypeOf<BookingUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task ReserveAsync_WhenBookingDoesNotAnswerInTime_ThrowsBookingUnavailable()
    {
        // Arrange: HttpClient's timeout arrives as a TaskCanceledException
        using var gateway = new StubGateway(HttpStatusCode.OK, string.Empty) { Failure = new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout.") };
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => Client(services).ReserveAsync(ClassSessionId, CancellationToken.None), Throws.TypeOf<BookingUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task ReserveAsync_WhenLoggedIn_SendsTheMembersToken()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Created, "{}");
        using ServiceProvider services = Services(gateway, accessToken: "header.payload.signature");

        // Act
        await Client(services).ReserveAsync(ClassSessionId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(gateway.Authorization, Is.EqualTo("Bearer header.payload.signature"));
    }

    [Test]
    public async Task GetClassSessionsAsync_WhenNotLoggedIn_SendsNoToken()
    {
        // Arrange: the schedule stays open (#205)
        using var gateway = new StubGateway(HttpStatusCode.OK, "[]");
        using ServiceProvider services = Services(gateway, accessToken: null);

        // Act
        await Client(services).GetClassSessionsAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(gateway.Authorization, Is.Null);
    }

    [Test]
    public async Task GetMyReservationsAsync_GetsReservationsMine_AndReadsBothLists()
    {
        // Arrange: #265's answer
        using var gateway = new StubGateway(HttpStatusCode.OK, $$"""
            {"reservations":[{"classSessionId":"{{ClassSessionId}}","classTypeName":"Yoga","centerName":"Odense","startsAt":"2026-12-01T17:30:00+00:00"}],
             "waitlistEntries":[{"classSessionId":"{{ClassSessionId}}","classTypeName":"Spinning","centerName":"Vejle","startsAt":"2026-12-02T08:00:00+00:00","position":3}]}
            """);
        using ServiceProvider services = Services(gateway);

        // Act
        MyReservationsResponse answer = await Client(services).GetMyReservationsAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Get));
            Assert.That(gateway.Uri, Is.EqualTo(new Uri("https://gateway.test/api/booking/reservations/mine")));
            Assert.That(answer.Reservations.Single(), Is.EqualTo(new MyReservationResponse(ClassSessionId, "Yoga", "Odense", new DateTimeOffset(2026, 12, 1, 17, 30, 0, TimeSpan.Zero))));
            Assert.That(answer.WaitlistEntries.Single().Position, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task GetMyReservationsAsync_On403_ThrowsBookingForbidden()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Forbidden, "{}");
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => Client(services).GetMyReservationsAsync(CancellationToken.None), Throws.TypeOf<BookingForbiddenException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task GetMyReservationsAsync_OnAnError_ThrowsBookingUnavailable()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.ServiceUnavailable, "{}");
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => Client(services).GetMyReservationsAsync(CancellationToken.None), Throws.TypeOf<BookingUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task CancelReservationAsync_DeletesReservationsMine_AndIsAcceptedOn204()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.NoContent, string.Empty);
        using ServiceProvider services = Services(gateway);

        // Act
        BookingAnswer answer = await Client(services).CancelReservationAsync(ClassSessionId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer, Is.EqualTo(BookingAnswer.Accepted() with { Status = HttpStatusCode.NoContent }));
            Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Delete));
            Assert.That(gateway.Uri, Is.EqualTo(new Uri($"https://gateway.test/api/booking/class-sessions/{ClassSessionId}/reservations/mine")));
        });
    }

    [Test]
    public async Task LeaveWaitlistAsync_DeletesWaitlistMine_AndIsAcceptedOn204()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.NoContent, string.Empty);
        using ServiceProvider services = Services(gateway);

        // Act
        BookingAnswer answer = await Client(services).LeaveWaitlistAsync(ClassSessionId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer, Is.EqualTo(BookingAnswer.Accepted() with { Status = HttpStatusCode.NoContent }));
            Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Delete));
            Assert.That(gateway.Uri, Is.EqualTo(new Uri($"https://gateway.test/api/booking/class-sessions/{ClassSessionId}/waitlist/mine")));
        });
    }

    [Test]
    public async Task CancelReservationAsync_On404_IsRejectedAsNotFound()
    {
        // Arrange: Booking's 404 has no body (contracts/openapi/bookingservice.json)
        using var gateway = new StubGateway(HttpStatusCode.NotFound, string.Empty);
        using ServiceProvider services = Services(gateway);

        // Act
        BookingAnswer answer = await Client(services).CancelReservationAsync(ClassSessionId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(BookingAnswer.Rejected(BookingAnswer.NotFoundCode) with { Status = HttpStatusCode.NotFound }));
    }

    [Test]
    public async Task CancelReservationAsync_On409WithACode_IsRejectedWithTheCode()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Conflict, """{"status":409,"code":"MembershipNotActive"}""");
        using ServiceProvider services = Services(gateway);

        // Act
        BookingAnswer answer = await Client(services).CancelReservationAsync(ClassSessionId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(BookingAnswer.Rejected("MembershipNotActive") with { Status = HttpStatusCode.Conflict }));
    }

    private static IBookingClient Client(ServiceProvider services)
    {
        return services.GetRequiredService<IBookingClient>();
    }

    // The registration Program.cs uses; with accessToken, the request being served carries the cookie with that token
    private static ServiceProvider Services(StubGateway gateway, string? accessToken = null)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { [IdentityClient.BaseUrlConfigurationKey] = "https://gateway.test" })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddBookingClient();
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => gateway));
        ServiceProvider provider = services.BuildServiceProvider();
        ServiceProvider requestServices = new ServiceCollection().AddSingleton<IAuthenticationService>(new FakeAuthentication(accessToken)).BuildServiceProvider();
        provider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { RequestServices = requestServices };
        return provider;
    }

    /// <summary>The gateway in front of Booking: answers with one status and body, or fails, and remembers the request.</summary>
    private sealed class StubGateway(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public Exception? Failure { get; init; }

        public HttpMethod? Method { get; private set; }

        public Uri? Uri { get; private set; }

        public string? Authorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            Uri = request.RequestUri;
            Authorization = request.Headers.Authorization?.ToString();
            if (Failure is not null)
            {
                return Task.FromException<HttpResponseMessage>(Failure);
            }

            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    /// <summary>The cookie scheme: a logged-in person's ticket with the token in its properties, or nobody.</summary>
    private sealed class FakeAuthentication(string? accessToken) : IAuthenticationService
    {
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme)
        {
            if (accessToken is null)
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var properties = new AuthenticationProperties();
            properties.StoreTokens([new AuthenticationToken { Name = "access_token", Value = accessToken }]);
            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "medlem@fitlife.test")], CookieAuthenticationDefaults.AuthenticationScheme));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, properties, CookieAuthenticationDefaults.AuthenticationScheme)));
        }

        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
        {
            throw new NotSupportedException();
        }

        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
        {
            throw new NotSupportedException();
        }

        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
        {
            throw new NotSupportedException();
        }

        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
        {
            throw new NotSupportedException();
        }
    }
}
