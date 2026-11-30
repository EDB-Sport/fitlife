using MembershipService.Application;

namespace MembershipService.Jobs;

/// <summary>
/// Announces passed payment deadlines once an hour (#863); <see cref="AnnouncePaymentDeadlinesHandler"/> announces each
/// one once, so a restart catches up. It runs when <c>PaymentDeadline:Enabled</c> is true. A run that fails is logged, and
/// the next run tries again.
/// </summary>
public sealed partial class PaymentDeadlineJob : BackgroundService
{
    /// <summary>How often the job runs.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _clock;
    private readonly ILogger<PaymentDeadlineJob> _logger;

    /// <summary>Creates the job.</summary>
    /// <param name="scopes">Gives each run its own handler.</param>
    /// <param name="clock">Paces the runs.</param>
    /// <param name="logger">Logs a run that failed.</param>
    public PaymentDeadlineJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<PaymentDeadlineJob> logger)
    {
        _scopes = scopes;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>One run: announces every passed payment deadline not announced yet.</summary>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <returns>A task.</returns>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = _scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AnnouncePaymentDeadlinesHandler>().HandleAsync(cancellationToken).ConfigureAwait(false);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "MongoDB isn't ready, so the payment deadline run didn't finish")]
    private partial void LogMongoDbNotReady(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The payment deadline run failed. The job tries again on the next run")]
    private partial void LogRunFailed(Exception exception);
}
