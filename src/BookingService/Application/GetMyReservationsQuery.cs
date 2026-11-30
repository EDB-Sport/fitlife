namespace BookingService.Application;

/// <summary>Asks for the member's own upcoming reservations and waitlist entries (#265).</summary>
/// <param name="AccountId">The account id from the member's token, never from the route.</param>
/// <param name="BearerToken">The member's token, passed on to Membership unchanged.</param>
public sealed record GetMyReservationsQuery(Guid AccountId, string BearerToken);
