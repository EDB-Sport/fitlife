using MembershipService.Application;

namespace MembershipService.Jobs;

/// <summary>
/// Runs the monthly charge once an hour (UC18, #753); <see cref="ChargeMonthlyFeeHandler"/> does nothing unless a charge is
/// due, so a restart on the first day of a month catches up. It runs when <c>MonthlyCharge:Enabled</c> is true. A run that
/// fails is logged, and the next run tries again.
/// </summary>
public sealed partial class MonthlyChargeJob : BackgroundService
{
    /// <summary>How often the job runs.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _clock;
    private readonly ILogger<MonthlyChargeJob> _logger;

    /// <summary>Creates the job.</summary>
    /// <param name="scopes">Gives each run its own handler.</param>
    /// <param name="clock">Paces the runs.</param>
    /// <param name="logger">Logs a run that failed.</param>
    public MonthlyChargeJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<MonthlyChargeJob> logger)
    {
        _scopes = scopes;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>One run: charges what is due today.</summary>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <returns>A task.</returns>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = _scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ChargeMonthlyFeeHandler>().HandleAsync(cancellationToken).ConfigureAwait(false);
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
            catch (TimeoutException exception)
            {
                LogMongoDbNotReady(exception);
            }
            catch (Exception exception) when (exception is not OperationCanceledException) // a failed run must not stop the service
            {
                LogRunFailed(exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "MongoDB isn't ready, so the monthly charge didn't finish this run")]
    private partial void LogMongoDbNotReady(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The monthly charge run failed. The job tries again on the next run")]
    private partial void LogRunFailed(Exception exception);
}
