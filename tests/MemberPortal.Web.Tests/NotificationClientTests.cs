using System.Net;
using System.Text;
using System.Text.Json;
using MemberPortal.Web.Clients;
using MemberPortal.Web.Clients.Identity;
using MemberPortal.Web.Clients.Notification;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The portal reads a member's delivery log with <c>GET api/notification/notifications?memberId={id}</c> through the
/// gateway (#740). The real registration, with a stub handler in place of the gateway.
/// </summary>
public sealed class NotificationClientTests
{
    private static readonly string[] ExpectedIds = ["notification-1", "notification-2"];

    private const string TwoNotifications = """
        [
          {"id":"notification-1","memberId":"member-1","kind":"ReservationMade","text":"Du har fået en plads på Hold.","occurredAt":"2026-11-30T09:05:00+00:00"},
          {"id":"notification-2","memberId":"member-1","kind":"MembershipPaused","text":"Dit medlemskab er sat på pause.","occurredAt":"2026-11-29T14:30:00+00:00"}
        ]
        """;

    [Test]
    public async Task GetForMemberAsync_GetsTheMembersNotificationsThroughTheGateway()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, TwoNotifications);
        using ServiceProvider services = Services(gateway);

        // Act
        await GetForMember(services).ConfigureAwait(false);

        // Assert
        Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Get));
        Assert.That(gateway.Uri, Is.EqualTo(new Uri("https://gateway.test/api/notification/notifications?memberId=member-1")));
    }

    [Test]
    public async Task GetForMemberAsync_WithAToken_SendsItAsTheBearerToken()
    {
        // Arrange: the status page reads the log with the demo Træner's token (#722)
        using var gateway = new StubGateway(HttpStatusCode.OK, "[]");
        using ServiceProvider services = Services(gateway);

        // Act
        await GetForMember(services, "traener.token.signature").ConfigureAwait(false);

        // Assert
        Assert.That(gateway.Authorization, Is.EqualTo("Bearer traener.token.signature"));
    }

    [Test]
    public async Task GetForMemberAsync_On200_ReadsTheNotifications()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, TwoNotifications);
        using ServiceProvider services = Services(gateway);

        // Act
        IReadOnlyList<NotificationResponse> notifications = await GetForMember(services).ConfigureAwait(false);

        // Assert
        Assert.That(notifications, Is.EqualTo(new[]
        {
            new NotificationResponse(
                "notification-1", "member-1", "ReservationMade", "Du har fået en plads på Hold.", new DateTimeOffset(2026, 11, 30, 9, 5, 0, TimeSpan.Zero)),
            new NotificationResponse(
                "notification-2", "member-1", "MembershipPaused", "Dit medlemskab er sat på pause.", new DateTimeOffset(2026, 11, 29, 14, 30, 0, TimeSpan.Zero)),
        }));
    }

    [Test]
    public async Task GetForMemberAsync_On200WithNoNotifications_ReturnsAnEmptyList()
    {
        // Arrange: a member who has got nothing
        using var gateway = new StubGateway(HttpStatusCode.OK, "[]");
        using ServiceProvider services = Services(gateway);

        // Act
        IReadOnlyList<NotificationResponse> notifications = await GetForMember(services).ConfigureAwait(false);

        // Assert
        Assert.That(notifications, Is.Empty);
    }

    [TestCase(HttpStatusCode.Unauthorized)]
    [TestCase(HttpStatusCode.BadRequest)]
    [TestCase(HttpStatusCode.InternalServerError)]
    public async Task GetForMemberAsync_OnAnError_ThrowsNotificationUnavailable(HttpStatusCode status)
    {
        // Arrange
        using var gateway = new StubGateway(status, "{}");
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => GetForMember(services), Throws.TypeOf<NotificationUnavailableException>()).ConfigureAwait(false);
    }

    [TestCase("not json")]
    [TestCase("null")]
    public async Task GetForMemberAsync_WhenTheBodyIsNotAList_ThrowsNotificationUnavailable(string body)
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, body);
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => GetForMember(services), Throws.TypeOf<NotificationUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task GetForMemberAsync_WhenTheGatewayCantBeReached_ThrowsNotificationUnavailable()
    {
        // Arrange
        using var gateway = new StubGateway(new HttpRequestException("No connection could be made."));
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => GetForMember(services), Throws.TypeOf<NotificationUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task GetForMemberAsync_WhenNotificationDoesNotAnswerInTime_ThrowsNotificationUnavailable()
    {
        // Arrange: HttpClient's timeout arrives as a TaskCanceledException
        using var gateway = new StubGateway(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout."));
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => GetForMember(services), Throws.TypeOf<NotificationUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task GetMineAsync_GetsTheCallersOwnNotificationsThroughTheGateway()
    {
        // Arrange: the route has no member id, so a member can't read another member's list (#1028)
        using var gateway = new StubGateway(HttpStatusCode.OK, TwoNotifications);
        using ServiceProvider services = Services(gateway);

        // Act
        await GetMine(services).ConfigureAwait(false);

        // Assert
        Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Get));
        Assert.That(gateway.Uri, Is.EqualTo(new Uri("https://gateway.test/api/notification/notifications/mine")));
    }

    [Test]
    public async Task GetMineAsync_On200_ReadsTheNotifications()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, TwoNotifications);
        using ServiceProvider services = Services(gateway);

        // Act
        IReadOnlyList<NotificationResponse> notifications = await GetMine(services).ConfigureAwait(false);

        // Assert
        Assert.That(notifications.Select(notification => notification.Id), Is.EqualTo(ExpectedIds));
    }

    [TestCase(HttpStatusCode.Unauthorized)]
    [TestCase(HttpStatusCode.Forbidden)]
    [TestCase(HttpStatusCode.ServiceUnavailable)]
    public async Task GetMineAsync_OnAnError_ThrowsNotificationUnavailable(HttpStatusCode status)
    {
        // Arrange
        using var gateway = new StubGateway(status, "{}");
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => GetMine(services), Throws.TypeOf<NotificationUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public async Task GetMineAsync_WhenTheGatewayCantBeReached_ThrowsNotificationUnavailable()
    {
        // Arrange
        using var gateway = new StubGateway(new HttpRequestException("No connection could be made."));
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(() => GetMine(services), Throws.TypeOf<NotificationUnavailableException>()).ConfigureAwait(false);
    }

    [Test]
    public void NotificationResponse_HasTheFieldsOfNotificationsContract()
    {
        // Arrange
        string[] contract = ContractProperties("NotificationResponse");

        // Act
        string[] fields = [.. typeof(NotificationResponse).GetProperties().Select(property => JsonNamingPolicy.CamelCase.ConvertName(property.Name)).Order(StringComparer.Ordinal)];

        // Assert
        Assert.That(fields, Is.EqualTo(contract));
    }

    private static Task<IReadOnlyList<NotificationResponse>> GetForMember(ServiceProvider services, string? accessToken = null)
    {
        return services.GetRequiredService<INotificationClient>().GetForMemberAsync("member-1", accessToken, CancellationToken.None);
    }

    private static Task<IReadOnlyList<NotificationResponse>> GetMine(ServiceProvider services)
    {
        return services.GetRequiredService<INotificationClient>().GetMineAsync(CancellationToken.None);
    }

    // The property names of one schema in the committed contracts/openapi/notificationservice.json, sorted
    private static string[] ContractProperties(string schema)
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "contracts", "openapi", "notificationservice.json")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new FileNotFoundException("Found no contracts/openapi/notificationservice.json above the test directory.");
        }

        using var contract = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory.FullName, "contracts", "openapi", "notificationservice.json")));
        JsonElement properties = contract.RootElement.GetProperty("components").GetProperty("schemas").GetProperty(schema).GetProperty("properties");
        return [.. properties.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)];
    }

    private static ServiceProvider Services(StubGateway gateway)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { [IdentityClient.BaseUrlConfigurationKey] = "https://gateway.test" })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddHttpContextAccessor();
        services.AddNotificationClient();
        services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => gateway));
        return services.BuildServiceProvider();
    }

    /// <summary>The gateway in front of Notification: answers with one status and body, and remembers the request.</summary>
    private sealed class StubGateway : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;
        private readonly Exception? _failure;

        public StubGateway(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        public StubGateway(Exception failure)
        {
            _status = HttpStatusCode.OK;
            _body = string.Empty;
            _failure = failure;
        }

        public HttpMethod? Method { get; private set; }

        public Uri? Uri { get; private set; }

        public string? Authorization { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            Uri = request.RequestUri;
            Authorization = request.Headers.Authorization?.ToString();
            if (_failure is not null)
            {
                throw _failure;
            }

            return new HttpResponseMessage(_status) { Content = new StringContent(_body, Encoding.UTF8, "application/json") };
        }
    }
}
