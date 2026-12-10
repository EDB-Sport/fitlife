using MembershipService.Domain;

namespace MembershipService.Application;

/// <summary>
/// Stores what a charge the provider has answered means for the membership (#945). The provider has charged or declined, so it
/// must not be lost to a refused save: the membership is read again and the change made again on the fresh copy, up to
/// <see cref="Attempts"/> times; then <see cref="ConcurrencyConflictException"/> is let through.
/// </summary>
internal static class ChargeResultSave
{
    /// <summary>How many times a save is tried.</summary>
    public const int Attempts = 3;

    /// <summary>Reads the member's membership, makes the change and saves it, again while the save is refused.</summary>
    /// <param name="memberships">The memberships.</param>
    /// <param name="memberId">The member id.</param>
    /// <param name="change">The change, made on each fresh copy.</param>
    /// <param name="pendingEvents">The integration events saved with the change (#1032); none when it raises none.</param>
    /// <returns>The saved membership, or null when the member has none.</returns>
    public static async Task<Membership?> SaveAsync(
        IMembershipRepository memberships,
        Guid memberId,
        Action<Membership> change,
        IReadOnlyList<PendingEvent> pendingEvents)
    {
        int attempt = 0;
        while (true)
        {
            attempt++;
            // No cancellation token: the charge has happened, so its result is stored (#544)
            Membership? membership = await memberships.FindByMemberIdAsync(memberId, CancellationToken.None).ConfigureAwait(false);
            if (membership is null)
            {
                return null;
            }

            change(membership);
            try
            {
                await memberships.SaveAsync(membership, pendingEvents, CancellationToken.None).ConfigureAwait(false);
                return membership;
            }
            catch (ConcurrencyConflictException) when (attempt < Attempts)
            {
                // Saved by another request or job since this copy was read: read it again
            }
        }
    }
}
