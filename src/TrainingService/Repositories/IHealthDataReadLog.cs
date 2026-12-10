using TrainingService.Domain;

namespace TrainingService.Repositories;

/// <summary>The log of who read a member's helbredsdata, and when (#1112, principle P4). The only way to the database (TEAM001).</summary>
public interface IHealthDataReadLog
{
    /// <summary>Logs one read.</summary>
    /// <param name="read">Whose helbredsdata, who read them and when.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that completes when it is logged.</returns>
    Task AddAsync(HealthDataRead read, CancellationToken cancellationToken);

    /// <summary>The reads of the member's helbredsdata, the newest first.</summary>
    /// <param name="memberId">The member.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The reads; empty when there are none.</returns>
    Task<IReadOnlyList<HealthDataRead>> ListForMemberAsync(Guid memberId, CancellationToken cancellationToken);
}
