using System.Collections.Concurrent;
using System.Net;
using MemberPortal.Web.DevTools;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The status service reads <c>/health</c> of every service in <c>DevTools:HealthUrls</c> (#714). The real registration,
/// with a stub handler in place of the services.
/// </summary>
public sealed class ServiceStatusReaderTests
{
    private const string Booking = "https://booking.test/health";
    private const string Identity = "https://identity.test/health";

    [Test]
    public async Task ReadAllAsync_ReadsEachConfiguredHealthUrl()
    {
        // Arrange
        var requested = new ConcurrentBag<Uri?>();
        using var handler = new StubServices((request, _) =>
        {
            requested.Add(request.RequestUri);
            return Answer(HttpStatusCode.OK);
        });
        using ServiceProvider services = Services(handler, ("Booking", Booking), ("Identity", Identity));

        // Act
        IReadOnlyList<ServiceStatus> statuses = await ReadAll(services).ConfigureAwait(false);

        // Assert
        Assert.That(statuses.Select(status => (status.Name, status.IsUp)), Is.EqualTo(new[] { ("Booking", true), ("Identity", true) }));
        Assert.That(requested, Is.EquivalentTo(new[] { new Uri(Booking), new Uri(Identity) }));
    }

    [Test]
    public async Task ReadAllAsync_MeasuresTheResponseTime()
    {
        // Arrange
        var time = new ManualTime();
        using var handler = new StubServices((_, _) =>
        {
            time.Advance(TimeSpan.FromMilliseconds(42));
            return Answer(HttpStatusCode.OK);
        });
        using ServiceProvider services = Services(handler, time, ("Booking", Booking));

        // Act
        IReadOnlyList<ServiceStatus> statuses = await ReadAll(services).ConfigureAwait(false);

        // Assert
        Assert.That(statuses.Single().ResponseTime, Is.EqualTo(TimeSpan.FromMilliseconds(42)));
    }

    [Test]
    public async Task ReadAllAsync_AServiceThatAnswersUnhealthy_IsDownWithItsResponseTime()
    {
        // Arrange
        using var handler = new StubServices((_, _) => Answer(HttpStatusCode.ServiceUnavailable));
        using ServiceProvider services = Services(handler, ("Booking", Booking));

        // Act
        IReadOnlyList<ServiceStatus> statuses = await ReadAll(services).ConfigureAwait(false);

        // Assert
        Assert.That(statuses.Single().IsUp, Is.False);
        Assert.That(statuses.Single().ResponseTime, Is.Not.Null);
    }

    [Test]
    public async Task ReadAllAsync_AServiceThatCannotBeReached_IsDownAndTheOthersAreStillRead()
    {
        // Arrange
        using var handler = new StubServices((request, _) => request.RequestUri == new Uri(Booking)
            ? throw new HttpRequestException("Connection refused")
            : Answer(HttpStatusCode.OK));
        using ServiceProvider services = Services(handler, ("Booking", Booking), ("Identity", Identity));

        // Act
        IReadOnlyList<ServiceStatus> statuses = await ReadAll(services).ConfigureAwait(false);

        // Assert
        Assert.That(
            statuses,
            Has.Exactly(1).EqualTo(new ServiceStatus("Booking", IsUp: false, ResponseTime: null))
                .And.Exactly(1).Matches<ServiceStatus>(status => status is { Name: "Identity", IsUp: true }));
    }

    [Test]
    public async Task ReadAllAsync_AServiceThatDoesNotAnswerInTime_IsDown()
    {
        // Arrange: a short timeout in place of the two seconds, so the test doesn't wait for them
        using var handler = new StubServices((_, cancellationToken) => Never(cancellationToken));
        using var http = new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromMilliseconds(50) };
        var reader = new ServiceStatusReader(http, Configuration(("Booking", Booking)), TimeProvider.System);

        // Act
        IReadOnlyList<ServiceStatus> statuses = await reader.ReadAllAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(statuses.Single(), Is.EqualTo(new ServiceStatus("Booking", IsUp: false, ResponseTime: null)));
    }

    [TestCase("")]
    [TestCase("booking-svc")]
    [TestCase("/health")]
    [TestCase("ftp://booking.test/health")]
    public async Task ReadAllAsync_AnAddressThatIsNoWebAddress_IsDownWithoutARequest(string address)
    {
        // Arrange
        int requests = 0;
        using var handler = new StubServices((_, _) =>
        {
            Interlocked.Increment(ref requests);
            return Answer(HttpStatusCode.OK);
        });
        using ServiceProvider services = Services(handler, ("Booking", address));

        // Act
        IReadOnlyList<ServiceStatus> statuses = await ReadAll(services).ConfigureAwait(false);

        // Assert
        Assert.That(statuses.Single(), Is.EqualTo(new ServiceStatus("Booking", IsUp: false, ResponseTime: null)));
        Assert.That(requests, Is.Zero);
    }

    [Test]
    public async Task ReadAllAsync_ReadsTheVersionFromTheHealthAnswer()
    {
        // Arrange
        using var handler = new StubServices((_, _) => Answer(HttpStatusCode.OK, """{"status":"Healthy","version":"0.4.2"}"""));
        using ServiceProvider services = Services(handler, ("Booking", Booking));

        // Act
        IReadOnlyList<ServiceStatus> statuses = await ReadAll(services).ConfigureAwait(false);

        // Assert
        Assert.That(statuses.Single().Version, Is.EqualTo("0.4.2"));
    }

    [Test]
    public async Task ReadAllAsync_AnUnhealthyAnswer_CarriesItsVersion()
    {
        // Arrange: a 503 from the service still names the version that is running
        using var handler = new StubServices((_, _) => Answer(HttpStatusCode.ServiceUnavailable, """{"status":"Unhealthy","version":"0.4.2"}"""));
        using ServiceProvider services = Services(handler, ("Notification", Booking));

        // Act
        IReadOnlyList<ServiceStatus> statuses = await ReadAll(services).ConfigureAwait(false);

        // Assert
        Assert.That(statuses.Single().IsUp, Is.False);
        Assert.That(statuses.Single().Version, Is.EqualTo("0.4.2"));
    }

    [Test]
    public async Task ReadAllAsync_AnAnswerThatIsNotJson_IsUpWithoutAVersion()
    {
        // Arrange: the gateway answers "ok", without a version
        using var handler = new StubServices((_, _) => Answer(HttpStatusCode.OK, "ok"));
        using ServiceProvider services = Services(handler, ("Gateway", Booking));

        // Act
        IReadOnlyList<ServiceStatus> statuses = await ReadAll(services).ConfigureAwait(false);

        // Assert
        Assert.That(statuses.Single().IsUp, Is.True);
        Assert.That(statuses.Single().Version, Is.Null);
    }

    [Test]
    public async Task ReadAllAsync_ReadsAllServicesAtTheSameTime()
    {
        // Arrange: no service answers before both are asked, so reading one after the other would time out
        int requests = 0;
        var bothAsked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var handler = new StubServices(async (_, cancellationToken) =>
        {
            if (Interlocked.Increment(ref requests) == 2)
            {
                bothAsked.SetResult();
            }

            await bothAsked.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using ServiceProvider services = Services(handler, ("Booking", Booking), ("Identity", Identity));

        // Act
        IReadOnlyList<ServiceStatus> statuses = await ReadAll(services).ConfigureAwait(false);

        // Assert
        Assert.That(statuses.Count(status => status.IsUp), Is.EqualTo(2));
    }

    [Test]
    public void ReadAllAsync_WhenTheCallerCancels_IsCanceled()
    {
        // Arrange
        using var handler = new StubServices((_, cancellationToken) => Never(cancellationToken));
        using ServiceProvider services = Services(handler, ("Booking", Booking));
        using var caller = new CancellationTokenSource();
        IServiceStatusReader reader = services.GetRequiredService<IServiceStatusReader>();
        Task<IReadOnlyList<ServiceStatus>> read = reader.ReadAllAsync(caller.Token);

        // Act
        caller.Cancel();

        // Assert
        Assert.That(async () => await read.ConfigureAwait(false), Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public void AddServiceStatusReader_GivesEachReadTwoSeconds()
    {
        // Arrange
        using var handler = new StubServices((_, _) => Answer(HttpStatusCode.OK));
        using ServiceProvider services = Services(handler);

        // Act
        using HttpClient http = services.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(IServiceStatusReader));

        // Assert
        Assert.That(http.Timeout, Is.EqualTo(TimeSpan.FromSeconds(2)));
    }

    private static Task<HttpResponseMessage> Answer(HttpStatusCode status, string? body = null)
    {
        var response = new HttpResponseMessage(status);
        if (body is not null)
        {
            response.Content = new StringContent(body);
        }

        return Task.FromResult(response);
    }

    // A service that never answers: the task ends only when the request is canceled
    private static async Task<HttpResponseMessage> Never(CancellationToken cancellationToken)
    {
        var never = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        return await never.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static Task<IReadOnlyList<ServiceStatus>> ReadAll(ServiceProvider services)
    {
        return services.GetRequiredService<IServiceStatusReader>().ReadAllAsync(CancellationToken.None);
    }

    private static IConfiguration Configuration(params (string Name, string Address)[] healthUrls)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(healthUrls.Select(url => KeyValuePair.Create($"DevTools:HealthUrls:{url.Name}", (string?)url.Address)))
            .Build();
    }

    private static ServiceProvider Services(StubServices handler, params (string Name, string Address)[] healthUrls)
    {
        return Services(handler, TimeProvider.System, healthUrls);
    }

    private static ServiceProvider Services(StubServices handler, TimeProvider time, params (string Name, string Address)[] healthUrls)
    {
        var services = new ServiceCollection();
        services.AddSingleton(Configuration(healthUrls));
        services.AddSingleton(time);
        services.AddServiceStatusReader();
        services.AddHttpClient(nameof(IServiceStatusReader)).ConfigurePrimaryHttpMessageHandler(() => handler);
        return services.BuildServiceProvider();
    }

    private sealed class StubServices(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return answer(request, cancellationToken);
        }
    }

    // A clock that moves only when the test moves it
    private sealed class ManualTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp()
        {
            return _ticks;
        }

        public void Advance(TimeSpan duration)
        {
            _ticks += duration.Ticks;
        }
    }
}
