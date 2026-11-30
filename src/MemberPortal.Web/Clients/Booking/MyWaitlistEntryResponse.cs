namespace MemberPortal.Web.Clients.Booking;

/// <summary>One of the member's waitlist entries (Ventelisteplads).</summary>
/// <param name="ClassSessionId">The class session the waitlist belongs to.</param>
/// <param name="ClassTypeName">The class type's name.</param>
/// <param name="CenterName">The centre's name.</param>
/// <param name="StartsAt">When the class session starts.</param>
/// <param name="Position">The place on the waitlist, 1 for the first.</param>
public sealed record MyWaitlistEntryResponse(Guid ClassSessionId, string ClassTypeName, string CenterName, DateTimeOffset StartsAt, int Position);
