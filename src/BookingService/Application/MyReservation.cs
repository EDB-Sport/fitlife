namespace BookingService.Application;

/// <summary>One of the member's upcoming reservations (Booking), with the names of its centre and class type (#265).</summary>
/// <param name="ClassSessionId">The class session the seat is on.</param>
/// <param name="ClassTypeName">The class type's name; empty when the reference data doesn't know it.</param>
/// <param name="CenterName">The centre's name; empty when the reference data doesn't know it.</param>
/// <param name="StartsAt">When the class session starts.</param>
public sealed record MyReservation(Guid ClassSessionId, string ClassTypeName, string CenterName, DateTimeOffset StartsAt);
