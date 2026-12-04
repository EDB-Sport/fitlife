extern alias booking;

using System.Collections.Concurrent;
using booking::BookingService.Application;
using booking::BookingService.Repositories;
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
    private readonly ConcurrentDictionary<Guid, TaskCompletionSource> _cancelledMemberships = new();

    /// <summary>The member behind every account.</summary>
    public Guid MemberId { get; } = Guid.NewGuid();

    /// <summary>Completes when Booking has stored the member's cancelled membership (#913), so a test needn't sleep.</summary>
    /// <param name="memberId">The member.</param>
    /// <returns>A task that completes when it is stored.</returns>
    public Task CancelledMembershipStoredAsync(Guid memberId)
    {
        return SignalOf(memberId).Task;
    }

    /// <summary>Starts the host and waits until its queues for Membership's events are bound, so no published event is missed.</summary>
    /// <param name="timeout">How long to wait.</param>
    /// <returns>A task that completes when it consumes.</returns>
    public Task StartConsumingMembershipEventsAsync(TimeSpan timeout)
    {
        CreateClient().Dispose(); // starts the host; the consumers bind their queues in the background
        return Task.WhenAll(
            ConsumingAsync<MembershipPaused>(),
            ConsumingAsync<MembershipCancelled>(),
            ConsumingAsync<PaymentDeadlinePassed>()).WaitAsync(timeout);
    }

    private TaskCompletionSource SignalOf(Guid memberId)
    {
        return _cancelledMemberships.GetOrAdd(memberId, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
    }

    private Task ConsumingAsync<TEvent>()
        where TEvent : IIntegrationEvent
    {
        return Services.GetServices<IHostedService>().OfType<RabbitMqEventConsumer<TEvent>>().Single().Consuming;
    }

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseContainers($"booking-{Guid.NewGuid():N}");
        builder.UseSetting("Seed:Enabled", "false");
        builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IMembershipClient>(new ActiveMember(MemberId)));
            services.Replace(ServiceDescriptor.Scoped<ICancelledMembershipRepository>(provider =>
                new SignalsStore(ActivatorUtilities.CreateInstance<CancelledMembershipRepository>(provider), this)));
        });
    }

    private sealed class SignalsStore(ICancelledMembershipRepository inner, BookingHost host) : ICancelledMembershipRepository
    {
        public async Task SaveAsync(CancelledMembership cancelledMembership, CancellationToken cancellationToken)
        {
            await inner.SaveAsync(cancelledMembership, cancellationToken).ConfigureAwait(false);
            host.SignalOf(cancelledMembership.MemberId).TrySetResult();
        }

        public Task WithdrawAsync(Guid memberId, DateTimeOffset withdrawnAt, CancellationToken cancellationToken)
        {
            return inner.WithdrawAsync(memberId, withdrawnAt, cancellationToken);
        }

        public Task<IReadOnlyList<CancelledMembership>> ListEndedAsync(DateOnly today, CancellationToken cancellationToken)
        {
            return inner.ListEndedAsync(today, cancellationToken);
        }

        public Task RemoveAsync(Guid memberId, CancellationToken cancellationToken)
        {
            return inner.RemoveAsync(memberId, cancellationToken);
        }
    }

    private sealed class ActiveMember(Guid memberId) : IMembershipClient
    {
        public Task<MemberLookup> FindMemberAsync(Guid accountId, string bearerToken, CancellationToken cancellationToken)
        {
            return Task.FromResult(MemberLookup.Found(memberId, isActive: true));
        }
    }
}
