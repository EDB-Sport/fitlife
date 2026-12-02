using FitLife.Health;
using MembershipService.Application;

namespace MembershipService.Jobs;

/// <summary>
/// Runs the monthly charge once an hour (UC18, #753); <see cref="ChargeMonthlyFeeHandler"/> does nothing unless a charge is
/// due, so a restart on the first day of a month catches up. It runs when <c>MonthlyCharge:Enabled</c> is true. A run that
/// fails is logged, and the next run tries again (<see cref="PeriodicJob"/>).
/// </summary>
/// <param name="scopes">Gives each run its own handler.</param>
/// <param name="clock">Paces the runs.</param>
/// <param name="logger">Logs a run that failed.</param>
public sealed class MonthlyChargeJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<MonthlyChargeJob> logger)
    : PeriodicJob(Interval, clock, logger, "monthly charge")
{
    /// <summary>How often the job runs.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    /// <summary>One run: charges what is due today.</summary>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <returns>A task.</returns>
    public override async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ChargeMonthlyFeeHandler>().HandleAsync(cancellationToken).ConfigureAwait(false);
    }
}
