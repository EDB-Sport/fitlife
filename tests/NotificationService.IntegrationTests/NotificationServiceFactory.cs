using System.Globalization;
using FitLife.Messaging;
using FitLife.Messaging.Events;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NotificationService.Clients;

namespace NotificationService.IntegrationTests;

/// <summary>NotificationService in memory, connected to the test run's RabbitMQ and MongoDB (<see cref="TestInfrastructure"/>).</summary>
/// <param name="logs">An extra logger provider, for tests that read the log lines; null for none.</param>
public sealed class NotificationServiceFactory(ILoggerProvider? logs = null) : WebApplicationFactory<Program>
{
    /// <summary>Gets what Membership answers; <c>GET /notifications/mine</c> asks it who the token's account is (#1028).</summary>
    internal FakeMembershipClient Membership { get; } = new();

    /// <summary>Gets what Training answers; <c>POST /notifications/from-trainer</c> asks it who the trainer's members are (#1118).</summary>
    internal FakeTrainingClient Training { get; } = new();

    /// <summary>
    /// Waits until the service consumes every event it subscribes to, as /health requires (#647). Start the host first, e.g. with
    /// <c>CreateClient()</c>.
    /// </summary>
    /// <returns>A task that completes when every consumer's queue is bound.</returns>
    public Task WaitUntilConsumingAsync()
    {
        return Task.WhenAll(Consumers()).WaitAsync(TimeSpan.FromSeconds(30));
    }

    /// <summary>The <c>Consuming</c> task of every <see cref="RabbitMqEventConsumer{TEvent}"/> the host runs, one per event (#647).</summary>
    /// <returns>One task per consumer; it completes when that consumer's queue is bound.</returns>
    public IReadOnlyList<Task> Consumers()
    {
        return Services.GetServices<IHostedService>()
            .Where(service => service.GetType().IsGenericType && service.GetType().GetGenericTypeDefinition() == typeof(RabbitMqEventConsumer<>))
            .Select(consumer => consumer.GetType().GetProperty(nameof(RabbitMqEventConsumer<ReservationMade>.Consuming))?.GetValue(consumer) as Task
                ?? throw new InvalidOperationException($"{consumer.GetType()} has no Consuming task."))
            .ToList();
    }

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var rabbitMq = new Uri(TestInfrastructure.RabbitMq.GetConnectionString());
        string[] rabbitMqUser = rabbitMq.UserInfo.Split(':');
        var mongoDb = new Uri(TestInfrastructure.MongoDb.GetConnectionString());
        string[] mongoDbUser = mongoDb.UserInfo.Split(':');

        builder
            .UseSetting("RabbitMq:HostName", rabbitMq.Host)
            .UseSetting("RabbitMq:Port", rabbitMq.Port.ToString(CultureInfo.InvariantCulture))
            .UseSetting("RabbitMq:UserName", rabbitMqUser[0])
            .UseSetting("RabbitMq:Password", rabbitMqUser[1])
            .UseSetting("MongoDb:Host", mongoDb.Host)
            .UseSetting("MongoDb:Port", mongoDb.Port.ToString(CultureInfo.InvariantCulture))
            .UseSetting("MongoDb:Username", mongoDbUser[0])
            .UseSetting("MongoDb:Password", mongoDbUser[1])
            // The container's user is MongoDB's root user; in compose it is notification-svc in its own database.
            // The key is the one every service uses (#307)
            .UseSetting("MongoDb:AuthSource", "admin");

        // Membership is not part of this stack: the fake answers the lookup behind GET /notifications/mine (#1028)
        // Training is not part of it either: the fake answers who a trainer's members are, for POST /notifications/from-trainer (#1118)
        builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IMembershipClient>(Membership));
            services.Replace(ServiceDescriptor.Singleton<ITrainingClient>(Training));
        });
        if (logs is not null)
        {
            builder.ConfigureServices(services => services.AddSingleton(logs));
        }
    }
}
