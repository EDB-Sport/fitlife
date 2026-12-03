using FitLife.Correlation;
using FitLife.Messaging;
using MembershipService.Application;
using Microsoft.Extensions.Options;

namespace MembershipService.Jobs;

/// <summary>
/// Publishes the integration events saved with the memberships and removes each one once RabbitMQ has taken it (#1032, the
/// transactional outbox pattern, as Booking's since #980). It runs at start and then every <see cref="PendingEventsOptions.Interval"/>.
/// While RabbitMQ is down the events stay, and the next run publishes them, in order. A publish can happen twice (taken, then
/// the removal fails): the event keeps its id as the message id, and every consumer is idempotent.
/// </summary>
public sealed partial class PendingEventsJob : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IEventPublisher _events;
    private readonly TimeSpan _interval;
    private readonly TimeProvider _clock;
    private readonly ILogger<PendingEventsJob> _logger;
    private readonly SemaphoreSlim _oneRunAtATime = new(1, 1);

    /// <summary>Creates the job.</summary>
    /// <param name="scopes">Gives each run its own repository.</param>
    /// <param name="events">The RabbitMQ publisher.</param>
    /// <param name="options">The interval.</param>
    /// <param name="clock">Paces the runs.</param>
    /// <param name="logger">Logs a run that couldn't publish.</param>
    public PendingEventsJob(IServiceScopeFactory scopes, IEventPublisher events, IOptions<PendingEventsOptions> options, TimeProvider clock, ILogger<PendingEventsJob> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _scopes = scopes;
        _events = events;
        _interval = options.Value.Interval;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>One run: publishes the pending events in order, and stops at the first that RabbitMQ doesn't take.</summary>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <returns>A task that completes when the run has finished.</returns>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        // One run at a time, so a test's run and the timer's never publish the same event twice
        await _oneRunAtATime.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using IServiceScope scope = _scopes.CreateScope();
            IPendingEventRepository pendingEvents = scope.ServiceProvider.GetRequiredService<IPendingEventRepository>();
            foreach (PendingEvent pendingEvent in await pendingEvents.ListAsync(cancellationToken).ConfigureAwait(false))
            {
                if (!await TryPublishAsync(pendingEvent, cancellationToken).ConfigureAwait(false))
                {
                    return;
                }

                await pendingEvents.RemoveAsync(pendingEvent.Id, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _oneRunAtATime.Release();
        }
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        _oneRunAtATime.Dispose();
        base.Dispose();
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval, _clock);
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException) // MongoDB down must not stop the service
            {
                LogRunFailed(exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    private async Task<bool> TryPublishAsync(PendingEvent pendingEvent, CancellationToken cancellationToken)
    {
        // The request that saved it is gone: its correlation ID comes from the saved event (#19)
        IDisposable? correlation = null;
        if (pendingEvent.CorrelationId is { } id)
        {
            correlation = CorrelationContext.Begin(_logger, id);
        }

        using (correlation)
        {
            return await PublishAsync(pendingEvent, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<bool> PublishAsync(PendingEvent pendingEvent, CancellationToken cancellationToken)
    {
        try
        {
            await MembershipEvents.PublishAsync(_events, pendingEvent, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException) // RabbitMQ down: the event stays
        {
            LogNotPublished(pendingEvent.RoutingKey, pendingEvent.Id, exception);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "RabbitMQ didn't take {RoutingKey} {PendingEventId}; it stays saved and the next run publishes it")]
    private partial void LogNotPublished(string routingKey, Guid pendingEventId, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The run that publishes the saved events failed. The job tries again on the next run")]
    private partial void LogRunFailed(Exception exception);
}
