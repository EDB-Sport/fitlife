namespace MemberPortal.Web.Clients.Booking;

/// <summary>A member on the class session's waitlist.</summary>
/// <param name="MemberId">The member.</param>
/// <param name="Position">The place in line, from 1.</param>
public sealed record ParticipantWaitlistEntryResponse(Guid MemberId, int Position);
