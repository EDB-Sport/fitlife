using System.Collections.Concurrent;
using System.Net;
using System.Text;
using MemberPortal.Web.DevTools;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MemberPortal.Web.Tests;

/// <summary>
/// The status page's queue reader asks RabbitMQ's management API for each queue's counts (#715). The real
/// registration, with a stub handler in place of RabbitMQ.
/// </summary>
public sealed class QueueStatusReaderTests
{
    private const string QueuesAddress = "http://rabbitmq:15672/api/queues";
    private const string Username = "fitlife";
    private const string Password = "change-me-rabbitmq";

    [Test]
    public async Task ReadAllAsync_ReadsTheQueuesFromTheManagementApiWithTheCredentials()
    {
        // Arrange
        var requests = new ConcurrentQueue<(HttpMethod Method, Uri? Address, string? Authorization)>();
        using var handler = new StubRabbitMq((request, _) =>
        {
            requests.Enqueue((request.Method, request.RequestUri, request.Headers.Authorization?.ToString()));
            return Answer(HttpStatusCode.OK, "[]");
        });
        using ServiceProvider services = Services(handler);

        // Act
        await ReadAll(services).ConfigureAwait(false);

        // Assert: exactly the queue list, with a GET, and never the `get` call that removes messages
        string credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Username}:{Password}"));
        Assert.That(
            requests,
            Is.EqualTo(new[] { (HttpMethod.Get, new Uri(QueuesAddress), (string?)$"Basic {credentials}") }));
    }

    [Test]
    public async Task ReadAllAsync_ReturnsEachQueuesNameMessagesAndConsumers()
    {
        // Arrange
        const string Queues = """
            [
              { "name": "booking.reservation-made", "messages": 3, "consumers": 1 },
              { "name": "notification.reservation-made", "messages": 0, "consumers": 2 }
            ]
            """;
        using var handler = new StubRabbitMq((_, _) => Answer(HttpStatusCode.OK, Queues));
        using ServiceProvider services = Services(handler);

        // Act
        IReadOnlyList<QueueStatus>? queues = await ReadAll(services).ConfigureAwait(false);

        // Assert
        Assert.That(queues, Is.EqualTo(new[]
        {
            new QueueStatus("booking.reservation-made", Messages: 3, Consumers: 1),
            new QueueStatus("notification.reservation-made", Messages: 0, Consumers: 2),
        }));
    }

    [Test]
    public async Task ReadAllAsync_WhenRabbitMqCannotBeReached_IsNotAvailable()
    {
        // Arrange
        using var handler = new StubRabbitMq((_, _) => throw new HttpRequestException("Connection refused"));
        using ServiceProvider services = Services(handler);

        // Act
        IReadOnlyList<QueueStatus>? queues = await ReadAll(services).ConfigureAwait(false);

        // Assert
        Assert.That(queues, Is.Null);
    }

    [Test]
    public async Task ReadAllAsync_WhenTheManagementApiAnswersWithAnError_IsNotAvailable()
    {
        // Arrange: e.g. 401 when the credentials are wrong
        using var handler = new StubRabbitMq((_, _) => Answer(HttpStatusCode.Unauthorized, "{}"));
        using ServiceProvider services = Services(handler);

        // Act
        IReadOnlyList<QueueStatus>? queues = await ReadAll(services).ConfigureAwait(false);

        // Assert
        Assert.That(queues, Is.Null);
    }

    [Test]
    public async Task ReadAllAsync_AnAnswerThatIsNotTheQueueList_IsNotAvailable()
    {
        // Arrange
        using var handler = new StubRabbitMq((_, _) => Answer(HttpStatusCode.OK, "not json"));
        using ServiceProvider services = Services(handler);

        // Act
        IReadOnlyList<QueueStatus>? queues = await ReadAll(services).ConfigureAwait(false);

        // Assert
        Assert.That(queues, Is.Null);
    }

    [TestCase("")]
    [TestCase("rabbitmq:15672/api/queues")]
    [TestCase("ftp://rabbitmq/api/queues")]
    public async Task ReadAllAsync_AnAddressThatIsNoWebAddress_IsNotAvailableWithoutARequest(string address)
    {
        // Arrange
        int requests = 0;
        using var handler = new StubRabbitMq((_, _) =>
        {
            Interlocked.Increment(ref requests);
            return Answer(HttpStatusCode.OK, "[]");
        });
        using ServiceProvider services = Services(handler, address);

        // Act
        IReadOnlyList<QueueStatus>? queues = await ReadAll(services).ConfigureAwait(false);

        // Assert
        Assert.That(queues, Is.Null);
        Assert.That(requests, Is.Zero);
    }

    [Test]
    public async Task ReadAllAsync_WhenTheManagementApiDoesNotAnswerInTime_IsNotAvailable()
    {
        // Arrange: a short timeout in place of the two seconds, so the test doesn't wait for them
        using var handler = new StubRabbitMq((_, cancellationToken) => Never(cancellationToken));
        using var http = new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromMilliseconds(50) };
        var reader = new QueueStatusReader(http, Configuration(QueuesAddress));

        // Act
        IReadOnlyList<QueueStatus>? queues = await reader.ReadAllAsync(CancellationToken.None).ConfigureAwait(false);

        // Assert
        Assert.That(queues, Is.Null);
    }

    [Test]
    public void ReadAllAsync_WhenTheCallerCancels_IsCanceled()
    {
        // Arrange
        using var handler = new StubRabbitMq((_, cancellationToken) => Never(cancellationToken));
        using ServiceProvider services = Services(handler);
        using var caller = new CancellationTokenSource();
        IQueueStatusReader reader = services.GetRequiredService<IQueueStatusReader>();
        Task<IReadOnlyList<QueueStatus>?> read = reader.ReadAllAsync(caller.Token);

        // Act
        caller.Cancel();

        // Assert
        Assert.That(async () => await read.ConfigureAwait(false), Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public void AddQueueStatusReader_GivesTheReadTwoSeconds()
    {
        // Arrange
        using var handler = new StubRabbitMq((_, _) => Answer(HttpStatusCode.OK, "[]"));
        using ServiceProvider services = Services(handler);

        // Act
        using HttpClient http = services.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(IQueueStatusReader));

        // Assert
        Assert.That(http.Timeout, Is.EqualTo(TimeSpan.FromSeconds(2)));
    }

    private static Task<HttpResponseMessage> Answer(HttpStatusCode status, string body)
    {
        return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }

    // RabbitMQ that never answers: the task ends only when the request is canceled
    private static async Task<HttpResponseMessage> Never(CancellationToken cancellationToken)
    {
        var never = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        return await never.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static Task<IReadOnlyList<QueueStatus>?> ReadAll(ServiceProvider services)
    {
        return services.GetRequiredService<IQueueStatusReader>().ReadAllAsync(CancellationToken.None);
    }

    private static IConfiguration Configuration(string address)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new[]
            {
                KeyValuePair.Create(QueueStatusReader.QueuesUrlConfigurationKey, (string?)address),
                KeyValuePair.Create(QueueStatusReader.UsernameConfigurationKey, (string?)Username),
                KeyValuePair.Create(QueueStatusReader.PasswordConfigurationKey, (string?)Password),
            })
            .Build();
    }

    private static ServiceProvider Services(StubRabbitMq handler, string? address = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(Configuration(address ?? QueuesAddress));
        services.AddQueueStatusReader();
        services.AddHttpClient(nameof(IQueueStatusReader)).ConfigurePrimaryHttpMessageHandler(() => handler);
        return services.BuildServiceProvider();
    }

    private sealed class StubRabbitMq(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return answer(request, cancellationToken);
        }
    }
}
