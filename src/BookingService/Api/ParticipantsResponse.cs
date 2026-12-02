namespace BookingService.Api;

/// <summary>Who is on a class session (#1024).</summary>
/// <param name="Reservations">The members who have a reservation.</param>
/// <param name="WaitlistEntries">The members on the waitlist, by position.</param>
public sealed record ParticipantsResponse(IReadOnlyList<ParticipantReservationResponse> Reservations, IReadOnlyList<ParticipantWaitlistEntryResponse> WaitlistEntries);
