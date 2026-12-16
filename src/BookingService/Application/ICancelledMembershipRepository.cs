namespace BookingService.Application;

/// <summary>Where Booking keeps the cancelled memberships it was told about until their last training day has passed (#913).</summary>
public interface ICancelledMembershipRepository
{
    /// <summary>
    /// Keeps the cancelled membership, one per member: a later one for the same member replaces it. One with a
    /// <see cref="CancelledMembership.CancelledAt"/> is not kept when the member took a cancellation back at or after that moment,
    /// or when a cancellation from after it is kept (#1290): the events come on two queues, in no set order.
    /// </summary>
    /// <param name="cancelledMembership">The member and the last training day.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>A task that completes when it is stored.</returns>
    Task SaveAsync(CancelledMembership cancelledMembership, CancellationToken cancellationToken);

    /// <summary>
    /// Opsigelse trukket tilbage (#1290): remembers the member's latest withdrawal, and forgets the cancelled membership if it
    /// is from before <paramref name="withdrawnAt"/>, or has no <see cref="CancelledMembership.CancelledAt"/>. A cancellation
    /// from after it is kept, so a withdrawal delivered again doesn't take back a newer one.
    /// </summary>
    /// <param name="memberId">The member.</param>
    /// <param name="withdrawnAt">When the member took the cancellation back.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>A task that completes when it is stored.</returns>
    Task WithdrawAsync(Guid memberId, DateTimeOffset withdrawnAt, CancellationToken cancellationToken);

    /// <summary>The cancelled memberships whose last training day is before <paramref name="today"/>: those have ended.</summary>
    /// <param name="today">Today, the Danish date (#1296).</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>Every ended one, in no order.</returns>
    Task<IReadOnlyList<CancelledMembership>> ListEndedAsync(DateOnly today, CancellationToken cancellationToken);

    /// <summary>Forgets the member's cancelled membership once its seats are freed; the latest withdrawal is still remembered.</summary>
    /// <param name="memberId">The member.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>A task that completes when it is removed; nothing happens when there is none.</returns>
    Task RemoveAsync(Guid memberId, CancellationToken cancellationToken);
}
