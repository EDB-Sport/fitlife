using System.Collections.Concurrent;
using System.Net;
using System.Text;
using FitLife.Contracts.Testing;
using McpServer.Booking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace McpServer.Tests.Booking;

/// <summary>
/// One class session by its id, with <c>GET class-sessions/{id}</c> (#1293): the confirmation step names the class session with it.
/// No token: it is open, as the class schedule. The real registration, with a stub handler in place of the gateway.
/// </summary>
public sealed class BookingClientClassSessionTests
{
    private const string OneClassSession = """
        {"id":"6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0010","centerId":"6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0001","centerName":"Aarhus",
         "classTypeId":"6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0020","classTypeName":"Spinning","instructorName":"Louise",
         "startTime":"2026-12-01T17:00:00+01:00","durationMinutes":45,"capacity":20,"freeSeats":3,"isCancelled":false}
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
    public async Task GetClassSessionAsync_AsksBookingForTheOneClassSessionThroughTheGateway()
    {
        // Arrange: the confirmation step names it (#1293)
        var classSessionId = Guid.Parse("6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0010");
        using var gateway = new StubGateway(HttpStatusCode.OK, OneClassSession);
        using ServiceProvider services = Services(gateway);

        // Act
        ClassSession? classSession = await Client(services).GetClassSessionAsync(classSessionId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Get));
            Assert.That(gateway.Uri, Is.EqualTo(new Uri($"https://gateway.test/api/booking/class-sessions/{classSessionId}")));
            Assert.That(classSession?.ClassTypeName, Is.EqualTo("Spinning"));
            Assert.That(classSession?.CenterName, Is.EqualTo("Aarhus"));
            Assert.That(classSession?.StartTime, Is.EqualTo(new DateTimeOffset(2026, 12, 1, 17, 0, 0, TimeSpan.FromHours(1))));
        });
    }

    [Test]
    public async Task GetClassSessionAsync_WhenBookingHasNoSuchClassSession_ReturnsNull()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.NotFound, """{"title":"No such class session.","status":404,"code":"ClassSessionNotFound"}""");
        using ServiceProvider services = Services(gateway);

        // Act
        ClassSession? classSession = await Client(services).GetClassSessionAsync(Guid.NewGuid(), CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(classSession, Is.Null);
    }

    [Test]
    public async Task GetClassSessionAsync_WhenBookingAnswersAnError_ThrowsBookingUnavailable()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.ServiceUnavailable, string.Empty);
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(
            () => Client(services).GetClassSessionAsync(Guid.NewGuid(), CancellationToken.None),
            Throws.TypeOf<BookingUnavailableException>()).ConfigureAwait(false);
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

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            Uri = request.RequestUri;
            Served.Enqueue(new FakeAnswer(request.Method, request.RequestUri?.AbsolutePath ?? string.Empty, status));
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
