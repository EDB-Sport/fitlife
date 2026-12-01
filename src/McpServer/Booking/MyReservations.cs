namespace McpServer.Booking;

/// <summary>The member's upcoming reservations and waitlist entries, as Booking's <c>GET /reservations/mine</c> answers them (#265).</summary>
/// <param name="Reservations">The member's reservations, by start.</param>
/// <param name="WaitlistEntries">The member's waitlist entries, by start, with the position on each.</param>
public sealed record MyReservations(IReadOnlyList<MyReservation> Reservations, IReadOnlyList<MyWaitlistEntry> WaitlistEntries);
