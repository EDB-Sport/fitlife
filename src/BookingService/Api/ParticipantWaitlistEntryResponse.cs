namespace BookingService.Api;

/// <summary>A member on the waitlist (#1024).</summary>
/// <param name="MemberId">The member. Membership knows the name.</param>
/// <param name="Position">The place in line, 1 for the first.</param>
public sealed record ParticipantWaitlistEntryResponse(Guid MemberId, int Position);
