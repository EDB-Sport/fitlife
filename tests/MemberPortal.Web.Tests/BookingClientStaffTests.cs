using System.Net;
using System.Text;
using System.Text.Json;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Booking;
using MemberPortal.Web.Clients.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// Staff schedule, move and cancel a class session over Booking's <c>class-sessions</c> endpoints (#739). The real
/// registration, with a stub handler in place of the gateway.
/// </summary>
public sealed class BookingClientStaffTests
{
    private static readonly Guid ClassSessionId = new("0b6f5f7e-2f0c-4b8e-9a51-6d2f4c1e7a90");
    private static readonly DateTimeOffset StartsAt = new(2026, 12, 3, 17, 30, 0, TimeSpan.Zero);

    private static readonly ScheduleClassSessionRequest Request = new(
        new Guid("aaaaaaaa-1111-4111-8111-111111111111"),
        new Guid("bbbbbbbb-2222-4222-8222-222222222222"),
        "Louise",
        StartsAt,
        DurationMinutes: 60,
        Capacity: 20);

    [Test]
    public async Task ScheduleClassSessionAsync_PostsTheRequestAsJson_AndIsAcceptedOn201()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Created, "{}");
        using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await Client(services).ScheduleClassSessionAsync(Request, CancellationToken.None).ConfigureAwait(false);

        // Assert
        using var body = JsonDocument.Parse(gateway.Body ?? "{}");
        Assert.Multiple(() =>
        {
            Assert.That(answer, Is.EqualTo(ClientResult.Ok<int?>(null, HttpStatusCode.Created)));
            Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(gateway.Uri, Is.EqualTo(new Uri("https://gateway.test/api/booking/class-sessions")));
            Assert.That(body.RootElement.GetProperty("centerId").GetGuid(), Is.EqualTo(Request.CenterId));
            Assert.That(body.RootElement.GetProperty("classTypeId").GetGuid(), Is.EqualTo(Request.ClassTypeId));
            Assert.That(body.RootElement.GetProperty("instructorName").GetString(), Is.EqualTo("Louise"));
            Assert.That(body.RootElement.GetProperty("startsAt").GetDateTimeOffset(), Is.EqualTo(StartsAt));
            Assert.That(body.RootElement.GetProperty("durationMinutes").GetInt32(), Is.EqualTo(60));
            Assert.That(body.RootElement.GetProperty("capacity").GetInt32(), Is.EqualTo(20));
        });
    }

    [TestCase(HttpStatusCode.BadRequest)]
    [TestCase(HttpStatusCode.NotFound)]
    public async Task ScheduleClassSessionAsync_On400Or404_IsRejected(HttpStatusCode status)
    {
        // Arrange: Booking's 400 and 404 on scheduling carry a title, no code
        using var gateway = new StubGateway(status, """{"title":"The start time must be after now.","status":400}""");
        using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await Client(services).ScheduleClassSessionAsync(Request, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer.IsOk, Is.False);
    }

    [Test]
    public async Task ChangeStartAsync_PutsTheNewStart_AndIsAcceptedOn204()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.NoContent, string.Empty);
        using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await Client(services).ChangeStartAsync(ClassSessionId, StartsAt, CancellationToken.None).ConfigureAwait(false);

        // Assert
        using var body = JsonDocument.Parse(gateway.Body ?? "{}");
        Assert.Multiple(() =>
        {
            Assert.That(answer, Is.EqualTo(ClientResult.Ok<int?>(null, HttpStatusCode.NoContent)));
            Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Put));
            Assert.That(gateway.Uri, Is.EqualTo(new Uri($"https://gateway.test/api/booking/class-sessions/{ClassSessionId}/start")));
            Assert.That(body.RootElement.GetProperty("startsAt").GetDateTimeOffset(), Is.EqualTo(StartsAt));
        });
    }

    [Test]
    public async Task ChangeStartAsync_On409_IsRejectedWithBookingsCode()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Conflict, """{"title":"The class session has started.","code":"ClassSessionStarted"}""");
        using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await Client(services).ChangeStartAsync(ClassSessionId, StartsAt, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(ClientResult.Problem<int?>(HttpStatusCode.Conflict, "ClassSessionStarted")));
    }

    [Test]
    public async Task ChangeCapacityAsync_PutsTheNewCapacity_AndIsAcceptedOn204()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.NoContent, string.Empty);
        using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await Client(services).ChangeCapacityAsync(ClassSessionId, 25, CancellationToken.None).ConfigureAwait(false);

        // Assert
        using var body = JsonDocument.Parse(gateway.Body ?? "{}");
        Assert.Multiple(() =>
        {
            Assert.That(answer, Is.EqualTo(ClientResult.Ok<int?>(null, HttpStatusCode.NoContent)));
            Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Put));
            Assert.That(gateway.Uri, Is.EqualTo(new Uri($"https://gateway.test/api/booking/class-sessions/{ClassSessionId}/capacity")));
            Assert.That(body.RootElement.GetProperty("capacity").GetInt32(), Is.EqualTo(25));
        });
    }

    [Test]
    public async Task ChangeCapacityAsync_On409_IsRejectedWithBookingsCode()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Conflict, """{"title":"There are more reservations than seats.","code":"CapacityUnderReservations"}""");
        using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await Client(services).ChangeCapacityAsync(ClassSessionId, 1, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(ClientResult.Problem<int?>(HttpStatusCode.Conflict, "CapacityUnderReservations")));
    }

    [Test]
    public async Task CancelClassSessionAsync_PostsToTheCancellation_AndIsAcceptedOn204()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.NoContent, string.Empty);
        using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await Client(services).CancelClassSessionAsync(ClassSessionId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(answer, Is.EqualTo(ClientResult.Ok<int?>(null, HttpStatusCode.NoContent)));
            Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(gateway.Uri, Is.EqualTo(new Uri($"https://gateway.test/api/booking/class-sessions/{ClassSessionId}/cancellation")));
        });
    }

    [Test]
    public async Task CancelClassSessionAsync_On409_IsRejectedWithBookingsCode()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.Conflict, """{"title":"The class session is already cancelled.","code":"ClassSessionAlreadyCancelled"}""");
        using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int?> answer = await Client(services).CancelClassSessionAsync(ClassSessionId, CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(answer, Is.EqualTo(ClientResult.Problem<int?>(HttpStatusCode.Conflict, "ClassSessionAlreadyCancelled")));
    }

    [TestCase(HttpStatusCode.Forbidden)]
    [TestCase(HttpStatusCode.InternalServerError)]
    public async Task CancelClassSessionAsync_OnAnotherStatus_IsUnavailable(HttpStatusCode status)
    {
        // Arrange: a 403 is a token without the role, which the page's policy should have stopped
        using var gateway = new StubGateway(status, string.Empty);
        using ServiceProvider services = Services(gateway);

        // Act and Assert
        await Assert.ThatAsync(() => Client(services).CancelClassSessionAsync(ClassSessionId, CancellationToken.None), Throws.TypeOf<BookingUnavailableException>()).ConfigureAwait(false);
    }

    private static IBookingClient Client(ServiceProvider services)
    {
        return services.GetRequiredService<IBookingClient>();
    }

    private static ServiceProvider Services(StubGateway gateway)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { [IdentityClient.BaseUrlConfigurationKey] = "https://gateway.test" })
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

        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            Uri = request.RequestUri;
            if (request.Content is not null)
            {
                Body = await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            }

            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
