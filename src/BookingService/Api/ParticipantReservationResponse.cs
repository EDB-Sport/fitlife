namespace BookingService.Api;

/// <summary>A member who has a reservation (#1024).</summary>
/// <param name="MemberId">The member. Membership knows the name.</param>
public sealed record ParticipantReservationResponse(Guid MemberId);
