using BookingService.Application;
using FitLife.Health;

namespace BookingService.Jobs;

/// <summary>
/// Frees the seats of the cancelled memberships that have ended, once an hour (#913): <see cref="EndCancelledMembershipsHandler"/>
/// in a scope of its own per run. It runs when <c>MembershipEnd:Enabled</c> is true. A run that fails is logged, and the next run
/// tries again: what failed is still stored (<see cref="PeriodicJob"/>).
/// </summary>
/// <param name="scopes">Gives each run its own repositories.</param>
/// <param name="clock">Paces the runs.</param>
/// <param name="logger">Logs how many memberships ended.</param>
public sealed partial class MembershipEndJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<MembershipEndJob> logger)
    : PeriodicJob(Interval, clock, logger, "membership end")
{
    /// <summary>How often the job runs. A membership ends at the turn of a day, so an hour is soon enough.</summary>
    internal static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    /// <inheritdoc />
    protected override bool LogsTimeoutAsMongoDbNotReady => false; // as before #1074: a timeout is a failed run

    /// <summary>One run: frees the seats of every cancelled membership that has ended.</summary>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <returns>A task that completes when the run is done.</returns>
    public override async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = scopes.CreateScope();
        int ended = await scope.ServiceProvider.GetRequiredService<EndCancelledMembershipsHandler>().HandleAsync(cancellationToken).ConfigureAwait(false);
        if (ended > 0)
        {
            LogEnded(Logger, ended);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Freed the seats after the last training day of {Ended} cancelled memberships")]
    private static partial void LogEnded(ILogger logger, int ended);
}
