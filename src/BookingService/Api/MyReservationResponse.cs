namespace BookingService.Api;

/// <summary>One of the member's upcoming reservations (#265).</summary>
/// <param name="ClassSessionId">The class session the seat is on.</param>
/// <param name="ClassTypeName">The class type's name; empty when Booking doesn't know the class type.</param>
/// <param name="CenterName">The centre's name; empty when Booking doesn't know the centre.</param>
/// <param name="StartsAt">When the class session starts.</param>
public sealed record MyReservationResponse(Guid ClassSessionId, string ClassTypeName, string CenterName, DateTimeOffset StartsAt);
