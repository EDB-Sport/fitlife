using MembershipService.Application;

namespace MembershipService.Domain;

/// <summary>Stores memberships.</summary>
public interface IMembershipRepository
{
    /// <summary>Stores a new membership.</summary>
    /// <param name="membership">The membership.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task.</returns>
    Task AddAsync(Membership membership, CancellationToken cancellationToken);

    /// <summary>Removes a membership whose member could not be stored.</summary>
    /// <param name="membershipId">The membership id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task.</returns>
    Task RemoveAsync(Guid membershipId, CancellationToken cancellationToken);

    /// <summary>
    /// Stores a changed membership, only when the stored one is still the version it was read at (#945); else it throws
    /// <see cref="ConcurrencyConflictException"/> and stores nothing.
    /// </summary>
    /// <param name="membership">The membership.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task.</returns>
    Task SaveAsync(Membership membership, CancellationToken cancellationToken);

    /// <summary>
    /// Stores a changed membership and its integration events in one save (#1032), on the same version check as
    /// <see cref="SaveAsync(Membership, CancellationToken)"/>: both are stored, or neither. The events are added to those still
    /// waiting to be published; a save never removes one.
    /// </summary>
    /// <param name="membership">The membership.</param>
    /// <param name="pendingEvents">The events the change raises, in order.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task.</returns>
    Task SaveAsync(Membership membership, IReadOnlyList<PendingEvent> pendingEvents, CancellationToken cancellationToken);

    /// <summary>
    /// Lists the member of every membership, each member once (#1041). The monthly charge reads each membership when it gets to it.
    /// </summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The member ids.</returns>
    Task<IReadOnlyList<Guid>> ListMemberIdsAsync(CancellationToken cancellationToken);

    /// <summary>Finds the member's current membership: the newest, when the member joined again after Afsluttet (#1041).</summary>
    /// <param name="memberId">The member id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The membership, or null.</returns>
    Task<Membership?> FindByMemberIdAsync(Guid memberId, CancellationToken cancellationToken);
}
