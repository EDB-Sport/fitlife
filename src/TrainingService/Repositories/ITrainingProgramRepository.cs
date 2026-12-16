using TrainingService.Domain;

namespace TrainingService.Repositories;

/// <summary>The PT-forløb, one per member and trainer (#1331). The only way to the database (TEAM001).</summary>
public interface ITrainingProgramRepository
{
    /// <summary>The PT-forløb between the member and the trainer.</summary>
    /// <param name="memberId">The member.</param>
    /// <param name="trainerId">The trainer's account id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The PT-forløb, or null when the trainer never started one with the member.</returns>
    Task<TrainingProgram?> FindAsync(Guid memberId, Guid trainerId, CancellationToken cancellationToken);

    /// <summary>The trainer's PT-forløb, the first started first.</summary>
    /// <param name="trainerId">The trainer's account id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The PT-forløb; empty when there are none.</returns>
    Task<IReadOnlyList<TrainingProgram>> ListForTrainerAsync(Guid trainerId, CancellationToken cancellationToken);

    /// <summary>The member's PT-forløb, the first started first.</summary>
    /// <param name="memberId">The member.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The PT-forløb; empty when there are none.</returns>
    Task<IReadOnlyList<TrainingProgram>> ListForMemberAsync(Guid memberId, CancellationToken cancellationToken);

    /// <summary>Stores the PT-forløb: a new one is created, an existing one replaced if nobody saved it since it was read.</summary>
    /// <param name="program">The PT-forløb.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that completes when it is stored.</returns>
    /// <exception cref="ConcurrencyConflictException">Another request created or saved it since it was read.</exception>
    Task SaveAsync(TrainingProgram program, CancellationToken cancellationToken);
}
