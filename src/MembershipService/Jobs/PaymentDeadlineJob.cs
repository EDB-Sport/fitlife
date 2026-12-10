using FitLife.Health;
using MembershipService.Application;

namespace MembershipService.Jobs;

/// <summary>
/// Announces passed payment deadlines once an hour (#863); <see cref="AnnouncePaymentDeadlinesHandler"/> announces each
/// one once, so a restart catches up. It runs when <c>PaymentDeadline:Enabled</c> is true. A run that fails is logged, and
/// the next run tries again (<see cref="PeriodicJob"/>).
/// </summary>
/// <param name="scopes">Gives each run its own handler.</param>
/// <param name="clock">Paces the runs.</param>
/// <param name="logger">Logs a run that failed.</param>
public sealed class PaymentDeadlineJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<PaymentDeadlineJob> logger)
    : PeriodicJob(Interval, clock, logger, "payment deadline")
{
    /// <summary>How often the job runs.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    /// <summary>One run: announces every passed payment deadline not announced yet.</summary>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <returns>A task.</returns>
    public override async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AnnouncePaymentDeadlinesHandler>().HandleAsync(cancellationToken).ConfigureAwait(false);
    }
}
