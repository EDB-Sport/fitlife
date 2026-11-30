namespace BookingService.Api;

/// <summary>The member's upcoming reservations and waitlist entries (#265), each list by start.</summary>
/// <param name="Reservations">The member's reservations.</param>
/// <param name="WaitlistEntries">The member's waitlist entries, with the position on each.</param>
public sealed record MyReservationsResponse(IReadOnlyList<MyReservationResponse> Reservations, IReadOnlyList<MyWaitlistEntryResponse> WaitlistEntries);
