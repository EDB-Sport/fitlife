namespace BookingService.Application;

/// <summary>Where Booking keeps the cancelled memberships it was told about until their last training day has passed (#913).</summary>
public interface ICancelledMembershipRepository
{
    /// <summary>Keeps the cancelled membership, one per member: a later one for the same member replaces it.</summary>
    /// <param name="cancelledMembership">The member and the last training day.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>A task that completes when it is stored.</returns>
    Task SaveAsync(CancelledMembership cancelledMembership, CancellationToken cancellationToken);

    /// <summary>The cancelled memberships whose last training day is before <paramref name="today"/>: those have ended.</summary>
    /// <param name="today">Today, the UTC date.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>Every ended one, in no order.</returns>
    Task<IReadOnlyList<CancelledMembership>> ListEndedAsync(DateOnly today, CancellationToken cancellationToken);

    /// <summary>Forgets the member's cancelled membership once its seats are freed.</summary>
    /// <param name="memberId">The member.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>A task that completes when it is removed; nothing happens when there is none.</returns>
    Task RemoveAsync(Guid memberId, CancellationToken cancellationToken);
}
