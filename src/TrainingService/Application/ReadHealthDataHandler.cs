using TrainingService.Domain;
using TrainingService.Repositories;

namespace TrainingService.Application;

/// <summary>
/// A trainer reads a member's helbredsdata (#1112): only with the member's Samtykke to that trainer, and every read is
/// logged with who and when, for the member to see. The helbredsdata themselves come with #1113.
/// </summary>
/// <param name="consents">The stored Samtykke.</param>
/// <param name="reads">The log of helbredsdata reads.</param>
/// <param name="time">The clock.</param>
public sealed class ReadHealthDataHandler(IConsentRepository consents, IHealthDataReadLog reads, TimeProvider time)
{
    /// <summary>Reads the member's helbredsdata as the account, and logs the read.</summary>
    /// <param name="memberId">The member.</param>
    /// <param name="readerAccountId">The account that reads.</param>
    /// <param name="cancellationToken">Stops the calls.</param>
    /// <returns>The logged read, or null when the member gave that account no Samtykke; nothing is logged then.</returns>
    public async Task<HealthDataRead?> ReadAsync(Guid memberId, Guid readerAccountId, CancellationToken cancellationToken)
    {
        Consent? consent = await consents.FindAsync(memberId, readerAccountId, cancellationToken).ConfigureAwait(false);
        HealthDataRead? read = consent?.ReadHealthData(readerAccountId, time.GetUtcNow());
        if (read is null)
        {
            return null;
        }

        await reads.AddAsync(read, cancellationToken).ConfigureAwait(false);
        return read;
    }
}
