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
    public async Task GetMineAsync_ANotificationFromATrainer_ReadsWhoSentIt()
    {
        // Arrange: a Notifikation a personlig træner sent (#1118) carries the trainer's account id
        using var gateway = new StubGateway(
            HttpStatusCode.OK,
            """[{"id":"trainer-notification:1:member-1","memberId":"member-1","kind":"TrainerNotification","text":"Husk vand.","occurredAt":"2026-12-09T09:00:00+00:00","sentBy":"5b1e2c3d-4f5a-4b6c-8d7e-9f0a1b2c3d4e"}]""");
        using ServiceProvider services = Services(gateway);

        // Act
        IReadOnlyList<NotificationResponse> notifications = await GetMine(services).ConfigureAwait(false);

        // Assert
        Assert.That(notifications.Single().SentBy, Is.EqualTo("5b1e2c3d-4f5a-4b6c-8d7e-9f0a1b2c3d4e"));
    }

    [Test]
    public async Task SendFromTrainerAsync_PostsTheMemberAndTheTextThroughTheGateway()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, TwoNotifications);
        using ServiceProvider services = Services(gateway);
        var anna = Guid.Parse("7d0f6c1a-2b3c-4d5e-8f90-a1b2c3d4e5f6");

        // Act
        ClientResult<int> result = await services.GetRequiredService<INotificationClient>()
            .SendFromTrainerAsync(anna, "Husk vand.", CancellationToken.None).ConfigureAwait(false);

        // Assert: ok, with the number of members it went to
        using var sent = JsonDocument.Parse(gateway.Body ?? "{}");
        Assert.Multiple(() =>
        {
            Assert.That(gateway.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(gateway.Uri, Is.EqualTo(new Uri("https://gateway.test/api/notification/notifications/from-trainer")));
            Assert.That(sent.RootElement.GetProperty("memberId").GetGuid(), Is.EqualTo(anna));
            Assert.That(sent.RootElement.GetProperty("text").GetString(), Is.EqualTo("Husk vand."));
            Assert.That(result.IsOk, Is.True);
            Assert.That(result.Value, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task SendFromTrainerAsync_ToAll_SendsNoMember()
    {
        // Arrange
        using var gateway = new StubGateway(HttpStatusCode.OK, "[]");
        using ServiceProvider services = Services(gateway);

        // Act
        await services.GetRequiredService<INotificationClient>().SendFromTrainerAsync(memberId: null, "Lukket fredag.", CancellationToken.None).ConfigureAwait(false);

        // Assert
        using var sent = JsonDocument.Parse(gateway.Body ?? "{}");
        Assert.That(sent.RootElement.TryGetProperty("memberId", out JsonElement member) && member.ValueKind != JsonValueKind.Null, Is.False);
    }

    [TestCase(HttpStatusCode.BadRequest, "NotYourMember")]
    [TestCase(HttpStatusCode.BadRequest, "TextTooLong")]
    [TestCase(HttpStatusCode.ServiceUnavailable, "TrainingUnavailable")]
    public async Task SendFromTrainerAsync_OnARefusal_ReturnsTheProblemWithItsCode(HttpStatusCode status, string code)
    {
        // Arrange
        using var gateway = new StubGateway(status, $$"""{"status":{{(int)status}},"code":"{{code}}"}""");
        using ServiceProvider services = Services(gateway);

        // Act
        ClientResult<int> result = await services.GetRequiredService<INotificationClient>()
            .SendFromTrainerAsync(Guid.NewGuid(), "Hej.", CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsOk, Is.False);
            Assert.That(result.Code, Is.EqualTo(code));
        });
    }

    [TestCase(HttpStatusCode.Forbidden)]
    [TestCase(HttpStatusCode.InternalServerError)]
    public async Task SendFromTrainerAsync_OnAnyOtherAnswer_ThrowsNotificationUnavailable(HttpStatusCode status)
    {
        // Arrange
        using var gateway = new StubGateway(status, "{}");
        using ServiceProvider services = Services(gateway);

        // Act & Assert
        await Assert.ThatAsync(
            () => services.GetRequiredService<INotificationClient>().SendFromTrainerAsync(Guid.NewGuid(), "Hej.", CancellationToken.None),
            Throws.TypeOf<NotificationUnavailableException>()).ConfigureAwait(false);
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

        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            if (request.Content is not null)
            {
                Body = await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            }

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
