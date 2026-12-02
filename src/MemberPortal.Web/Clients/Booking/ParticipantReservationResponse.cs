namespace MemberPortal.Web.Clients.Booking;

/// <summary>A member with a reservation on the class session.</summary>
/// <param name="MemberId">The member.</param>
public sealed record ParticipantReservationResponse(Guid MemberId);
