extern alias notification;

using FitLife.Messaging;
using FitLife.Messaging.Events;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FitLife.Flows.IntegrationTests;

/// <summary>NotificationService on the flow tests' containers, nothing faked.</summary>
internal sealed class NotificationHost : WebApplicationFactory<notification::Program>
{
    /// <summary>Its log lines: a notification is logged once it is stored.</summary>
    public WaitingLoggerProvider Logs { get; } = new();

    /// <summary>Starts the host and waits until its queues for Booking's events are bound, so no published event is missed.</summary>
    /// <param name="timeout">How long to wait.</param>
    /// <returns>A task that completes when it consumes.</returns>
    public Task StartConsumingAsync(TimeSpan timeout)
    {
        CreateClient().Dispose(); // starts the host; the consumers bind their queues in the background
        return Task.WhenAll(
            ConsumingAsync<ReservationMade>(),
            ConsumingAsync<ReservationCancelled>(),
            ConsumingAsync<ClassSessionCancelled>(),
            ConsumingAsync<ClassSessionChanged>()).WaitAsync(timeout);
    }

    /// <summary>Starts the host and waits until its queues for Membership's events are bound, so no published event is missed.</summary>
    /// <param name="timeout">How long to wait.</param>
    /// <returns>A task that completes when it consumes.</returns>
    public Task StartConsumingMembershipEventsAsync(TimeSpan timeout)
    {
        CreateClient().Dispose(); // starts the host; the consumers bind their queues in the background
        return Task.WhenAll(
            ConsumingAsync<PaymentFailed>(),
            ConsumingAsync<MembershipPaused>(),
            ConsumingAsync<MembershipCancelled>(),
            ConsumingAsync<PaymentDeadlinePassed>()).WaitAsync(timeout);
    }

    private Task ConsumingAsync<TEvent>()
        where TEvent : IIntegrationEvent
    {
        return Services.GetServices<IHostedService>().OfType<RabbitMqEventConsumer<TEvent>>().Single().Consuming;
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            Logs.Dispose();
        }
    }

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseContainers($"notification-{Guid.NewGuid():N}");
        builder.ConfigureServices(services => services.AddSingleton<ILoggerProvider>(Logs));
    }
}
