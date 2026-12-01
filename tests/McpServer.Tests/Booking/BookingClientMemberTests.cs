using System.Collections.Concurrent;
using System.Net;
using System.Text;
using FitLife.Contracts.Testing;
using McpServer.Booking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace McpServer.Tests.Booking;

/// <summary>
/// The member's own calls to Booking (#704): each sends the caller's <c>Authorization</c> header unchanged and gives Booking's
/// answer back as ok or a rejection with its status and <c>code</c>. The real registration, with a stub handler in place of the gateway.
/// </summary>
public sealed class BookingClientMemberTests
{
    private const string Authorization = "Bearer header.payload.signature";

    private const string MyReservationsBody = """
        {"reservations":[{"classSessionId":"6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0011","classTypeName":"Spinning","centerName":"Aarhus","startsAt":"2026-12-01T17:00:00+01:00"}],
         "waitlistEntries":[{"classSessionId":"6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0012","classTypeName":"Yoga","centerName":"Aarhus","startsAt":"2026-12-02T18:00:00+01:00","position":2}]}
        """;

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
    public async Task GetMyReservationsAsync_SendsTheCallersAuthorizationUnchanged()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, MyReservationsBody);
        using ServiceProvider services = Services(gateway);

        // Act
        await Client(services).GetMyReservationsAsync(Authorization, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Get));
            Assert.That(gateway.Uri, Is.EqualTo(new Uri("https://gateway.test/api/booking/reservations/mine")));
            Assert.That(gateway.SentAuthorization, Is.EqualTo(Authorization));
        });
    }

    [Test]
    public async Task GetMyReservationsAsync_WithoutAToken_SendsNone()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Unauthorized, string.Empty);
        using ServiceProvider services = Services(gateway);

        // Act
        await Client(services).GetMyReservationsAsync(authorization: null, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(gateway.SentAuthorization, Is.Null);
    }

    [Test]
    public async Task GetMyReservationsAsync_On200_ReadsBothLists()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, MyReservationsBody);
        using ServiceProvider services = Services(gateway);

        // Act
        BookingAnswer<MyReservations> answer = await Client(services).GetMyReservationsAsync(Authorization, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer.IsOk, Is.True);
            Assert.That(answer.Value?.Reservations.Single().ClassTypeName, Is.EqualTo("Spinning"));
            Assert.That(answer.Value?.WaitlistEntries.Single().Position, Is.EqualTo(2));
        });
    }

    [TestCase(HttpStatusCode.Unauthorized, "", "")]
    [TestCase(HttpStatusCode.Forbidden, "", "")]
    [TestCase(HttpStatusCode.Forbidden, """{"status":403,"code":"MembershipNotActive"}""", "MembershipNotActive")]
    public async Task GetMyReservationsAsync_OnARejection_ReturnsItsStatusAndCode(HttpStatusCode status, string body, string code)
    {
        // Arrange
        using var gateway = new StubGateway(status, body);
        using ServiceProvider services = Services(gateway);

        // Act
        BookingAnswer<MyReservations> answer = await Client(services).GetMyReservationsAsync(Authorization, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(BookingAnswer.Rejected<MyReservations>((int)status, code)));
    }

    [TestCase(HttpStatusCode.ServiceUnavailable)]
    [TestCase(HttpStatusCode.InternalServerError)]
    public void GetMyReservationsAsync_OnAServerError_ThrowsBookingUnavailable(HttpStatusCode status)
    {
        // Arrange
        using var gateway = new StubGateway(status, "{}");
        using ServiceProvider services = Services(gateway);

        // Act and assert
        Assert.ThrowsAsync<BookingUnavailableException>(() => Client(services).GetMyReservationsAsync(Authorization, CancellationToken.None));
    }

    [Test]
    public void GetMyReservationsAsync_OnABodyThatIsntTheList_ThrowsBookingUnavailable()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, "not json");
        using ServiceProvider services = Services(gateway);

        // Act and assert
        Assert.ThrowsAsync<BookingUnavailableException>(() => Client(services).GetMyReservationsAsync(Authorization, CancellationToken.None));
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
