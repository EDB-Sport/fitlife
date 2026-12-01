using BookingService.Application;

namespace BookingService.Jobs;

/// <summary>
/// Frees the seats of the cancelled memberships that have ended, once an hour (#913): <see cref="EndCancelledMembershipsHandler"/>
/// in a scope of its own per run. It runs when <c>MembershipEnd:Enabled</c> is true. A run that fails is logged, and the next run
/// tries again: what failed is still stored.
/// </summary>
public sealed partial class MembershipEndJob : BackgroundService
{
    /// <summary>How often the job runs. A membership ends at the turn of a day, so an hour is soon enough.</summary>
    internal static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _clock;
    private readonly ILogger<MembershipEndJob> _logger;

    /// <summary>Creates the job.</summary>
    /// <param name="scopes">Gives each run its own repositories.</param>
    /// <param name="clock">Paces the runs.</param>
    /// <param name="logger">Logs how many memberships ended.</param>
    public MembershipEndJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<MembershipEndJob> logger)
    {
        _scopes = scopes;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>One run: frees the seats of every cancelled membership that has ended.</summary>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <returns>A task that completes when the run is done.</returns>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = _scopes.CreateScope();
        int ended = await scope.ServiceProvider.GetRequiredService<EndCancelledMembershipsHandler>().HandleAsync(cancellationToken).ConfigureAwait(false);
        if (ended > 0)
        {
            LogEnded(ended);
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, _clock);
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException) // a failed run must not stop the service
            {
                LogRunFailed(exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Freed the seats after the last training day of {Ended} cancelled memberships")]
    private partial void LogEnded(int ended);

    [LoggerMessage(Level = LogLevel.Error, Message = "The membership end run failed. The job tries again on the next run")]
    private partial void LogRunFailed(Exception exception);
}
