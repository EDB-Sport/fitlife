namespace BookingService.Application;

/// <summary>One of the member's upcoming waitlist entries (Ventelisteplads), with its position (#265).</summary>
/// <param name="ClassSessionId">The class session the waitlist belongs to.</param>
/// <param name="ClassTypeName">The class type's name; empty when the reference data doesn't know it.</param>
/// <param name="CenterName">The centre's name; empty when the reference data doesn't know it.</param>
/// <param name="StartsAt">When the class session starts.</param>
/// <param name="Position">The place in <c>ClassSession.Waitlist</c>, 1 for the first.</param>
public sealed record MyWaitlistEntry(Guid ClassSessionId, string ClassTypeName, string CenterName, DateTimeOffset StartsAt, int Position);
