using TrainingService.Domain;

namespace TrainingService.Repositories;

/// <summary>The members' Samtykke, one per member and trainer (#1112). The only way to the database (TEAM001).</summary>
public interface IConsentRepository
{
    /// <summary>The member's Samtykke to the trainer, given or withdrawn.</summary>
    /// <param name="memberId">The member.</param>
    /// <param name="trainerId">The trainer's account id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The Samtykke, or null when the member never gave one to that trainer.</returns>
    Task<Consent?> FindAsync(Guid memberId, Guid trainerId, CancellationToken cancellationToken);

    /// <summary>The Samtykke the member has given now, the oldest first.</summary>
    /// <param name="memberId">The member.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The given ones; empty when there are none.</returns>
    Task<IReadOnlyList<Consent>> ListGivenAsync(Guid memberId, CancellationToken cancellationToken);

    /// <summary>Stores the Samtykke, in place of the one for the same member and trainer, if that is still the version it was read at.</summary>
    /// <param name="consent">The Samtykke.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that completes when it is stored.</returns>
    /// <exception cref="ConcurrencyConflictException">Another request saved the Samtykke since it was read.</exception>
    Task SaveAsync(Consent consent, CancellationToken cancellationToken);
}
