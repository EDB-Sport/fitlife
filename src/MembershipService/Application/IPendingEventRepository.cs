using MembershipService.Domain;

namespace MembershipService.Application;

/// <summary>
/// The events saved with the memberships and not yet published (#1032). They are written by
/// <see cref="IMembershipRepository.SaveAsync(Membership, IReadOnlyList{PendingEvent}, CancellationToken)"/>, in the same save
/// as the change; the MongoDB class is <c>Repositories/MongoPendingEventRepository</c>.
/// </summary>
public interface IPendingEventRepository
{
    /// <summary>Every pending event, those of one membership in the order they were saved.</summary>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The pending events.</returns>
    Task<IReadOnlyList<PendingEvent>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Removes a pending event once RabbitMQ has taken it. The membership's version stays, so no request's save is refused for it.</summary>
    /// <param name="pendingEventId">The pending event's id.</param>
    /// <param name="cancellationToken">Stops the write.</param>
    /// <returns>A task.</returns>
    Task RemoveAsync(Guid pendingEventId, CancellationToken cancellationToken);
}
