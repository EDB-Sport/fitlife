namespace BookingService.Api;

/// <summary>The member's new waitlist entry (#263).</summary>
/// <param name="Position">The entry's place on the waitlist, 1 for the first; the order the class session keeps.</param>
public sealed record WaitlistEntryResponse(int Position);
