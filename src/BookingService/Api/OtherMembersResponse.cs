namespace BookingService.Api;

/// <summary>The other members with a reservation on a class session (#1145). Ids only: Membership knows the first names.</summary>
/// <param name="MemberIds">The member ids, in the order the reservations were made.</param>
public sealed record OtherMembersResponse(IReadOnlyList<Guid> MemberIds);
