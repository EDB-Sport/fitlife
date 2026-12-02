using BookingService.Application;
using BookingService.Domain;
using FitLife.Health;

namespace BookingService.Jobs;

/// <summary>
/// Closes the waitlist of every upcoming class session that starts within 2 hours, once a minute (#314). It runs when
/// <c>WaitlistClosing:Enabled</c> is true. A save that loses to another request is not lost: the next run reads the class
/// session again and closes it then. A run that fails is logged, and the next run tries again (#543, <see cref="PeriodicJob"/>).
/// </summary>
/// <param name="scopes">Gives each run its own repository.</param>
/// <param name="clock">Tells the time now and paces the runs.</param>
/// <param name="logger">Logs what was closed.</param>
public sealed partial class WaitlistClosingJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<WaitlistClosingJob> logger)
    : PeriodicJob(Interval, clock, logger, "waitlist closing")
{
    /// <summary>How often the job runs.</summary>
    internal static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    /// <summary>One run: closes and saves every waitlist that is due.</summary>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <returns>A task that completes when the run is done.</returns>
    public override async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = scopes.CreateScope();
        IClassSessionRepository repository = scope.ServiceProvider.GetRequiredService<IClassSessionRepository>();
        foreach (ClassSession classSession in await repository.ListAsync(centerId: null, startsAfter: Clock.GetUtcNow(), cancellationToken).ConfigureAwait(false))
        {
            if (classSession.Waitlist.Count == 0 || classSession.CloseWaitlist(Clock) != WaitlistClosingResult.Closed)
            {
                continue;
            }

            try
            {
                await repository.SaveAsync(classSession, cancellationToken).ConfigureAwait(false);
                LogClosed(Logger, classSession.Id);
            }
            catch (ConcurrencyConflictException)
            {
                LogLostRace(Logger, classSession.Id);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Closed the waitlist of class session {ClassSessionId}")]
    private static partial void LogClosed(ILogger logger, Guid classSessionId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Class session {ClassSessionId} changed at the same time; its waitlist is closed on the next run")]
    private static partial void LogLostRace(ILogger logger, Guid classSessionId);
}
