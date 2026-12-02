using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FitLife.Health;

/// <summary>
/// The loop of the services' background jobs (#1074): one run at start, then one run per interval on the injected clock. A
/// run that times out (MongoDB isn't ready yet) is logged as a warning, any other failed run as an error, and the next run
/// tries again; only a cancelled run stops the job. A job implements <see cref="RunOnceAsync"/>.
/// </summary>
public abstract partial class PeriodicJob : BackgroundService
{
    private readonly TimeSpan _interval;
    private readonly string _runName;

    /// <summary>Creates the job's loop.</summary>
    /// <param name="interval">How often the job runs.</param>
    /// <param name="clock">Paces the runs.</param>
    /// <param name="logger">Logs a run that didn't finish.</param>
    /// <param name="runName">Names the run in the log lines, e.g. <c>monthly charge</c>.</param>
    protected PeriodicJob(TimeSpan interval, TimeProvider clock, ILogger logger, string runName)
    {
        _interval = interval;
        Clock = clock;
        Logger = logger;
        _runName = runName;
    }

    /// <summary>Paces the runs; a job also tells the time with it.</summary>
    protected TimeProvider Clock { get; }

    /// <summary>The job's logger; a job also logs what a run did with it.</summary>
    protected ILogger Logger { get; }

    /// <summary>
    /// Whether a run that times out is logged as "MongoDB isn't ready" (a warning) rather than as a failed run (an error).
    /// True unless the job overrides it.
    /// </summary>
    protected virtual bool LogsTimeoutAsMongoDbNotReady => true;

    /// <summary>One run of the job.</summary>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <returns>A task that completes when the run is done.</returns>
    public abstract Task RunOnceAsync(CancellationToken cancellationToken);

    /// <inheritdoc />
    protected sealed override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval, Clock);
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (TimeoutException exception) when (LogsTimeoutAsMongoDbNotReady)
            {
                LogMongoDbNotReady(Logger, _runName, exception);
            }
            catch (Exception exception) when (exception is not OperationCanceledException) // a failed run must not stop the service
            {
                LogRunFailed(Logger, _runName, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "MongoDB isn't ready, so the {Run} run didn't finish")]
    private static partial void LogMongoDbNotReady(ILogger logger, string run, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The {Run} run failed. The job tries again on the next run")]
    private static partial void LogRunFailed(ILogger logger, string run, Exception exception);
}
