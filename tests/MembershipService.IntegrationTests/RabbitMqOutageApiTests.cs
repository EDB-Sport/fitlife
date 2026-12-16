using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FitLife.Health;
using FitLife.Messaging;
using FitLife.Messaging.Events;
using MembershipService.Application;
using MembershipService.Jobs;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace MembershipService.IntegrationTests;

/// <summary>
/// A RabbitMQ outage loses no event of Membership's (#1032): the pause and its <c>MembershipPaused</c> are stored together, and
/// <see cref="PendingEventsJob"/> publishes the event once RabbitMQ takes it again, once, and then removes it.
/// </summary>
public sealed class RabbitMqOutageApiTests
{
    private static readonly Uri PauseUri = new("/members/me/pause", UriKind.Relative);

    private readonly MongoDbFixture _mongo;
    private readonly MembershipFactory _factory;
    private readonly FakeTimeProvider _clock = new(TimeProvider.System.GetUtcNow());

    public RabbitMqOutageApiTests()
    {
        _mongo = new MongoDbFixture();
        _factory = new MembershipFactory(_mongo);
    }

    private DateOnly Today => DanishDate.Today(_clock); // Membership's today is the Danish date (#1295)

    // A pause covers whole calendar months, from next month at the earliest (#1108)
    private DateOnly NextMonth => new DateOnly(Today.Year, Today.Month, 1).AddMonths(1);

    private DateOnly LastDayOfNextMonth => NextMonth.AddMonths(1).AddDays(-1);

    [OneTimeSetUp]
    public async Task StartMongoDb()
    {
        await _mongo.StartAsync().ConfigureAwait(false);
    }

    [OneTimeTearDown]
    public async Task Stop()
    {
        await _factory.DisposeAsync().ConfigureAwait(false);
        await _mongo.DisposeAsync().ConfigureAwait(false);
    }

    [Test]
    public async Task Pause_WhileRabbitMqIsDown_IsPublishedOnceRabbitMqIsUpAgain()
    {
        // Arrange: RabbitMQ is down while the member pauses, and through one run of the job
        var events = new RecordingEventPublisher();
        await using WebApplicationFactory<Program> app = App(events);
        using HttpClient client = ClientFor(app);
        Guid memberId = await JoinAsync(client).ConfigureAwait(false);
        DateOnly from = NextMonth;
        DateOnly to = LastDayOfNextMonth;
        events.Failure = new InvalidOperationException("RabbitMQ is down.");
        using HttpResponseMessage paused = await PauseAsync(client, from, to).ConfigureAwait(false);
        await PublishPendingEventsAsync(app).ConfigureAwait(false);

        // Act: RabbitMQ is back
        events.Failure = null;
        await PublishPendingEventsAsync(app).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(paused.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(events.Published, Is.EqualTo(new object[] { new MembershipPaused(memberId.ToString(), from, to) }));
        });
    }

    [Test]
    public async Task PendingEvent_OncePublished_IsRemovedAndNotPublishedAgain()
    {
        // Arrange
        var events = new RecordingEventPublisher();
        await using WebApplicationFactory<Program> app = App(events);
        using HttpClient client = ClientFor(app);
        Guid memberId = await JoinAsync(client).ConfigureAwait(false);
        using HttpResponseMessage paused = await PauseAsync(client, NextMonth, LastDayOfNextMonth).ConfigureAwait(false);
        await PublishPendingEventsAsync(app).ConfigureAwait(false);

        // Act: the next run finds nothing left
        await PublishPendingEventsAsync(app).ConfigureAwait(false);

        // Assert
        using IServiceScope scope = app.Services.CreateScope();
        IReadOnlyList<PendingEvent> pending = await scope.ServiceProvider.GetRequiredService<IPendingEventRepository>()
            .ListAsync(CancellationToken.None).ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(events.Published.OfType<MembershipPaused>().Count(paused => string.Equals(paused.MemberId, memberId.ToString(), StringComparison.Ordinal)), Is.EqualTo(1));
            Assert.That(pending, Is.Empty);
        });
    }

    // The job's own timer waits an hour, so only the test's runs publish
    private WebApplicationFactory<Program> App(IEventPublisher events)
    {
        return _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("PendingEvents:Interval", "01:00:00");
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(_clock);
                services.AddSingleton(events);
            });
        });
    }

    private static Task PublishPendingEventsAsync(WebApplicationFactory<Program> app)
    {
        return app.Services.GetRequiredService<PendingEventsJob>().RunOnceAsync(CancellationToken.None);
    }

    private static HttpClient ClientFor(WebApplicationFactory<Program> app)
    {
        HttpClient client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.For(TestTokens.NewAccountId()));
        return client;
    }

    private static async Task<Guid> JoinAsync(HttpClient client)
    {
        using HttpResponseMessage joined = await client.PostAsync(new Uri("/members", UriKind.Relative), content: null).ConfigureAwait(false);
        Assert.That(joined.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Api.MemberResponse? member = await joined.Content.ReadFromJsonAsync<Api.MemberResponse>(JsonOptions).ConfigureAwait(false);
        return member?.MemberId ?? throw new InvalidOperationException("Joining answered no member id.");
    }

    private static Task<HttpResponseMessage> PauseAsync(HttpClient client, DateOnly from, DateOnly to)
    {
        return client.PutAsJsonAsync(PauseUri, new { from = Iso(from), to = Iso(to) });
    }

    private static string Iso(DateOnly day)
    {
        return day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static readonly System.Text.Json.JsonSerializerOptions JsonOptions = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };
}
