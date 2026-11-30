extern alias booking;

using booking::BookingService.Application;
using FitLife.Messaging;
using FitLife.Messaging.Events;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace FitLife.Flows.IntegrationTests;

/// <summary>BookingService on the flow tests' containers. Only Membership is faked: it says every account is an active member.</summary>
internal sealed class BookingHost : WebApplicationFactory<booking::Program>
{
    /// <summary>The member behind every account.</summary>
    public Guid MemberId { get; } = Guid.NewGuid();

    /// <summary>Starts the host and waits until its queue for Membership's pause is bound, so no published event is missed (#700).</summary>
    /// <param name="timeout">How long to wait.</param>
    /// <returns>A task that completes when it consumes.</returns>
    public Task StartConsumingAsync(TimeSpan timeout)
    {
        CreateClient().Dispose(); // starts the host; the consumer binds its queue in the background
        return Services.GetServices<IHostedService>().OfType<RabbitMqEventConsumer<MembershipPaused>>().Single().Consuming.WaitAsync(timeout);
    }

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseContainers($"booking-{Guid.NewGuid():N}");
        builder.UseSetting("Seed:Enabled", "false");
        builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IMembershipClient>(new ActiveMember(MemberId))));
    }

    private sealed class ActiveMember(Guid memberId) : IMembershipClient
    {
        public Task<MemberLookup> FindMemberAsync(Guid accountId, string bearerToken, CancellationToken cancellationToken)
        {
            return Task.FromResult(MemberLookup.Found(memberId, isActive: true));
        }
    }
}
