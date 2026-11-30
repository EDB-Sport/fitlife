namespace BookingService.Api;

/// <summary>One of the member's upcoming waitlist entries (#265).</summary>
/// <param name="ClassSessionId">The class session the waitlist belongs to.</param>
/// <param name="ClassTypeName">The class type's name; empty when Booking doesn't know the class type.</param>
/// <param name="CenterName">The centre's name; empty when Booking doesn't know the centre.</param>
/// <param name="StartsAt">When the class session starts.</param>
/// <param name="Position">The entry's place on the waitlist, 1 for the first.</param>
public sealed record MyWaitlistEntryResponse(Guid ClassSessionId, string ClassTypeName, string CenterName, DateTimeOffset StartsAt, int Position);
