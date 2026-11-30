namespace MemberPortal.Web.Clients.Booking;

/// <summary>
/// The member's upcoming reservations and waitlist entries, Booking's answer to <c>GET reservations/mine</c> (#208, #265).
/// The portal's own records: they reference no code from Booking (FITLIFE001).
/// </summary>
/// <param name="Reservations">The member's reservations, by start.</param>
/// <param name="WaitlistEntries">The member's waitlist entries, by start.</param>
public sealed record MyReservationsResponse(IReadOnlyList<MyReservationResponse> Reservations, IReadOnlyList<MyWaitlistEntryResponse> WaitlistEntries);
