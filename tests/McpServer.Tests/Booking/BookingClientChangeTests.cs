using System.Collections.Concurrent;
using System.Net;
using System.Text;
using FitLife.Contracts.Testing;
using McpServer.Booking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace McpServer.Tests.Booking;

/// <summary>
/// The member's calls that change something in Booking (#705): reserve a seat, cancel the reservation, join and leave the waitlist.
/// Each sends the caller's <c>Authorization</c> header unchanged and gives Booking's answer back as ok or a rejection with its status
/// and <c>code</c>. The real registration, with a stub handler in place of the gateway.
/// </summary>
public sealed class BookingClientChangeTests
{
    private const string Authorization = "Bearer header.payload.signature";

    private static readonly Guid ClassSessionId = Guid.Parse("6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0011");

    private static readonly Guid MemberId = Guid.Parse("5d0a8a4e-1c2b-4d3e-9f80-0a1b2c3d4e5f");

    // Every answer the stub gave in the current test, so the fake can't drift from Booking's contract (#522)
    private static readonly ConcurrentQueue<FakeAnswer> Served = new();

    [TearDown]
    public void TheFakesAnswers_AreInBookingsContract()
    {
        IReadOnlyList<string> missing = OpenApiContracts.Missing("bookingservice", Served, gatewayRoute: "api/booking", notTheProvidersAnswers: []);
        Served.Clear();
        Assert.That(missing, Is.Empty, "The stub answers with something contracts/openapi/bookingservice.json doesn't have.");
    }

    [Test]
    public async Task ReserveSeatAsync_PostsWithTheCallersAuthorization_AndReadsTheReservation()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Created, $$"""{"classSessionId":"{{ClassSessionId}}","memberId":"{{MemberId}}"}""");
        using ServiceProvider services = Services(gateway);

        // Act
        BookingAnswer<Reservation> answer = await Client(services).ReserveSeatAsync(ClassSessionId, Authorization, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer, Is.EqualTo(BookingAnswer.Ok(new Reservation(ClassSessionId, MemberId))));
            Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(gateway.Uri, Is.EqualTo(new Uri($"https://gateway.test/api/booking/class-sessions/{ClassSessionId}/reservations")));
            Assert.That(gateway.SentAuthorization, Is.EqualTo(Authorization));
        });
    }

    [Test]
    public async Task JoinWaitlistAsync_PostsWithTheCallersAuthorization_AndReadsThePosition()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Created, """{"position":2}""");
        using ServiceProvider services = Services(gateway);

        // Act
        BookingAnswer<WaitlistEntry> answer = await Client(services).JoinWaitlistAsync(ClassSessionId, Authorization, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer, Is.EqualTo(BookingAnswer.Ok(new WaitlistEntry(Position: 2))));
            Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(gateway.Uri, Is.EqualTo(new Uri($"https://gateway.test/api/booking/class-sessions/{ClassSessionId}/waitlist")));
            Assert.That(gateway.SentAuthorization, Is.EqualTo(Authorization));
        });
    }

    [Test]
    public async Task CancelReservationAsync_DeletesWithTheCallersAuthorization_AndIsDoneOn204()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.NoContent, string.Empty);
        using ServiceProvider services = Services(gateway);

        // Act
        BookingAnswer<Done> answer = await Client(services).CancelReservationAsync(ClassSessionId, Authorization, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer, Is.EqualTo(BookingAnswer.Ok(new Done(ClassSessionId))));
            Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Delete));
            Assert.That(gateway.Uri, Is.EqualTo(new Uri($"https://gateway.test/api/booking/class-sessions/{ClassSessionId}/reservations/mine")));
            Assert.That(gateway.SentAuthorization, Is.EqualTo(Authorization));
        });
    }

    [Test]
    public async Task LeaveWaitlistAsync_DeletesWithTheCallersAuthorization_AndIsDoneOn204()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.NoContent, string.Empty);
        using ServiceProvider services = Services(gateway);

        // Act
        BookingAnswer<Done> answer = await Client(services).LeaveWaitlistAsync(ClassSessionId, Authorization, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer, Is.EqualTo(BookingAnswer.Ok(new Done(ClassSessionId))));
            Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Delete));
            Assert.That(gateway.Uri, Is.EqualTo(new Uri($"https://gateway.test/api/booking/class-sessions/{ClassSessionId}/waitlist/mine")));
            Assert.That(gateway.SentAuthorization, Is.EqualTo(Authorization));
        });
    }

    [TestCase(HttpStatusCode.Conflict, """{"status":409,"code":"ClassSessionFull"}""", "ClassSessionFull")]
    [TestCase(HttpStatusCode.Forbidden, "", "")]
    [TestCase(HttpStatusCode.Unauthorized, "", "")]
    public async Task ReserveSeatAsync_OnARejection_ReturnsItsStatusAndCode(HttpStatusCode status, string body, string code)
    {
        // Arrange
        using var gateway = new StubGateway(status, body);
        using ServiceProvider services = Services(gateway);

        // Act
        BookingAnswer<Reservation> answer = await Client(services).ReserveSeatAsync(ClassSessionId, Authorization, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(BookingAnswer.Rejected<Reservation>((int)status, code)));
    }

    [Test]
    public async Task LeaveWaitlistAsync_On404_ReturnsItsStatus()
    {
        // Arrange: not on the waitlist
        using var gateway = new StubGateway(HttpStatusCode.NotFound, string.Empty);
        using ServiceProvider services = Services(gateway);

        // Act
        BookingAnswer<Done> answer = await Client(services).LeaveWaitlistAsync(ClassSessionId, Authorization, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(BookingAnswer.Rejected<Done>(404, string.Empty)));
    }

    [Test]
    public void JoinWaitlistAsync_OnAServerError_ThrowsBookingUnavailable()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.ServiceUnavailable, "{}");
        using ServiceProvider services = Services(gateway);

        // Act and assert
        Assert.ThrowsAsync<BookingUnavailableException>(() => Client(services).JoinWaitlistAsync(ClassSessionId, Authorization, CancellationToken.None));
    }

    [TestCase("not json")]
    [TestCase("null")]
    public void ReserveSeatAsync_On201WithABodyThatIsntAReservation_ThrowsBookingUnavailable(string body)
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Created, body);
        using ServiceProvider services = Services(gateway);

        // Act and assert
        Assert.ThrowsAsync<BookingUnavailableException>(() => Client(services).ReserveSeatAsync(ClassSessionId, Authorization, CancellationToken.None));
    }

    private static IBookingClient Client(ServiceProvider services)
    {
        return services.GetRequiredService<IBookingClient>();
    }

    private static ServiceProvider Services(StubGateway gateway)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { [BookingClient.BaseUrlConfigurationKey] = "https://gateway.test" })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddBookingClient();
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => gateway));
        return services.BuildServiceProvider();
    }

    /// <summary>The gateway in front of Booking: answers with one status and body, and remembers the request.</summary>
    private sealed class StubGateway(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }

        public Uri? Uri { get; private set; }

        public string? SentAuthorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            Uri = request.RequestUri;
            SentAuthorization = request.Headers.Authorization?.ToString();
            Served.Enqueue(new FakeAnswer(request.Method, request.RequestUri?.AbsolutePath ?? string.Empty, status));
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
