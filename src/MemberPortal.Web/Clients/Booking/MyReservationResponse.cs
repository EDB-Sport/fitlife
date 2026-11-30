namespace MemberPortal.Web.Clients.Booking;

/// <summary>One of the member's reservations (Booking).</summary>
/// <param name="ClassSessionId">The class session the seat is on.</param>
/// <param name="ClassTypeName">The class type's name.</param>
/// <param name="CenterName">The centre's name.</param>
/// <param name="StartsAt">When the class session starts.</param>
public sealed record MyReservationResponse(Guid ClassSessionId, string ClassTypeName, string CenterName, DateTimeOffset StartsAt);
