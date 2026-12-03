namespace BookingService.Application;

/// <summary>The answer to <see cref="GetOtherMembersQuery"/> (#1145).</summary>
/// <param name="Outcome">How it went.</param>
/// <param name="MemberIds">The other members with a reservation, in the order they were made. Empty unless found.</param>
public sealed record GetOtherMembersResult(GetOtherMembersOutcome Outcome, IReadOnlyList<Guid> MemberIds)
{
    /// <summary>An answer without members.</summary>
    /// <param name="outcome">Why there are none.</param>
    /// <returns>The answer.</returns>
    public static GetOtherMembersResult Without(GetOtherMembersOutcome outcome)
    {
        return new GetOtherMembersResult(outcome, []);
    }
}
