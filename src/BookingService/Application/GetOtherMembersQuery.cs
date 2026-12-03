namespace BookingService.Application;

/// <summary>A member asks who else has a reservation on a class session (#1145).</summary>
/// <param name="ClassSessionId">The class session.</param>
/// <param name="AccountId">The account id from the member's token, never from the route.</param>
/// <param name="BearerToken">The member's token, passed on to Membership unchanged.</param>
public sealed record GetOtherMembersQuery(Guid ClassSessionId, Guid AccountId, string BearerToken);
